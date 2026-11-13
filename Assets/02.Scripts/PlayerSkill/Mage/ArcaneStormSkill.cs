using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 메이지 E 마력 폭풍: 마법 준비(Windup) 뒤 조준 지점(메이지 기준 최대 Range)에 마력 폭풍 구체가 휘감기듯 생긴다.
/// Duration 동안 띠들이 구체 둘레를 돌며 늘어나고 진해지다가 구체를 감싸 조이고, 그 순간 터져
/// Radius 안의 적에게 Damage를 한 번 주고 폭풍 중심에서 바깥으로 KnockbackDistance만큼 KnockbackTime 동안 밀어낸다.
/// 연출은 ArcaneStormVfx(3D 구체·띠·마력 파편)가 같은 시각표로 맡고, 피해와 넉백은 여기서 준다.
/// 시전 상태는 구체를 만든 순간 끝난다: 폭풍이 모이는 동안 마법사는 움직이고 다른 스킬도 쓸 수 있다.
/// </summary>
public class ArcaneStormSkill : SkillBehaviour
{
    // 폭풍 구체 중심의 바닥 위 높이 (연출)
    private const float EffectHeight = 1.2f;
    private const float DefaultKnockbackTime = 0.3f;

    [SerializeField] private ArcaneStormVfx _stormPrefab;

    private readonly List<IDamageable> _targets = new();
    private SpellPreparation _preparation;
    private PlayerAim _aim;

    // 마법 준비가 있으면 발사 모션은 준비를 마친 뒤에 재생한다
    protected override bool DeferMotion => _preparation != null;

    protected override void Awake()
    {
        base.Awake();
        _preparation = GetComponent<SpellPreparation>();
        _aim = GetComponent<PlayerAim>();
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
        Vector3 center = ClampToRange(context.AimPoint, context.Value(SkillKeys.Range));
        if (_aim != null && _aim.TryGroundHeight(center, out float groundY))
        {
            center.y = groundY;
        }

        yield return SpellPreparation.Wait(_preparation, this, context.Value(SkillKeys.Windup),
                                           () => PlayCastMotion(context));

        float buildUp = context.Value(SkillKeys.Duration);
        float radius = context.Value(SkillKeys.Radius);
        if (_stormPrefab != null)
        {
            ArcaneStormVfx storm = Instantiate(_stormPrefab, center + Vector3.up * EffectHeight, Quaternion.identity);
            storm.Play(buildUp, radius, center.y);
        }

        // 폭발은 시전(Run)과 따로 돈다: 마법사가 움직이거나 다른 스킬을 써도 폭풍은 제자리에서 터진다
        StartCoroutine(Burst(context, center, buildUp, radius));
    }

    private IEnumerator Burst(SkillCastContext context, Vector3 center, float delay, float radius)
    {
        yield return new WaitForSeconds(delay);

        float damage = context.Value(SkillKeys.Damage);
        float knockback = context.Value(SkillKeys.KnockbackDistance);
        float knockbackTime = context.Value(SkillKeys.KnockbackTime, DefaultKnockbackTime);
        SkillTargeting.FindEnemies(context.Caster, center + Vector3.up * EffectHeight, radius, _targets);
        foreach (IDamageable target in _targets)
        {
            SkillDamage.Deal(context, target, damage, DamageKind.Skill);
            if (knockback <= 0f || target is not Component component ||
                !component.TryGetComponent(out IDisplaceable displaceable))
            {
                continue;
            }

            Vector3 away = component.transform.position - center;
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f)
            {
                away = Random.insideUnitCircle.normalized;
                away = new Vector3(away.x, 0f, away.y);
            }

            displaceable.Displace(away.normalized, knockback, knockbackTime);
        }
    }

    // 메이지 기준 range 안으로 자르고 메이지 발 높이에 둔다
    private Vector3 ClampToRange(Vector3 aimPoint, float range)
    {
        Vector3 offset = aimPoint - transform.position;
        offset.y = 0f;
        return transform.position + Vector3.ClampMagnitude(offset, range);
    }
}
