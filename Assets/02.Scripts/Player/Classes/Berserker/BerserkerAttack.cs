using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 공격: 좌클릭 연속 베기(MG07)와 우클릭 대지 베기(MG13). 수치는 직업 데이터(ClassStatsData)의 평타·강공격 스킬에서 읽는다.
/// 행동은 한 번에 하나이고, 우클릭이 좌클릭보다 우선이다(우클릭이 진행 중인 평타를 끊는다).
/// </summary>
[RequireComponent(typeof(PlayerAnimator), typeof(PlayerMovement), typeof(PlayerAim))]
[RequireComponent(typeof(CombatEvents))]
public partial class BerserkerAttack : MonoBehaviour, IInterruptible
{
    // 평타 공격 속도 배율. 실제 간격 = Interval / 배율. 에셋 값만 바꿔 밸런스를 조절한다 (없으면 1배)
    private const string AttackSpeedMulKey = "AttackSpeedMul";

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
    [Tooltip("대지 베기 때 도끼가 달아오르는 빛 (도끼 자식 AxeGlow). 비워 두면 빛 없이 궤적만 남긴다")]
    [SerializeField] private BerserkerAxeGlow _axeGlow;

    [Tooltip("대지 베기가 벽 뒤 적을 거를 때 가림으로 보는 레이어 (Ground·Environment)")]
    [SerializeField] private LayerMask _sightMask;

    private MeleeFanQuery _fan;   // 부채꼴 판정 도우미 (후보 수집·대상 거르기·가림 검사)

    private SkillData _basic;
    private PlayerAnimator _animator;
    private PlayerMovement _movement;
    private PlayerAim _aim;
    private ICombatEvents _combatEvents;
    private CharacterControl _control;
    private BerserkerFury _fury;   // 없으면 배율 1
    private ITraitRunner _traits;  // 없으면 특성이 바꾼 수치 없이 데이터 값을 쓴다
    private SkillCooldowns _cooldowns;  // 우클릭 쿨타임을 맡긴다. 없으면 BerserkerAttack.Heavy.cs의 _nextHeavyTime으로 센다

    private PendingHit _pendingHit;
    private BerserkerSwingTrail _swingTrail;
    private float _hitTime;
    private float _actionEndTime;
    private bool _isSlowed;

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
        _fan = new MeleeFanQuery(transform, _sightMask);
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
            _heavyQueuedUntil = 0f;
            _swingTrail.Stop();
            if (_axeGlow != null) _axeGlow.Stop();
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
            // 평타가 베기 전에 누른 우클릭은 버리지 않고 기억했다가, 그 평타가 벤 직후 이어서 내려찍는다 (좌클 → 우클 연계)
            bool basicSwinging = !_isHeavy && _pendingHit == PendingHit.Basic;
            if (heavyPressed && basicSwinging && HeavyReady)
            {
                _heavyQueuedUntil = _actionEndTime;
                heavyPressed = false;
            }

            if (_heavyQueuedUntil > 0f && Time.time > _heavyQueuedUntil)
                _heavyQueuedUntil = 0f;
            bool queuedHeavy = _heavyQueuedUntil > 0f && !basicSwinging;

            if ((heavyPressed || queuedHeavy) && !isHeavyBusy && HeavyReady)
            {
                _heavyQueuedUntil = 0f;
                _heavyRequested = true;
                _aim.Face(AssistedDirection(_heavy.Get(Stat.Range, 1)), StartHeavy);
            }
            else if (!_heavyRequested && !_aim.IsTurning && basicHeld && Time.time >= BasicReadyTime)
            {
                _aim.Face(AssistedDirection(_basic.Get(Stat.Range, _comboIndex + 1)), StartBasic);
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
        if (_axeGlow != null) _axeGlow.Stop();
        _heavyRequested = false;
        _heavyQueuedUntil = 0f;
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

    // 플레이어가 조종할 때만 조준 방향 근처의 적 쪽으로 살짝 돌려 준다 (AI는 스스로 대상을 고른다)
    private Vector3 AssistedDirection(float range)
    {
        Vector3 direction = _aim.AttackDirection;
        return _control.Mode == ControlMode.Player ? MeleeAimAssist.Adjust(transform.position, direction, range) : direction;
    }

    private Vector3 FlatForward()
    {
        Vector3 forward = transform.forward;
        forward.y = 0f;
        return forward.normalized;
    }

    private void Deal(IDamageable target, float amount, Vector3 hitPoint, DamageKind kind, SkillSlot slot, int attackId, int castId)
    {
        var info = new DamageInfo(amount, gameObject, Team.Player, hitPoint, kind, slot, attackId, castId);
        _combatEvents.Deal(target, in info);
    }
}
