using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 메이지 E 마력 폭풍: 마법 준비(Windup) 뒤 마법사 둘레를 돌던 구슬 하나가 검은 잔상을 남기며 조준 지점(메이지 기준 최대 Range)으로
/// 날아가 커지고, 그 자리에서 마력 폭풍 구체로 바뀌어 띠가 휘감겨 든다. 날려 보낸 구슬은 소모되어 마법 구슬 회복 시간이 지나야 다시 생긴다
/// (MageOrbMana가 없으면 터진 뒤 마법사 곁에 다시 나타난다).
/// Duration 동안 띠들이 구체 둘레를 돌며 늘어나고 진해지다가 구체를 감싸 조이고, 그 순간 터져
/// Radius 안의 적에게 Damage를 한 번 주고, 그보다 넓은 파장(Radius × WaveRadiusMul) 안의 적 모두를
/// 폭풍 중심에서 바깥으로 KnockbackDistance만큼 KnockbackTime 동안 밀어내며 KnockdownTime 동안 넘어뜨린다.
/// 연출은 ArcaneStormVfx(3D 구체·띠·마력 파편)가 같은 시각표로 맡고, 피해와 넉백은 여기서 준다.
/// 시전 상태는 구체를 만든 순간 끝난다: 폭풍이 모이는 동안 마법사는 움직이고 다른 스킬도 쓸 수 있다.
/// 중독의 구슬(Q)의 마나 증폭 공간 안에서 터지면 피해와 폭발 범위(파장 포함)가 Q 데이터의 ZoneAmplify배가 된다 (VenomOrbSkill.AmplifyAt).
/// 이때는 진한 보라 마나 기운(_amplifiedWrapPrefab)이 폭풍을 감싸 모여들다가 폭풍과 함께 보라 폭발(_amplifiedBurstPrefab)로 터진다.
/// </summary>
public class ArcaneStormSkill : SkillBehaviour
{
    // 폭풍 구체 중심의 바닥 위 높이 (연출)
    private const float EffectHeight = 1.2f;
    // 끌어당길 때 중심에서 이만큼 떨어진 곳에서 멈춘다 (적끼리 한 점에 겹치지 않게, 판정 여유값)
    private const float PullStopDistance = 0.6f;
    // 폭풍에 맞아 죽는 적은 뼈 조각이 이 배율로 세게 흩어진다 (밀어내기와 같은 느낌, 폭탄병 자폭 2.2와 비슷하게)
    private const float DeathBlastScale = 2.4f;

    // 터진 뒤 구슬이 마법사 곁으로 돌아오기까지 (연출)
    private const float OrbReturnDelay = 0.4f;

    [SerializeField] private ArcaneStormVfx _stormPrefab;
    [Header("마나 증폭 공간 안에서 터질 때 (중독의 구슬 Q 연계)")]
    [Tooltip("폭풍을 감싸 모여드는 진한 보라 마나 기운 (반지름 1m 기준으로 만들어 폭발 반지름만큼 키운다, ManaFieldVfx 막 포함)")]
    [SerializeField] private GameObject _amplifiedWrapPrefab;
    [Tooltip("감싼 기운이 폭풍과 함께 터지는 보라 폭발 (반지름 1m 기준, 폭발 반지름만큼 키운다)")]
    [SerializeField] private GameObject _amplifiedBurstPrefab;
    [Tooltip("감싸는 막의 크기 (폭발 반지름에 대한 비율, 폭풍 구체를 감싸는 정도)")]
    [SerializeField] private float _wrapShellRatio = 0.45f;
    [SerializeField] private float _wrapFadeSeconds = 0.25f;

    private readonly List<IDamageable> _targets = new();
    private SpellPreparation _preparation;
    private PlayerAim _aim;
    // 마법사 둘레의 구슬을 폭풍 자리로 날려 보낸다 (없으면 폭풍이 그 자리에 바로 생긴다)
    private MageOrbLaunch _orbLaunch;
    private MageOrbMana _mana;
    // 이번 시전이 폭풍을 띄웠는지 (구슬은 폭풍이 날려 보낸다)
    private bool _released;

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
        _mana = GetComponent<MageOrbMana>();
    }

    protected override void OnFinished()
    {
        if (_preparation != null)
        {
            _preparation.Abort();
        }

        // 폭풍을 띄우기 전에 끊겼으면 잡아 둔 구슬을 돌려준다 (띄웠으면 폭풍이 구슬을 날려 보낸다)
        if (!_released && _mana != null)
        {
            _mana.RefundReserved();
        }
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        _released = false;
        // 캐스팅(준비) 동안만 제자리에 선다. 폭풍을 띄우면 시전이 끝나 다시 움직인다
        SetMoveSpeedScale(0f);
        Vector3 center = ClampToRange(context.AimPoint, context.Value(SkillKeys.Range));
        if (_aim != null && _aim.TryGroundHeight(center, out float groundY))
        {
            center.y = groundY;
        }

        // 폭풍을 띄울 곳으로 몸을 돌리고, 준비하는 동안 그 방향을 유지한다
        SkillFacing.FaceAim(_aim, transform.position, center, context.Value(SkillKeys.Windup));

        yield return SpellPreparation.Wait(_preparation, this, context.Value(SkillKeys.Windup),
                                           () => PlayCastMotion(context));

        // 구체 비행·폭풍·폭발은 시전(Run)과 따로 돈다: 마법사가 움직이거나 다른 스킬을 써도 폭풍은 제자리에서 터진다
        _released = true;
        StartCoroutine(Storm(context, center));
    }

    private IEnumerator Storm(SkillCastContext context, Vector3 center)
    {
        float buildUp = context.Value(SkillKeys.Duration);
        float radius = context.Value(SkillKeys.Radius);
        Vector3 stormPosition = center + Vector3.up * EffectHeight;

        var launch = new MageOrbLaunch.Launch();
        if (_orbLaunch != null && _stormPrefab != null)
        {
            yield return _orbLaunch.Fly(stormPosition, _stormPrefab.CoreDiameter * 0.9f, false, launch);
        }

        // 구슬을 날려 보내지 못했으면(구슬 발사 없음) 잡아 둔 구슬 하나를 여기서 쓴다.
        // 잡아 둔 구슬을 모두 지우면 그사이 영창 중인 다음 마법의 구슬까지 사라지므로 하나만 쓴다
        if (_mana != null && launch.Source == null)
        {
            _mana.TakeReserved();
        }

        // 중독의 구슬(Q)이 연 마나 증폭 공간 안에서 터지면 피해와 폭발 범위(파장 포함)가 그 배율만큼 커진다
        float amplify = VenomOrbSkill.AmplifyAt(gameObject, center);
        radius *= amplify;
        float waveRadius = radius * context.Value(SkillKeys.WaveRadiusMul);
        // 증폭되면 진한 보라 마나 기운이 폭풍을 감싸 모여들다가, 폭풍과 함께 터진다
        GameObject wrap = amplify > 1f ? SpawnWrap(stormPosition, radius) : null;
        // 11/29 (송재현): 띠가 감겨 드는 동안 차오르는 소리, 터질 때 폭발음(BurstAfter)
        SoundManager.Play(SoundId.Skill_Storm_Build, stormPosition, context.Caster);
        if (_stormPrefab != null)
        {
            ArcaneStormVfx storm = Instantiate(_stormPrefab, stormPosition, Quaternion.identity);
            // 특성 "응집하는 폭풍"으로 밀어내기 거리가 음수면 끌어당기는 폭발로 보인다 (파장·파편이 중심으로 조여 든다)
            bool implode = context.Value(SkillKeys.KnockbackDistance) < 0f;
            storm.Play(buildUp, radius, center.y, launch.Source != null, waveRadius, implode);
            // 폭발 시각은 폭풍 오브젝트가 센다: 그사이 마법사가 꺼져도(코루틴이 멈춰도) 폭풍은 연출대로 터진다.
            // 적은 폭풍 쪽을 보고 뒤로 넘어지도록 폭풍 오브젝트를 넘어뜨린 쪽으로 넘긴다
            storm.StartCoroutine(BurstAfter(context, center, radius, waveRadius, amplify, buildUp, storm.gameObject, wrap));
            yield return new WaitForSeconds(buildUp);
        }
        else
        {
            yield return BurstAfter(context, center, radius, waveRadius, amplify, buildUp, null, wrap);
        }

        // 터지고 나면 날려 보낸 구슬이 마법사 곁에 다시 나타난다
        yield return new WaitForSeconds(OrbReturnDelay);
        if (_orbLaunch != null)
        {
            _orbLaunch.Return(launch);
        }
    }

    private IEnumerator BurstAfter(SkillCastContext context, Vector3 center, float radius, float waveRadius, float damageMul,
                                   float buildUp, GameObject knockdownSource, GameObject wrap)
    {
        yield return new WaitForSeconds(buildUp);
        SoundManager.Play(SoundId.Skill_Storm_Burst, center + Vector3.up * EffectHeight, context.Caster);
        Burst(context, center, radius, waveRadius, damageMul, knockdownSource);
        if (wrap != null || damageMul > 1f)
        {
            BurstWrap(center + Vector3.up * EffectHeight, radius, wrap);
        }
    }

    // 증폭된 폭풍을 감싸는 보라 마나 기운: 반지름 1m 기준 프리팹을 폭발 반지름만큼 키우고, 막(ManaFieldVfx)이 폭풍 구체를 감싸게 한다
    private GameObject SpawnWrap(Vector3 position, float radius)
    {
        if (_amplifiedWrapPrefab == null)
        {
            return null;
        }

        GameObject wrap = Instantiate(_amplifiedWrapPrefab, position, Quaternion.identity);
        wrap.transform.localScale = Vector3.one * radius;
        if (wrap.TryGetComponent(out ManaFieldVfx shell))
        {
            // 막 크기는 루트 크기(radius)에 곱해지므로 비율만 넘긴다
            shell.Begin(_wrapShellRatio);
        }

        return wrap;
    }

    // 폭풍이 터지는 순간 감싼 기운을 거두고 보라 폭발을 터뜨린다
    private void BurstWrap(Vector3 position, float radius, GameObject wrap)
    {
        if (wrap != null)
        {
            if (wrap.TryGetComponent(out ManaFieldVfx shell))
            {
                shell.End(_wrapFadeSeconds);
            }

            foreach (ParticleSystem particles in wrap.GetComponentsInChildren<ParticleSystem>())
            {
                particles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }

            Destroy(wrap, 1.5f);
        }

        if (_amplifiedBurstPrefab != null)
        {
            GameObject burst = Instantiate(_amplifiedBurstPrefab, position, Quaternion.identity);
            burst.transform.localScale = Vector3.one * radius;
        }
    }

    // 피해는 radius 안에만 주고, 밀어내기와 넘어뜨리기는 그보다 넓은 파장(waveRadius) 안의 적 모두에게 건다.
    // damageMul은 마나 증폭 공간 배율이다 (공간 밖이면 1)
    private void Burst(in SkillCastContext context, Vector3 center, float radius, float waveRadius, float damageMul,
                       GameObject knockdownSource)
    {
        float damage = context.Value(SkillKeys.Damage) * damageMul;
        float knockback = context.Value(SkillKeys.KnockbackDistance);
        float knockbackTime = context.Value(SkillKeys.KnockbackTime);
        float knockdownTime = context.Value(SkillKeys.KnockdownTime);
        Vector3 origin = center + Vector3.up * EffectHeight;
        SkillTargeting.FindEnemies(context.Caster, origin, radius, _targets);
        foreach (IDamageable target in _targets)
        {
            DealPushing(context, target, damage, knockback > 0f);
        }

        // 피해에 죽은 적은 다시 찾을 때 빠진다
        SkillTargeting.FindEnemies(context.Caster, origin, Mathf.Max(radius, waveRadius), _targets);
        foreach (IDamageable target in _targets)
        {
            Push(target, center, knockback, knockbackTime);
            // 밀어내기를 먼저 건다: 넘어진 적은 밀리지 않는다 (넘어짐 상태는 끌림·밀림을 받지 않는다)
            SkillDamage.ApplyKnockdown(context, target, knockdownTime, knockdownSource);
        }
    }

    // 폭풍 중심에서 바깥으로 knockback만큼 민다. 음수면 중심으로 끌어당긴다 (특성 "응집하는 폭풍")
    private static void Push(IDamageable target, Vector3 center, float knockback, float knockbackTime)
    {
        if (Mathf.Approximately(knockback, 0f) || target is not Component component ||
            !component.TryGetComponent(out IDisplaceable displaceable))
        {
            return;
        }

        Vector3 away = component.transform.position - center;
        away.y = 0f;
        if (knockback < 0f)
        {
            // 중심을 지나치지 않게 남은 거리까지만 끈다
            float pull = Mathf.Min(-knockback, Mathf.Max(0f, away.magnitude - PullStopDistance));
            if (pull > 0f)
            {
                displaceable.Displace(-away.normalized, pull, knockbackTime, DisplaceKind.Pull);
            }

            return;
        }

        if (away.sqrMagnitude < 0.0001f)
        {
            Vector2 random = Random.insideUnitCircle.normalized;
            away = new Vector3(random.x, 0f, random.y);
        }

        displaceable.Displace(away.normalized, knockback, knockbackTime, DisplaceKind.Push);
    }

    // 피해를 준다. 밀어내는 폭풍에 맞아 죽는 적은 그 자리에서 쓰러지는 대신 뼈 조각이 세게 흩어져 날아간다.
    // 죽었는지는 피해를 줘야 알 수 있어, 미리 폭발 흩어짐을 걸어 두고 살아남으면 되돌린다 (흩어짐은 사망 순간에 한 번 쓰인다)
    private static void DealPushing(in SkillCastContext context, IDamageable target, float damage, bool pushes)
    {
        BoneBreaker.Enemy.BoneScatter scatter = null;
        if (pushes && target is Component component)
        {
            scatter = component.GetComponentInParent<BoneBreaker.Enemy.BoneScatter>();
        }

        if (scatter != null)
        {
            scatter.PrepareExplosion(DeathBlastScale);
        }

        DamageResult result = SkillDamage.Deal(context, target, damage, DamageKind.Skill);
        if (scatter != null && !result.IsKilled)
        {
            scatter.PrepareExplosion(0f);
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
