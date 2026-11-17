using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using BoneBreaker.Indicators;
using UnityEngine;

/// <summary>
/// 메이지 E 마력 폭풍: 마법 준비(Windup) 뒤 마법사 둘레를 돌던 구슬 하나가 검은 잔상을 남기며 조준 지점(메이지 기준 최대 Range)으로
/// 날아가 커지고, 그 자리에서 마력 폭풍 구체로 바뀌어 띠가 휘감겨 든다. 터진 뒤 구슬은 마법사 곁에 다시 나타난다.
/// Duration 동안 띠들이 구체 둘레를 돌며 늘어나고 진해지다가 구체를 감싸 조이고, 그 순간 터져
/// Radius 안의 적에게 Damage를 한 번 주고 폭풍 중심에서 바깥으로 KnockbackDistance만큼 KnockbackTime 동안 밀어낸다.
/// 연출은 ArcaneStormVfx(3D 구체·띠·마력 파편)가 같은 시각표로 맡고, 피해와 넉백은 여기서 준다.
/// 시전 상태는 구체를 만든 순간 끝난다: 폭풍이 모이는 동안 마법사는 움직이고 다른 스킬도 쓸 수 있다.
/// </summary>
public class ArcaneStormSkill : SkillBehaviour
{
    // 폭풍 구체 중심의 바닥 위 높이 (연출)
    private const float EffectHeight = 1.2f;
    // 구슬이 폭풍 자리까지 나는 대략적인 시간. 바닥 표시가 차오르는 시간 계산에만 쓴다 (연출값)
    private const float OrbFlightSeconds = 0.35f;
    // 끌어당길 때 중심에서 이만큼 떨어진 곳에서 멈춘다 (적끼리 한 점에 겹치지 않게, 판정 여유값)
    private const float PullStopDistance = 0.6f;

    // 터진 뒤 구슬이 마법사 곁으로 돌아오기까지 (연출)
    private const float OrbReturnDelay = 0.4f;

    [SerializeField] private ArcaneStormVfx _stormPrefab;
    [Tooltip("폭발 범위 바닥 표시 (IndicatorStyle_Mage). 비어 있으면 표시하지 않는다")]
    [SerializeField] private IndicatorStyle _indicatorStyle;

    private readonly List<IDamageable> _targets = new();
    private SpellPreparation _preparation;
    private GroundIndicator _indicator;
    private PlayerAim _aim;
    // 마법사 둘레의 구슬을 폭풍 자리로 날려 보낸다 (없으면 폭풍이 그 자리에 바로 생긴다)
    private MageOrbLaunch _orbLaunch;

    // 마법 준비가 있으면 발사 모션은 준비를 마친 뒤에 재생한다
    protected override bool DeferMotion => _preparation != null;

    // 마법 준비(캐스팅) 중에만 회피를 막는다. 준비가 끝난 뒤에는 회피로 끊을 수 있다
    public override bool BlocksDodge => IsCasting && _preparation != null && _preparation.IsPreparing;

    protected override void Awake()
    {
        base.Awake();
        _preparation = GetComponent<SpellPreparation>();
        _aim = GetComponent<PlayerAim>();
        _orbLaunch = GetComponent<MageOrbLaunch>();
    }

    protected override void OnFinished()
    {
        if (_preparation != null)
        {
            _preparation.Abort();
        }

        // 준비 중에 끊겼으면 표시를 지운다. 폭풍이 시작됐으면 폭풍(Storm)이 표시를 가져가서 여기서는 비어 있다
        GroundIndicator.Release(ref _indicator);
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        Vector3 center = ClampToRange(context.AimPoint, context.Value(SkillKeys.Range));
        if (_aim != null && _aim.TryGroundHeight(center, out float groundY))
        {
            center.y = groundY;
        }

        // 준비부터 터질 때까지 폭발 범위가 차오른다 (구슬 비행 시간은 대략값)
        if (_indicatorStyle != null)
        {
            float untilBurst = context.Value(SkillKeys.Windup) + OrbFlightSeconds + context.Value(SkillKeys.Duration);
            _indicator = GroundIndicator.Get(_indicatorStyle, gameObject).Circle(center, context.Value(SkillKeys.Radius))
                                        .FillOver(untilBurst, false);
        }

        yield return SpellPreparation.Wait(_preparation, this, context.Value(SkillKeys.Windup),
                                           () => PlayCastMotion(context));

        // 구체 비행·폭풍·폭발은 시전(Run)과 따로 돈다: 마법사가 움직이거나 다른 스킬을 써도 폭풍은 제자리에서 터진다
        StartCoroutine(Storm(context, center));
    }

    private IEnumerator Storm(SkillCastContext context, Vector3 center)
    {
        // 표시는 이제 폭풍 몫이다 (시전이 끝나도 터질 때까지 남는다)
        GroundIndicator indicator = _indicator;
        _indicator = null;
        float buildUp = context.Value(SkillKeys.Duration);
        float radius = context.Value(SkillKeys.Radius);
        Vector3 stormPosition = center + Vector3.up * EffectHeight;

        var launch = new MageOrbLaunch.Launch();
        if (_orbLaunch != null && _stormPrefab != null)
        {
            yield return _orbLaunch.Fly(stormPosition, _stormPrefab.CoreDiameter * 0.9f, false, launch);
        }

        if (_stormPrefab != null)
        {
            ArcaneStormVfx storm = Instantiate(_stormPrefab, stormPosition, Quaternion.identity);
            storm.Play(buildUp, radius, center.y, launch.Source != null);
        }

        yield return new WaitForSeconds(buildUp);
        GroundIndicator.Release(ref indicator);
        Burst(context, center, radius);

        // 터지고 나면 날려 보낸 구슬이 마법사 곁에 다시 나타난다
        yield return new WaitForSeconds(OrbReturnDelay);
        if (_orbLaunch != null)
        {
            _orbLaunch.Return(launch);
        }
    }

    private void Burst(in SkillCastContext context, Vector3 center, float radius)
    {

        float damage = context.Value(SkillKeys.Damage);
        float knockback = context.Value(SkillKeys.KnockbackDistance);
        float knockbackTime = context.Value(SkillKeys.KnockbackTime);
        SkillTargeting.FindEnemies(context.Caster, center + Vector3.up * EffectHeight, radius, _targets);
        foreach (IDamageable target in _targets)
        {
            SkillDamage.Deal(context, target, damage, DamageKind.Skill);
            if (Mathf.Approximately(knockback, 0f) || target is not Component component ||
                !component.TryGetComponent(out IDisplaceable displaceable))
            {
                continue;
            }

            Vector3 away = component.transform.position - center;
            away.y = 0f;
            if (knockback < 0f)
            {
                // 음수면 중심으로 끌어당긴다 (특성 "응집하는 폭풍"). 중심을 지나치지 않게 남은 거리까지만
                float pull = Mathf.Min(-knockback, Mathf.Max(0f, away.magnitude - PullStopDistance));
                if (pull > 0f)
                {
                    displaceable.Displace(-away.normalized, pull, knockbackTime);
                }

                continue;
            }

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
