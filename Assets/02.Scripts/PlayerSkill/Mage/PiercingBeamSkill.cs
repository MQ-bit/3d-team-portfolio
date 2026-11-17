using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using BoneBreaker.Indicators;
using UnityEngine;

/// <summary>
/// 메이지 R 관통 광선: 마법 준비(Windup) 뒤 마법사 둘레의 구슬 하나가 조준 지점(메이지 기준 최대 Range)으로 날아가 공중에 멈추고,
/// 그 자리에서 MinBeams~MaxBeams개의 광선을 사방으로 쏜다. 광선은 구슬에서 바닥까지 비스듬히 내리꽂히고,
/// 광선마다 다른 동선(BeamPath: 나선·지그재그·꽃잎 고리·늦은 소용돌이·직선 돌진)으로 MinSweepSpeed~MaxSweepSpeed(도/초) 안에서 돌며
/// Duration 동안 Radius에서 MinRadius까지 모여 들어 바닥을 긋는다.
/// 벽에 막히면 그 앞까지만 닿는다.
/// Duration 동안 TickInterval마다(최대 MaxTicks번) 어느 광선에든 닿은 적에게 TickDamage를 준다. 광선 여러 개에 닿아도 틱마다 한 번이다.
/// 시전이 끝날 때까지 마법사는 제자리에 선다. 연출(광선·그을림 데칼)은 PrismBeamVfx가 맡는다.
/// </summary>
public class PiercingBeamSkill : SkillBehaviour
{
    // 구슬이 멈추는 바닥 위 높이, 광선 판정 상자의 위아래 반높이 (연출·판정 여유값)
    private const float HubHeight = 2.4f;
    private const float BeamHalfHeight = 1.2f;
    private const float MinTickInterval = 0.05f;
    // 다 쓰고 구슬이 사라진 뒤 마법사 곁으로 돌아오기까지 (연출)
    private const float OrbReturnDelay = 0.3f;

    [SerializeField] private PrismBeamVfx _vfxPrefab;
    [Tooltip("광선 범위 바닥 표시 (IndicatorStyle_Mage). 비어 있으면 표시하지 않는다")]
    [SerializeField] private IndicatorStyle _indicatorStyle;
    [Tooltip("구슬이 광선을 쏘는 동안의 크기(지름, m)")]
    [SerializeField] private float _hubDiameter = 0.7f;

    private readonly List<IDamageable> _targets = new();
    private readonly HashSet<IDamageable> _tickHits = new();
    private SpellPreparation _preparation;
    private GroundIndicator _indicator;
    private PlayerAim _aim;
    private MageOrbLaunch _orbLaunch;
    private MageOrbLaunch.Launch _launch;
    private PrismBeamVfx _vfx;

    // 마법 준비가 있으면 발사 모션은 준비를 마친 뒤에 재생한다
    protected override bool DeferMotion => _preparation != null;

    // 마법 준비(캐스팅) 중에만 회피를 막는다. 준비가 끝난 뒤에는 회피로 끊을 수 있다
    public override bool BlocksDodge => IsCasting && _preparation != null && _preparation.IsPreparing;

    protected override void Awake()
    {
        base.Awake();
        _aim = GetComponent<PlayerAim>();
        _preparation = GetComponent<SpellPreparation>();
        _orbLaunch = GetComponent<MageOrbLaunch>();
    }

    // 발사 모션은 광선을 쏘는 시간에 맞춘다
    protected override float GetMotionDuration(in SkillCastContext context)
    {
        return context.Value(SkillKeys.Duration);
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        SetMoveSpeedScale(0f);
        Vector3 ground = ClampToRange(context.AimPoint, context.Value(SkillKeys.Range));
        if (_aim != null && _aim.TryGroundHeight(ground, out float groundY))
        {
            ground.y = groundY;
        }

        Vector3 toTarget = ground - transform.position;
        toTarget.y = 0f;
        if (_aim != null && toTarget.sqrMagnitude > 0.01f)
        {
            _aim.Face(toTarget);
        }

        // 준비와 구슬 비행 동안 광선이 쓸 범위가 차오른다. 광선이 나오면 광선과 그을림 자국이 범위를 보여 주므로 지운다
        if (_indicatorStyle != null)
        {
            _indicator = GroundIndicator.Get(_indicatorStyle, gameObject).Circle(ground, context.Value(SkillKeys.Radius))
                                        .FillOver(context.Value(SkillKeys.Windup), false);
        }

        yield return SpellPreparation.Wait(_preparation, this, context.Value(SkillKeys.Windup),
                                           () => PlayCastMotion(context));

        if (_indicator != null)
        {
            _indicator.SetFill(1f).SetLocked(true);
        }

        Vector3 hub = ground + Vector3.up * HubHeight;
        _launch = new MageOrbLaunch.Launch();
        if (_orbLaunch != null)
        {
            yield return _orbLaunch.Fly(hub, _hubDiameter, true, _launch);
        }

        GroundIndicator.Release(ref _indicator);

        BeamPath[] beams = CreateBeams(context);
        float radius = context.Value(SkillKeys.Radius);
        float duration = context.Value(SkillKeys.Duration);
        float interval = Mathf.Max(MinTickInterval, context.Value(SkillKeys.TickInterval));
        int maxTicks = Mathf.RoundToInt(context.Value(SkillKeys.MaxTicks));

        if (_vfxPrefab != null)
        {
            _vfx = Instantiate(_vfxPrefab, hub, Quaternion.identity);
            _vfx.Play(beams.Length, _launch.Flyer != null ? _launch.Flyer.transform : null);
        }

        var ends = new Vector3[beams.Length];
        float innerRadius = Mathf.Clamp(context.Value(SkillKeys.MinRadius), 0f, radius);
        float nextTick = 0f;
        int ticks = 0;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            // 광선마다 제 동선(BeamPath)을 따라 바깥(radius)에서 안쪽(innerRadius)으로 모인다
            float k = Mathf.Clamp01(elapsed / duration);
            for (int i = 0; i < beams.Length; i++)
            {
                beams[i].Evaluate(elapsed, k, radius, innerRadius, out float angle, out float reach);
                ends[i] = BeamEnd(ground, hub, angle, reach);
                if (_vfx != null)
                {
                    _vfx.SetBeam(i, hub, ends[i]);
                }
            }

            if (elapsed >= nextTick && (maxTicks <= 0 || ticks < maxTicks))
            {
                Tick(context, ground, ends);
                ticks++;
                nextTick += interval;
            }

            yield return null;
        }
    }

    protected override void OnFinished()
    {
        if (_preparation != null)
        {
            _preparation.Abort();
        }

        GroundIndicator.Release(ref _indicator);
        if (_vfx != null)
        {
            _vfx.Stop();
            _vfx = null;
        }

        // 구슬 복제본은 연출이 줄여서 지우고, 원래 구슬은 잠시 뒤 마법사 곁에 다시 나타난다
        if (_launch != null)
        {
            if (_launch.Flyer != null)
            {
                Destroy(_launch.Flyer, PrismBeamVfx.HubShrinkSeconds);
            }

            // 마법사가 꺼지는 중(OnDisable → Cancel)에는 코루틴을 시작할 수 없어 바로 되돌린다
            if (_orbLaunch != null && isActiveAndEnabled)
            {
                StartCoroutine(ReturnOrb(_launch));
            }
            else if (_orbLaunch != null)
            {
                _orbLaunch.Return(_launch);
            }

            _launch = null;
        }
    }

    private IEnumerator ReturnOrb(MageOrbLaunch.Launch launch)
    {
        yield return new WaitForSeconds(OrbReturnDelay);
        _orbLaunch.Return(launch);
    }

    // 광선 수와 각자의 동선을 정한다. 시작 방향은 고르게 나눈 뒤 조금씩 흔들고,
    // 동선 모양은 섞은 목록에서 차례로 꺼내 이웃한 광선끼리 겹치지 않게 한다
    private static BeamPath[] CreateBeams(in SkillCastContext context)
    {
        int min = Mathf.Max(1, Mathf.RoundToInt(context.Value(SkillKeys.MinBeams)));
        int max = Mathf.Max(min, Mathf.RoundToInt(context.Value(SkillKeys.MaxBeams)));
        float minSpeed = context.Value(SkillKeys.MinSweepSpeed);
        float maxSpeed = Mathf.Max(minSpeed, context.Value(SkillKeys.MaxSweepSpeed));
        var beams = new BeamPath[Random.Range(min, max + 1)];
        float step = 360f / beams.Length;
        float offset = Random.Range(0f, 360f);

        var styles = (BeamPath.Style[])System.Enum.GetValues(typeof(BeamPath.Style));
        for (int i = styles.Length - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (styles[i], styles[j]) = (styles[j], styles[i]);
        }

        for (int i = 0; i < beams.Length; i++)
        {
            float angle = offset + step * i + Random.Range(-step * 0.15f, step * 0.15f);
            beams[i] = BeamPath.Create(styles[i % styles.Length], angle, minSpeed, maxSpeed);
        }

        return beams;
    }

    // 광선이 바닥에 닿는 끝점. 구슬에서 바닥 쪽으로 비스듬히 내리꽂히고, 벽이 있으면 그 앞에서 멈춘다
    private Vector3 BeamEnd(Vector3 ground, Vector3 hub, float angle, float radius)
    {
        Vector3 direction = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
        Vector3 end = ground + direction * radius;
        float length = Vector3.Distance(hub, end);
        float blocked = SkillTargeting.GetBlockedDistance(gameObject, hub, (end - hub) / length, length);
        return blocked < length ? hub + (end - hub) / length * blocked : end;
    }

    // 어느 광선에든 닿은 적에게 한 번씩 피해를 준다 (광선은 바닥 위 띠로 본다)
    private void Tick(in SkillCastContext context, Vector3 ground, Vector3[] ends)
    {
        _tickHits.Clear();
        float halfWidth = context.Value(SkillKeys.Width) * 0.5f;
        float damage = context.Value(SkillKeys.TickDamage);
        foreach (Vector3 end in ends)
        {
            Vector3 flat = end - ground;
            flat.y = 0f;
            float length = flat.magnitude;
            if (length < 0.01f)
            {
                continue;
            }

            var halfExtents = new Vector3(halfWidth, BeamHalfHeight, length * 0.5f);
            Vector3 middle = ground + flat * 0.5f + Vector3.up * BeamHalfHeight;
            SkillTargeting.FindEnemiesInBox(gameObject, middle, halfExtents, Quaternion.LookRotation(flat), _targets);
            foreach (IDamageable target in _targets)
            {
                if (_tickHits.Add(target))
                {
                    SkillDamage.Deal(context, target, damage, DamageKind.SkillTick);
                }
            }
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
