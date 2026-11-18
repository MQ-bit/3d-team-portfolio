using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 메이지 R 마력 구체(궁극기, 마법 구슬 3개): Windup 뒤 조준 지점으로 블랙홀 같은 구체를 쏜다. ProjectileSpeed로 느리게 직선으로 날아가며
/// 적은 관통하고, 조준 지점(MinDistance~Range로 자른 거리)이나 벽에서 폭발한다. 날아가는 동안 PullRadius 안의 적을 최대 PullSpeed로 구체 쪽으로 끌어당긴다(GravityPull),
/// 그동안 TickInterval마다 TickDamage의 약한 지속 피해를 준다. 마무리 피해는 폭발 한 번이다.
/// 조작 중인 캐릭터가 쏘면 카메라가 구체를 따라가다가, 폭발을 잠깐 보여 준 뒤 캐릭터에게 돌아온다(CameraFocus).
/// 궁극기라서 시전(캐스팅)이 준비 → 구체 비행 → 폭발 뒤 잠깐까지 이어진다: 그동안 마법사는 움직이지 못하고 회피·다른 마법도 쓸 수 없다.
/// 준비 중에 피해를 받으면 끊기고 구슬 3개를 돌려받는다 (SpellPreparation). 쏜 뒤에는 피해를 받아도 끊기지 않는다.
/// 실제 비행 거리가 MinDistance 이하면 MinDamage·MinRadius, MaxDistance 이상이면 MaxDamage·MaxRadius이고 그 사이는 거리에 비례한다.
/// 폭발 피해는 한 번만 준다. 구체는 손앞의 작은 점에서 날아가며 빠르게 부풀어 오른다 (연출).
/// </summary>
public class ArcaneOrbSkill : SkillBehaviour
{
    private const float OrbRadius = 0.3f;
    private const float MuzzleHeight = 1f;
    private const float MuzzleForward = 0.6f;
    // 구체 크기 연출: 손앞의 작은 점(StartOrbScale)에서 GrowDistance만큼 날아가는 동안 MaxOrbScale까지 빠르게 부푼다
    private const float StartOrbScale = 0.25f;
    private const float MaxOrbScale = 2.4f;
    private const float GrowDistance = 3f;
    // 폭발 프리팹은 루트가 바닥 위 0.6m에 있다
    private const float ExplosionHeight = 0.6f;
    // 구체가 터진 뒤 카메라가 그 자리에 머무는 시간 (연출)
    private const float CameraHoldSeconds = 0.4f;
    // 사거리 끝에서 터진 구체의 비행 거리가 스텝 오차로 조금 모자라도 최대 거리로 본다 (판정 여유값)
    private const float ShakeDistanceMargin = 0.05f;

    [SerializeField] private GameObject _orbPrefab;
    [SerializeField] private GameObject _explosionPrefab;

    private readonly List<IDamageable> _targets = new();
    private SpellPreparation _preparation;
    private MageOrbMana _mana;

    // 마법 준비가 있으면 발사 모션은 준비를 마친 뒤에 재생한다
    protected override bool DeferMotion => _preparation != null;

    // 궁극기는 시전이 끝날 때까지(구체가 터질 때까지) 회피로 끊을 수 없다
    public override bool BlocksDodge => IsCasting;

    protected override void Awake()
    {
        base.Awake();
        _preparation = GetComponent<SpellPreparation>();
        _mana = GetComponent<MageOrbMana>();
    }

    protected override void OnFinished()
    {
        if (_preparation != null)
        {
            _preparation.Abort();
        }

        // 구체를 쏘기 전에 끊기면(준비 중 피격 등) 구슬 3개를 돌려준다
        if (_mana != null)
        {
            _mana.RefundReserved();
        }
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        // 준비부터 구체가 터지고 카메라가 돌아올 때까지 제자리에 선다
        SetMoveSpeedScale(0f);

        yield return SpellPreparation.Wait(_preparation, this, context.Value(SkillKeys.Windup),
                                           () => PlayCastMotion(context));

        // 궁극기는 잡아 둔 구슬을 모두 한 번에 쏟아 붓는다
        if (_mana != null)
        {
            _mana.ConsumeReserved();
        }

        Vector3 direction = context.AimPoint - transform.position;
        direction.y = 0f;
        // 조준 지점에서 터진다 (너무 가까우면 MinDistance까지는 날아가고, 멀면 Range에서 터진다)
        float flightDistance = Mathf.Clamp(direction.magnitude, context.Value(SkillKeys.MinDistance), context.Value(SkillKeys.Range));
        if (direction.sqrMagnitude < 0.0001f)
        {
            direction = transform.forward;
        }

        direction.Normalize();
        float groundY = transform.position.y;
        SkillCastContext cast = context;

        var orb = SkillProjectile.Spawn(_orbPrefab,
                                        transform.position + Vector3.up * MuzzleHeight + direction * MuzzleForward);
        orb.PierceEnemies = true;
        orb.transform.localScale = Vector3.one * StartOrbScale;
        orb.Moved += projectile => projectile.transform.localScale = Vector3.one * OrbScale(projectile.Traveled);

        GravityPull pull = orb.gameObject.AddComponent<GravityPull>();
        pull.Begin(gameObject, cast.Value(SkillKeys.PullRadius), cast.Value(SkillKeys.PullSpeed));
        // 빨아들이는 동안 약한 지속 피해, 마무리는 폭발 한 번
        pull.SetTickDamage(cast, cast.Value(SkillKeys.TickDamage), cast.Value(SkillKeys.TickInterval));

        // 조작 중인 캐릭터가 쏜 구체만 카메라가 따라간다 (동료가 쏜 구체는 화면을 뺏지 않는다)
        bool focusCamera = TryGetComponent(out PlayerSkill caster) && caster.IsControlled;
        Transform orbTransform = orb.transform;
        if (focusCamera)
        {
            CameraFocus.Follow(orbTransform);
        }

        bool arrived = false;
        orb.LaunchStraight(gameObject, direction, cast.Value(SkillKeys.ProjectileSpeed),
                           flightDistance, OrbRadius,
                           (point, _) =>
                           {
                               arrived = true;
                               pull.enabled = false;
                               Explode(cast, new Vector3(point.x, groundY, point.z), orb.Traveled);
                               if (focusCamera)
                               {
                                   StartCoroutine(ReleaseCamera(orbTransform));
                               }
                           });

        // 시전은 구체가 터지고 폭발을 보여 준 뒤에 끝난다 (그동안 이동·다른 스킬 불가)
        while (!arrived)
        {
            yield return null;
        }

        yield return new WaitForSeconds(CameraHoldSeconds);
    }

    // 처음엔 빠르게, 다 커 갈수록 천천히 부푼다
    private static float OrbScale(float traveled)
    {
        float t = Mathf.Clamp01(traveled / GrowDistance);
        float eased = 1f - (1f - t) * (1f - t) * (1f - t);
        return Mathf.Lerp(StartOrbScale, MaxOrbScale, eased);
    }

    // 폭발을 잠깐 보여 준 뒤 카메라를 캐릭터에게 돌려준다
    private static IEnumerator ReleaseCamera(Transform orb)
    {
        yield return new WaitForSeconds(CameraHoldSeconds);
        CameraFocus.Release(orb);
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
        bool hit = false;
        foreach (IDamageable target in _targets)
        {
            hit |= SkillDamage.Deal(context, target, damage, DamageKind.Skill).Accepted;
        }

        // 최대 강화 거리(MaxDistance)까지 날아간 구체가 적중했을 때만 카메라를 흔든다
        if (hit && traveled >= context.Value(SkillKeys.MaxDistance) - ShakeDistanceMargin)
        {
            Vector3 flight = context.Caster != null ? center - context.Caster.transform.position : Vector3.zero;
            flight.y = 0f;
            CameraShake.Play(ShakeKind.ArcaneOrb, context.Caster, center, flight);
        }
    }

    // 비행 거리를 0(가까움)~1(멀리) 강화 비율로 바꾼다
    private static float Power(in SkillCastContext context, float traveled)
    {
        return Mathf.InverseLerp(context.Value(SkillKeys.MinDistance), context.Value(SkillKeys.MaxDistance), traveled);
    }
}
