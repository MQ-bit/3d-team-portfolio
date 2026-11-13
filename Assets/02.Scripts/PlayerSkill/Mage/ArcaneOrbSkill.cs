using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 메이지 Q 마력 구체: Windup 뒤 조준 방향으로 구체를 쏜다. 최대 Range를 직선으로 날아가 처음 맞힌 적이나 벽, 또는 사거리 끝에서 폭발한다.
/// 실제 비행 거리가 MinDistance 이하면 MinDamage·MinRadius, MaxDistance 이상이면 MaxDamage·MaxRadius이고 그 사이는 거리에 비례한다.
/// 부딪힌 적도 폭발 피해를 한 번만 받는다. 구체는 멀리 날수록 커져 강화를 보여 준다.
/// </summary>
public class ArcaneOrbSkill : SkillBehaviour
{
    private const float DefaultSpeed = 14f;
    private const float OrbRadius = 0.3f;
    private const float MuzzleHeight = 1f;
    private const float MuzzleForward = 0.6f;
    // 최대 거리에서 구체 크기 배율
    private const float MaxOrbScale = 1.6f;
    // 폭발 프리팹은 루트가 바닥 위 0.6m에 있다
    private const float ExplosionHeight = 0.6f;

    [SerializeField] private GameObject _orbPrefab;
    [SerializeField] private GameObject _explosionPrefab;

    private readonly List<IDamageable> _targets = new();
    private SpellPreparation _preparation;

    // 마법 준비가 있으면 발사 모션은 준비를 마친 뒤에 재생한다
    protected override bool DeferMotion => _preparation != null;

    protected override void Awake()
    {
        base.Awake();
        _preparation = GetComponent<SpellPreparation>();
    }

    protected override void OnFinished()
    {
        if (_preparation != null)
        {
            _preparation.Abort();
        }
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        yield return SpellPreparation.Wait(_preparation, this, context.Value(SkillKeys.Windup),
                                           () => PlayCastMotion(context));

        Vector3 direction = context.AimPoint - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
        {
            direction = transform.forward;
        }

        direction.Normalize();
        float groundY = transform.position.y;
        SkillCastContext cast = context;

        var orb = SkillProjectile.Spawn(_orbPrefab,
                                        transform.position + Vector3.up * MuzzleHeight + direction * MuzzleForward);
        orb.Moved += projectile =>
            projectile.transform.localScale = Vector3.one * Mathf.Lerp(1f, MaxOrbScale, Power(cast, projectile.Traveled));
        orb.LaunchStraight(gameObject, direction, cast.Value(SkillKeys.ProjectileSpeed, DefaultSpeed),
                           cast.Value(SkillKeys.Range), OrbRadius,
                           (point, _) => Explode(cast, new Vector3(point.x, groundY, point.z), orb.Traveled));
    }

    private void Explode(in SkillCastContext context, Vector3 center, float traveled)
    {
        float power = Power(context, traveled);
        float damage = Mathf.Lerp(context.Value(SkillKeys.MinDamage), context.Value(SkillKeys.MaxDamage), power);
        float radius = Mathf.Lerp(context.Value(SkillKeys.MinRadius), context.Value(SkillKeys.MaxRadius), power);

        if (_explosionPrefab != null)
        {
            GameObject explosion = Instantiate(_explosionPrefab, center + Vector3.up * ExplosionHeight, Quaternion.identity);
            explosion.transform.localScale = Vector3.one * (radius / context.Value(SkillKeys.MaxRadius, radius));
        }

        SkillTargeting.FindEnemies(context.Caster, center, radius, _targets);
        foreach (IDamageable target in _targets)
        {
            SkillDamage.Deal(context, target, damage, DamageKind.Skill);
        }
    }

    // 비행 거리를 0(가까움)~1(멀리) 강화 비율로 바꾼다
    private static float Power(in SkillCastContext context, float traveled)
    {
        return Mathf.InverseLerp(context.Value(SkillKeys.MinDistance), context.Value(SkillKeys.MaxDistance), traveled);
    }
}
