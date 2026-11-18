using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 공격: 좌클릭 연속 베기(MG07)와 우클릭 대지 베기(MG13). 수치는 직업 데이터(ClassStatsData)의 평타·강공격 스킬에서 읽는다.
/// 행동은 한 번에 하나이고, 우클릭이 좌클릭보다 우선이다(우클릭이 진행 중인 평타를 끊는다).
/// </summary>
[RequireComponent(typeof(PlayerAnimator), typeof(PlayerMovement), typeof(PlayerAim))]
[RequireComponent(typeof(CombatEvents))]
public class BerserkerAttack : MonoBehaviour, IInterruptible
{
    // 평타 스킬 데이터의 Values 순서가 콤보 번호다 (1타, 2타, 3타)
    private const int ComboCount = 3;
    private const string IntervalKey = "Interval";
    // 평타 공격 속도 배율. 실제 간격 = Interval / 배율. 에셋 값만 바꿔 밸런스를 조절한다 (없으면 1배)
    private const string AttackSpeedMulKey = "AttackSpeedMul";

    // 직전 행동이 끝난 뒤 이 시간(초) 안에 다시 누르지 않으면 콤보가 처음(1타)으로 돌아간다
    private const string ComboResetKey = "ComboResetTime";

    // 각 타의 판정 시점: 손이 가장 빠르게 움직이는 지점의 시작 간격 대비 비율 (모션 속도 분석 값, 모션에 묶여 있어 코드에 둔다)
    private static readonly float[] BasicHitTimeRatios = { 0.45f, 0.45f, 0.50f };

    // 각 타 모션 클립의 원래 길이(초, 배속 1). 평타 간격(Interval)에 맞춰 모션을 줄이는 배속 = 클립 길이 / 간격 (애니메이션 클립 길이라 코드에 둔다)
    private static readonly float[] BasicClipSeconds = { 1.00f, 1.63f, 2.40f };

    // shortcut: 범위 안 콜라이더가 32개를 넘으면 넘친 만큼은 맞지 않는다. 레이어 마스크로 지형을 거르면 줄어든다. 적이 이만큼 몰리면 늘린다.
    private const int MaxOverlapCount = 32;

    // 벽 뒤 판정: 가슴 높이에서 대상까지 선을 쏜다. 피해를 받는 대상(적·동료)은 가리지 않는 것으로 본다
    private const float SightHeight = 1f;

    // shortcut: 선 위 콜라이더가 8개를 넘으면 넘친 만큼은 가림 판정에서 빠진다. 벽 둘 이상을 사이에 두는 경우가 드물다고 본다. 늘려야 하면 늘린다.
    private const int MaxSightHits = 8;

    private enum PendingHit { None, Basic, Heavy }

    [SerializeField] private ClassStatsData _classStats;

    [Header("연출")]
    [Tooltip("도끼날 끝에 단 TrailRenderer. 직접 켜지 않고 날 중심 위치와 궤적 재질을 얻는 데만 쓴다. 비워 두면 궤적 없이 판정만 한다")]
    [SerializeField] private TrailRenderer[] _axeTrails;
    [Tooltip("대지 베기 도끼 궤적을 미리 구운 데이터 (Tools/Player/Bake Berserker heavy trail). 비워 두면 매 프레임 직접 그린다")]
    [SerializeField] private BakedSweepData _heavySweep;
    [Tooltip("대지 베기가 땅을 내려치는 순간 사거리 끝에 띄우는 균열·파편 (VFX_BZ_EarthSlash). 비워 두면 판정만 한다")]
    [SerializeField] private GameObject _heavyImpactEffect;
    [SerializeField] private Material _heavyDustMaterial;
    [SerializeField] private Material _heavyCrackMaterial;
    [SerializeField] private Material _heavyCrackHeatMaterial;
    [Tooltip("크랙 텍스처의 균열 픽셀에서 추출한 위치. x는 중심 기준, y는 전방 진행 비율")]
    [SerializeField] private Vector2[] _heavyCrackSamples;
    [SerializeField] private Vector4[] _heavyCrackLightSegments;

    [Tooltip("대지 베기가 벽 뒤 적을 거를 때 가림으로 보는 레이어 (Ground·Environment)")]
    [SerializeField] private LayerMask _sightMask;

    private readonly Collider[] _overlaps = new Collider[MaxOverlapCount];
    private readonly HashSet<IDamageable> _hitTargets = new();
    private readonly RaycastHit[] _sightHits = new RaycastHit[MaxSightHits];

    private SkillData _basic;
    private SkillData _heavy;
    private PlayerAnimator _animator;
    private PlayerMovement _movement;
    private PlayerAim _aim;
    private ICombatEvents _combatEvents;
    private CharacterControl _control;
    private BerserkerFury _fury;   // 없으면 배율 1
    private ITraitRunner _traits;  // 없으면 특성이 바꾼 수치 없이 데이터 값을 쓴다
    private SkillCooldowns _cooldowns;  // 우클릭 쿨타임을 맡긴다. 없으면 아래 _nextHeavyTime으로 센다
    private bool _heavyRequested; // 우클릭이 방향을 돌고 있는 중에는 좌클릭 요청이 그것을 덮어쓰지 않게 한다
    private float _basicMoveScale;
    private float _heavyMoveScale;
    private float _comboResetSeconds;
    private float _heavySpeed;
    private float _heavyWindup;
    private float _heavyRecovery;
    private float _heavyCooldown;

    private PendingHit _pendingHit;
    private BerserkerSwingTrail _swingTrail;
    private float _hitTime;
    private float _actionEndTime;
    private float _nextHeavyTime;
    private int _comboIndex;
    private int _swingIndex;
    private bool _isHeavy;
    private BerserkerHeavyGroundFx _groundFx;
    private bool _isSlowed;

    /// <summary>가장 최근에 시작한 평타의 타수(1~3). 평타 적중(HitLanded)은 베는 순간 안에서 올라오므로, 특성이 그 안에서 읽으면 방금 맞힌 타수다.</summary>
    public int SwingRank => _swingIndex + 1;

    // 우클릭을 쓸 수 있는가: SkillCooldowns가 있으면 그 충전을, 없으면 직접 센 시각을 본다
    private bool HeavyReady => _cooldowns != null ? _cooldowns.GetCharges(SkillSlot.Heavy) > 0 : Time.time >= _nextHeavyTime;

    /// <summary>
    /// 대지 베기 판정이 발생할 때마다(적을 맞혔는지와 상관없이, 피해를 주기 직전) 그 시전의 CastId와 함께 올라온다.
    /// "N번째 시전마다" 같은 특성이 빗나간 시전도 세는 데 쓴다.
    /// </summary>
    public event System.Action<int> HeavyStruck;

    /// <summary>지금(켜 둔 특성 반영) 대지 베기 충격파가 닿는 거리: 사거리 + 충격 거리. 확인 화면이 읽는다.</summary>
    public float HeavyReach => HeavyRange() + HeavyStat("ShockDistance");

    /// <summary>가장 최근 대지 베기의 사거리와 충격파가 닿은 거리(m). 아직 안 썼으면 0. 확인 화면이 읽는다.</summary>
    public float LastHeavyRange { get; private set; }

    public float LastHeavyReach { get; private set; }

    private void Reset()
    {
        _sightMask = GameLayers.TerrainMask;
    }

    private void Awake()
    {
        _animator = GetComponent<PlayerAnimator>();
        _movement = GetComponent<PlayerMovement>();
        _aim = GetComponent<PlayerAim>();
        _combatEvents = GetComponent<ICombatEvents>();
        _control = GetComponent<CharacterControl>();
        TryGetComponent(out _fury);
        TryGetComponent(out _traits);
        TryGetComponent(out _cooldowns);
        _basic = _classStats.GetSkill(SkillSlot.Basic);
        _heavy = _classStats.GetSkill(SkillSlot.Heavy);

        // 자주 쓰는 값은 한 번만 읽어 둔다 (프레임마다 데이터를 뒤지지 않는다)
        _basicMoveScale = _basic.Get(Stat.MoveSpeedMul, 1, 1f);
        _comboResetSeconds = _basic.Get(ComboResetKey, 1, 0.8f);
        _heavyMoveScale = _heavy.Get(Stat.MoveSpeedMul, 1, 1f);
        // 모션 속도 배율: 시간(Windup·Recovery)은 배속 1일 때의 값이라 배율로 나눠 쓴다 (평타 Interval과 같은 방식)
        _heavySpeed = Mathf.Max(_heavy.Get(AttackSpeedMulKey, 1, 1f), 0.01f);
        _heavyWindup = _heavy.Get(Stat.Windup, 1) / _heavySpeed;
        _heavyRecovery = _heavy.Get(Stat.Recovery, 1) / _heavySpeed;
        _heavyCooldown = _heavy.Get(Stat.Cooldown, 1);
        _swingTrail = new BerserkerSwingTrail(transform, _axeTrails, _heavySweep);
        _groundFx = new BerserkerHeavyGroundFx(transform, _swingTrail, _heavyImpactEffect,
            _heavyDustMaterial, _heavyCrackMaterial, _heavyCrackHeatMaterial, _heavyCrackSamples, _heavyCrackLightSegments);
    }

    private System.Collections.IEnumerator Start()
    {
        // 우클릭 쿨타임을 Heavy 슬롯에 등록한다: HUD가 읽고, 특성의 Cooldown 수정과 DebugManager의 쿨타임 끄기가 Q·E·R과 같게 적용된다
        if (_cooldowns != null)
            _cooldowns.Register(SkillSlot.Heavy, _heavy);


        // 지면 연출을 한 프레임 렌더링시켜 첫 사용 때의 끊김을 미리 치른다
        _groundFx.Warmup(FlatForward());
        yield return null;
        _groundFx.EndWarmup();
    }

    private void LateUpdate()
    {
        // Animator가 이번 프레임의 날 위치를 갱신한 뒤 판정·지면 연출을 시작한다.
        if (_pendingHit != PendingHit.None && Time.time >= _hitTime)
        {
            PendingHit hit = _pendingHit;
            _pendingHit = PendingHit.None;
            if (hit == PendingHit.Basic)
                StrikeBasic();
            else
                StrikeHeavy();
        }

        _swingTrail.Tick(Time.time);
    }

    private void OnDestroy()
    {
        _swingTrail?.Dispose();
        _groundFx?.Dispose();
    }

    private void Update()
    {
        if (_aim.IsStopped || _animator.IsDodging || _movement.IsLeaping)
        {
            _pendingHit = PendingHit.None;
            _swingTrail.Stop();
            _heavyRequested = false;
            _aim.CancelFacing();
            if (_isSlowed) SetSlowed(false, 1f);
            return;
        }
        if (!_aim.IsTurning) _heavyRequested = false;
        // 공격은 입력이 오면 먼저 공격 방향으로 돌고, 회전이 끝난 뒤에 시작한다 (PlayerAim.Face의 콜백)
        // 스킬 시전 중에는 평타·강공격 입력을 받지 않는다
        // 입력은 조종 의도(Intent)에서만 읽는다: 플레이어(PlayerControl)든 AI(AIControl)든 같은 경로
        bool heavyPressed = _control.Intent.HeavyPressed;
        bool basicHeld = _control.Intent.BasicHeld;
        // 해당 프레임의 타격을 LateUpdate에서 처리하기 전에 다음 모션이 덮어쓰지 않게 한다.
        bool hitDue = _pendingHit != PendingHit.None && Time.time >= _hitTime;
        if (!_animator.IsCastingSkill && !hitDue)
        {
            bool isHeavyBusy = _isHeavy && Time.time < _actionEndTime;
            if (heavyPressed && !isHeavyBusy && HeavyReady)
            {
                _heavyRequested = true;
                _aim.Face(_aim.AttackDirection, StartHeavy);
            }
            else if (!_heavyRequested && !_aim.IsTurning && basicHeld && Time.time >= _actionEndTime)
            {
                _aim.Face(_aim.AttackDirection, StartBasic);
            }
        }

        // 행동이 끝나는 순간에만 감속을 푼다
        if (_isSlowed && Time.time >= _actionEndTime)
            SetSlowed(false, 1f);
    }

    private void OnDisable()
    {
        CancelActions();
    }

    /// <summary>조종이 바뀌거나 꺼질 때: 예약된 타격·방향 요청·이동 감속을 정리한다.</summary>
    public void CancelActions()
    {
        _aim.CancelFacing();
        _pendingHit = PendingHit.None;
        _swingTrail?.Stop();
        _heavyRequested = false;
        if (_isSlowed)
            SetSlowed(false, 1f);
    }

    private void SetSlowed(bool slowed, float scale)
    {
        _isSlowed = slowed;
        if (slowed)
            _movement.SetSpeedScale(this, scale);
        else
            _movement.ClearSpeedScale(this);
    }

    private void StartBasic()
    {
        if (_animator.IsCastingSkill)   // 방향을 도는 사이에 스킬이 시작됐으면 버린다
            return;

        // 타이머를 따로 돌리지 않는다: 다음 타를 시작하는 순간에만 직전 행동이 끝난 시각과 비교한다
        if (Time.time - _actionEndTime > _comboResetSeconds)
            _comboIndex = 0;

        _isHeavy = false;
        _swingIndex = _comboIndex;
        float interval = _basic.Get(IntervalKey, _swingIndex + 1) / Mathf.Max(_basic.Get(AttackSpeedMulKey, 1, 1f), 0.01f);
        _animator.PlayAttack(_swingIndex, BasicClipSeconds[_swingIndex] / Mathf.Max(interval, 0.01f));

        _pendingHit = PendingHit.Basic;
        _hitTime = Time.time + interval * BasicHitTimeRatios[_swingIndex];
        _actionEndTime = Time.time + interval;
        // 1·2타는 준비·복귀 동작을 제외하고 도끼가 타격하는 구간에만 잔상을 남긴다.
        if (_swingIndex < 2)
            _swingTrail.Begin(_hitTime - interval * 0.16f, _hitTime, _hitTime + interval * 0.14f, heavy: false, _swingIndex);
        else
            _swingTrail.Begin(_hitTime - interval * 0.22f, _hitTime, _hitTime + interval * 0.22f, heavy: false, _swingIndex);
        _comboIndex = (_comboIndex + 1) % ComboCount;
        SetSlowed(true, _basicMoveScale);
        _aim.Hold(interval);   // 베는 동안 그 방향을 유지하고, 끝나면 이동 방향으로 돌아간다
    }

    private void StartHeavy()
    {
        // 진행 중인 평타는 끊고 콤보를 처음으로 돌린다
        _heavyRequested = false;
        if (_animator.IsCastingSkill)   // 방향을 도는 사이에 스킬이 시작됐으면 버린다
            return;

        _comboIndex = 0;
        _isHeavy = true;
        _animator.PlayHeavy(_heavySpeed);

        _pendingHit = PendingHit.Heavy;
        _hitTime = Time.time + _heavyWindup;
        _actionEndTime = _hitTime + _heavyRecovery;
        // 준비·도끼를 회수하는 구간은 빼고, 내려찍는 순간에만 한 장의 궤적을 남긴다.
        // 휘두름 윈도우도 모션처럼 배속만큼 짧아진다 (구운 궤적은 같은 배율로 빠르게 재생한다)
        _swingTrail.Begin(Mathf.Max(Time.time, _hitTime - BerserkerSwingTrail.HeavyLead / _heavySpeed), _hitTime,
            _hitTime + BerserkerSwingTrail.HeavyTail / _heavySpeed, heavy: true, swingIndex: 0, _heavySpeed);
        // 쿨타임은 시전을 시작한 순간부터 센다
        if (_cooldowns != null)
            _cooldowns.StartCooldown(SkillSlot.Heavy);
        else
            _nextHeavyTime = Time.time + _heavyCooldown;
        SetSlowed(true, _heavyMoveScale);
        _aim.Hold(_heavyWindup + _heavyRecovery);
    }

    private void StrikeBasic()
    {
        // shortcut: 레벨 성장·특성 배율은 아직 적용하지 않는다. 데이터의 기본 피해에 투지 배율만 곱한다.
        int rank = _swingIndex + 1;
        float damage = _basic.Get(Stat.Damage, rank) * (_fury != null ? _fury.DamageMultiplier : 1f);
        float range = _basic.Get(Stat.Range, rank);
        float angle = _basic.Get(Stat.Angle, rank);

        // 한 번의 베기는 시전 하나이자 판정 하나다
        int castId = AttackIds.Next();
        int attackId = AttackIds.Next();

        Vector3 origin = transform.position;
        Vector3 forward = FlatForward();
        int count = Gather(origin, range);
        for (int i = 0; i < count; i++)
        {
            if (TryGetTarget(_overlaps[i], origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint)
                && IsInFan(toTarget, forward, range, angle) && _hitTargets.Add(target))
            {
                Deal(target, damage, hitPoint, DamageKind.Basic, SkillSlot.Basic, attackId, castId);
            }
        }
    }

    // 도끼날 중심을 땅(발 높이)에 내린 지점. 날 TrailRenderer가 없으면 내 위치.
    private Vector3 HeavyImpactPoint()
    {
        if (!_swingTrail.TryGetBladeCenter(out Vector3 point))
            return transform.position;

        point.y = transform.position.y;
        return point;
    }

    // 충격파가 내려친 지점에서 퍼져 나가는 거리: 사거리 + 충격 거리에서 내가 지점까지 이미 간 만큼을 뺀다
    private float WaveDistance(Vector3 impact)
    {
        return Mathf.Max(0f, HeavyRange() + HeavyStat("ShockDistance")
            - Vector3.Dot(impact - transform.position, FlatForward()));
    }

    // 우클릭 범위: 투지 최대 중첩이면 늘어난다
    private float HeavyRange()
    {
        return HeavyStat(Stat.Range) * (_fury != null ? _fury.HeavyRangeMultiplier : 1f);
    }

    // 우클릭 수치. 켜 둔 특성이 바꾼 값(StatModifier)을 반영한다. 판정 순간에 읽으므로 그 시전에는 그 값이 쓰인다
    private float HeavyStat(string key)
    {
        float value = _heavy.Get(key, 1);
        return _traits != null ? _traits.Stats.Resolve(SkillSlot.Heavy, key, value) : value;
    }

    private void StrikeHeavy()
    {
        float damage = HeavyStat(Stat.Damage);
        float shockDamage = HeavyStat("ShockDamage");
        float range = HeavyRange();
        float angle = HeavyStat(Stat.Angle);
        float shockAngle = HeavyStat("ShockAngle");
        LastHeavyRange = range;
        LastHeavyReach = HeavyReach;

        Vector3 origin = transform.position;
        Vector3 forward = FlatForward();
        Vector3 impactPoint = HeavyImpactPoint();
        float waveDistance = WaveDistance(impactPoint);
        _groundFx.PlayImpact(forward, impactPoint, waveDistance, shockAngle);

        // 시전 하나에 판정 둘(본 타격, 충격파)이다
        int castId = AttackIds.Next();
        int mainAttackId = AttackIds.Next();
        int shockAttackId = AttackIds.Next();
        HeavyStruck?.Invoke(castId);

        int count = Gather(origin, Mathf.Max(range, Vector3.Distance(origin, impactPoint) + waveDistance));

        // 본 타격을 먼저 처리해야 한 적이 두 번 맞지 않는다 (둘 다 닿으면 피해가 큰 본 타격만)
        for (int i = 0; i < count; i++)
        {
            if (TryGetTarget(_overlaps[i], origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint)
                && IsInFan(toTarget, forward, range, angle) && !IsBehindWall(origin, hitPoint) && _hitTargets.Add(target))
            {
                Deal(target, damage, hitPoint, DamageKind.Heavy, SkillSlot.Heavy, mainAttackId, castId);
            }
        }

        for (int i = 0; i < count; i++)
        {
            if (!TryGetTarget(_overlaps[i], origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint))
                continue;

            // 본 타격에 맞은 대상은 중복 제외하고, 찍은 지점에서 퍼지는 부채꼴을 검사한다.
            Vector3 fromImpact = hitPoint - impactPoint;
            fromImpact.y = 0f;
            bool inShock = IsInFan(fromImpact, forward, waveDistance, shockAngle);
            if (inShock && !IsBehindWall(origin, hitPoint) && _hitTargets.Add(target))
                Deal(target, shockDamage, hitPoint, DamageKind.Heavy, SkillSlot.Heavy, shockAttackId, castId);
        }
    }

    // 나(발 위치)에서 대상까지 가슴 높이로 선을 쏴서, 피해를 받지 않는 콜라이더(벽·소품)가 사이에 있으면 가려진 것으로 본다
    private bool IsBehindWall(Vector3 origin, Vector3 targetPoint)
    {
        Vector3 from = origin + Vector3.up * SightHeight;
        Vector3 delta = targetPoint + Vector3.up * SightHeight - from;
        float distance = delta.magnitude;
        if (distance < 0.01f)
            return false;

        int count = Physics.RaycastNonAlloc(from, delta / distance, _sightHits, distance, _sightMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider hit = _sightHits[i].collider;
            if (!hit.transform.IsChildOf(transform) && hit.GetComponentInParent<IDamageable>() == null)
                return true;
        }

        return false;
    }

    private Vector3 FlatForward()
    {
        Vector3 forward = transform.forward;
        forward.y = 0f;
        return forward.normalized;
    }

    // 반경 안의 콜라이더를 모으고 이번 판정의 중복 방지 목록을 비운다.
    // 후보만 경사 여유(SlopeReachScale)만큼 넓게 모은다. 거리·각도는 이후 수평 기준으로 다시 검사한다
    private int Gather(Vector3 origin, float radius)
    {
        _hitTargets.Clear();
        return Physics.OverlapSphereNonAlloc(origin, radius * PlayerAim.SlopeReachScale, _overlaps, GameLayers.TargetMask, QueryTriggerInteraction.Ignore);
    }

    private static bool IsInFan(Vector3 toTarget, Vector3 forward, float range, float angle)
    {
        return toTarget.magnitude <= range && Vector3.Angle(forward, toTarget) <= angle * 0.5f;
    }

    // 피해를 받는 대상이면 true. toTarget은 수평 방향·거리다.
    private bool TryGetTarget(Collider overlap, Vector3 origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint)
    {
        target = null;
        toTarget = default;
        hitPoint = default;
        if (overlap.transform.IsChildOf(transform))
            return false;

        // 바닥·벽처럼 피해를 받지 않는 콜라이더는 걸러진다
        target = overlap.GetComponentInParent<IDamageable>();
        if (target == null)
            return false;

        hitPoint = overlap.ClosestPoint(origin);
        toTarget = hitPoint - origin;
        toTarget.y = 0f;
        return true;
    }

    private void Deal(IDamageable target, float amount, Vector3 hitPoint, DamageKind kind, SkillSlot slot, int attackId, int castId)
    {
        var info = new DamageInfo(amount, gameObject, Team.Player, hitPoint, kind, slot, attackId, castId);
        _combatEvents.Deal(target, in info);
    }
}
