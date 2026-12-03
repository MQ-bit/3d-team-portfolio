using BoneBreaker;
using UnityEngine;

/// <summary>
/// 세 직업의 회피(Space) 규칙: 막히는 조건, 쿨타임·충전, 무적 구간, 연속 사용 간격을 맡는다.
/// 이동 방식은 둘이다: 광전사·쌍석궁은 도약(Leap)하고 모션을 재생한다(PlayerAnimator.PlayDodge), 마법사(_teleport)는 즉시 순간이동하고
/// 연출은 Teleported 이벤트를 받는 MageTeleport가 맡는다. 수치는 SkillData(Dodge 슬롯)에서 읽는다.
/// 무적은 두 가지를 함께 건다: 피해를 0으로 만드는 IDamageModifier(설계서 방식, 아래 Modify)와 Health의 시간 무적(SetInvulnerable).
/// 시간 무적은 Rogue 덮치기처럼 피해 없이 붙잡기만 거는 공격이 Health.IsInvulnerable을 직접 보기 때문에 필요하다.
/// 쿨타임·충전은 SkillCooldowns(ISkillCooldowns)의 Dodge 슬롯에 등록해 맡긴다: HUD가 같은 값을 읽고, 특성의 Charges·Cooldown 수정과
/// DebugManager의 쿨타임 끄기가 Q·E·R과 똑같이 적용된다. SkillCooldowns가 없는 몸은 단순 쿨타임으로 대신한다.
/// 동료 AI도 Intent.DodgePressed로 같은 길을 쓴다.
/// </summary>
[DefaultExecutionOrder(ControlOrder.Dodge)]
[RequireComponent(typeof(PlayerMovement), typeof(PlayerAim), typeof(PlayerAnimator))]
public sealed class PlayerDodge : MonoBehaviour, IDamageModifier
{
    private const string ChargesKey = "Charges";
    private const string MinIntervalKey = "MinInterval";

    [SerializeField] private SkillData _dodge;
    [Tooltip("켜면 도약 대신 즉시 순간이동한다(마법사). 모션은 재생하지 않고 Teleported 이벤트로 연출을 알린다")]
    [SerializeField] private bool _teleport;

    private PlayerMovement _movement;
    private PlayerAim _aim;
    private PlayerAnimator _animator;
    private CharacterControl _control;
    private IDamageGate _health;   // 무적·피해 수정자만 쓴다 (체력 값은 읽지 않는다)
    private DodgeStyle _style;
    private ICombatEvents _combat;
    private SkillCastContext? _leapCast;
    private ITraitRunner _traits;       // 없으면 특성이 바꾼 수치 없이 데이터 값을 쓴다
    private SkillCooldowns _cooldowns;  // 없으면 아래 단순 쿨타임을 쓴다
    private float _fallbackReadyAt;     // SkillCooldowns가 없을 때만: 다음 회피가 가능한 시각
    private float _nextDodgeTime;       // 연속 사용 최소 간격(MinInterval)이 끝나는 시각
    private float _invulnerableFrom;    // 회피 무적 구간(Time.time). 회피가 없었으면 0, 0이라 구간이 비어 있다
    private float _invulnerableTo;
    private int _teleportFrame = -1;

    /// <summary>순간이동(_teleport)한 프레임에 true. 모션이 없는 순간이동을 PlayerAnimator.IsDodging이 회피 중으로 알아보는 데 쓴다.</summary>
    public bool TeleportedThisFrame => _teleportFrame == Time.frameCount;

    /// <summary>순간이동했을 때 (출발, 도착) 위치와 함께. 연출(MageTeleport)이 받는다. 도약 방식에서는 오지 않는다.</summary>
    public event System.Action<Vector3, Vector3> Teleported;

    /// <summary>남은 충전 수. 확인 화면이 읽는다 (HUD는 ISkillCooldowns.GetCharges로 같은 값을 읽는다).</summary>
    public int Charges => _cooldowns != null ? _cooldowns.GetCharges(SkillSlot.Dodge) : (Time.time >= _fallbackReadyAt ? 1 : 0);

    /// <summary>지금(특성 반영) 최대 충전 수. SkillCooldowns가 쓰는 것과 같은 식이다.</summary>
    public int MaxCharges => _cooldowns != null && _dodge != null
        ? Mathf.Max(1, Mathf.RoundToInt(DodgeStat(ChargesKey, _dodge.Get(ChargesKey, 1, 1f))))
        : 1;

    /// <summary>충전이 모자랄 때 다음 충전이 돌아오기까지 남은 초. 가득이면 0.</summary>
    public float NextChargeIn => _cooldowns != null ? _cooldowns.GetRemaining(SkillSlot.Dodge) : Mathf.Max(_fallbackReadyAt - Time.time, 0f);

    /// <summary>연속 사용 최소 간격이 끝나기까지 남은 초.</summary>
    public float IntervalRemaining => Mathf.Max(_nextDodgeTime - Time.time, 0f);

    /// <summary>마지막으로 회피가 나간 시각(Time.time). 아직 없으면 음의 무한대.</summary>
    public float LastDodgeTime { get; private set; } = float.NegativeInfinity;

    /// <summary>회피가 나간 횟수. 같은 프레임에 여러 번 시도해도 나간 것만 센다. 확인 화면이 성공 여부를 보는 데 쓴다.</summary>
    public int DodgeCount { get; private set; }

    /// <summary>회피 시작 기준 무적이 시작·끝나는 초(데이터 값). 확인 화면이 구간 안과 밖을 가려 시험하는 데 쓴다.</summary>
    public float InvincibleFromSeconds => _dodge != null ? _dodge.Get("InvincibleStart", 1) : 0f;

    public float InvincibleToSeconds => _dodge != null ? _dodge.Get("InvincibleEnd", 1) : 0f;

    /// <summary>특성이 없을 때의 회피 쿨타임(초, 데이터 값).</summary>
    public float CooldownSeconds => _dodge != null ? _dodge.Get("Cooldown", 1) : 0f;

    /// <summary>지금(특성 반영) 충전 하나가 돌아오는 데 걸리는 초.</summary>
    public float ChargeRegenSeconds => _cooldowns != null ? _cooldowns.GetDuration(SkillSlot.Dodge) : CooldownSeconds;

    private void Awake()
    {
        _movement = GetComponent<PlayerMovement>();
        _aim = GetComponent<PlayerAim>();
        _animator = GetComponent<PlayerAnimator>();
        _control = GetComponent<CharacterControl>();
        _health = GetComponent<IDamageGate>();
        _style = _teleport ? new TeleportStyle(this) : new LeapStyle(this);
        _combat = GetComponent<ICombatEvents>();
        TryGetComponent(out _traits);
        TryGetComponent(out _cooldowns);
    }

    private void OnEnable()
    {
        _movement.LeapEnded += OnLeapEnded;
        if (_health != null)
            _health.AddModifier(this);
    }

    private void OnDisable()
    {
        _movement.LeapEnded -= OnLeapEnded;
        _leapCast = null;
        if (_health != null)
            _health.RemoveModifier(this);

        _invulnerableFrom = 0f;
        _invulnerableTo = 0f;
        _teleportFrame = -1;
    }

    /// <summary>회피 무적 구간 안에서는 받는 피해를 0으로 만든다 (콜라이더는 끄지 않는다).</summary>
    public float Modify(in DamageInfo info, float amount)
    {
        return Time.time >= _invulnerableFrom && Time.time < _invulnerableTo ? 0f : amount;
    }

    private void Start()
    {
        // 다른 컴포넌트의 Awake가 모두 끝난 뒤에 등록한다. 등록하면 HUD·특성이 Dodge 슬롯의 쿨타임과 충전을 읽을 수 있다
        if (_cooldowns != null && _dodge != null)
            _cooldowns.Register(SkillSlot.Dodge, _dodge);
    }

    private void Update()
    {
        if (_control.Intent.DodgePressed)
            TryDodge();

        ApplyTimedInvulnerability();
    }

    // 회피 무적: 구간 안에서는 끝까지 남은 시간만큼 시간 무적도 건다 (Health는 더 긴 쪽을 유지하므로 매 프레임 불러도 된다).
    // 덮치기는 피해가 없어 수정자(Modify)를 거치지 않고 IsInvulnerable을 직접 본다
    private void ApplyTimedInvulnerability()
    {
        if (_health != null && Time.time >= _invulnerableFrom && Time.time < _invulnerableTo)
            _health.SetInvulnerable(_invulnerableTo - Time.time);
    }

    // 입력이 없으면 조준 반대 방향으로 회피한다. 이제 몸은 조준이 아니라 이동 방향을 보므로 조준 방향은 PlayerAim에서 가져온다.
    // 무적 구간은 회피 시작 기준 InvincibleStart~InvincibleEnd초다.
    private void TryDodge()
    {
        // 스킬이 회피를 막는 동안은 회피하지 않는다 (어떤 스킬을 언제 막는지는 스킬 코드가 정한다). 이동·충전 소모보다 먼저 확인해야 한다.
        // PlayerMovement가 꺼져 있으면(CharacterInput이 끈 몸) 입력을 무시한다. 조준이 멈춘 동안(IsStopped)도 같다
        if (_dodge == null || !_movement.isActiveAndEnabled || _aim.IsStopped || _animator.IsDead || _animator.IsDown ||
            _animator.IsDodging || PlayerSkill.BlocksDodge(gameObject) || Charges <= 0 || Time.time < _nextDodgeTime)
        {
            return;
        }

        if (!_style.CanStart)
            return;

        Vector3 direction = _movement.HasMoveInput ? _movement.MoveDirection : -_aim.AttackDirection;
        Vector3 from = transform.position;
        float distance = _style.Move(direction);
        if (distance <= 0f)
            return;

        if (_cooldowns != null)
            _cooldowns.StartCooldown(SkillSlot.Dodge);
        else
            _fallbackReadyAt = Time.time + CooldownSeconds;

        _nextDodgeTime = Time.time + DodgeStat(MinIntervalKey, 0f);
        LastDodgeTime = Time.time;
        DodgeCount++;
        _invulnerableFrom = Time.time + _dodge.Get("InvincibleStart", 1);
        _invulnerableTo = Time.time + _dodge.Get("InvincibleEnd", 1);
        ApplyTimedInvulnerability();   // 구간이 바로 시작하면(순간이동) 다음 Update를 기다리지 않는다

        _style.Finish(from, direction);
    }

    // 이동 방식: 회피 규칙(위 TryDodge)은 같고, 몸을 옮기는 방법과 옮긴 뒤의 연출만 다르다. 프리팹의 _teleport로 하나를 고른다
    private abstract class DodgeStyle
    {
        protected readonly PlayerDodge _owner;

        protected DodgeStyle(PlayerDodge owner)
        {
            _owner = owner;
        }

        public abstract bool CanStart { get; }

        /// <summary>몸을 옮기고 실제로 이동한 거리를 돌려준다. 막혀서 못 갔으면 0.</summary>
        public abstract float Move(Vector3 direction);

        public abstract void Finish(Vector3 from, Vector3 direction);
    }

    // 광전사·쌍석궁: 도약하고 회피 모션을 재생한다
    private sealed class LeapStyle : DodgeStyle
    {
        public LeapStyle(PlayerDodge owner) : base(owner)
        {
        }

        // 회피 모션이 있어야 한다 (FullBody 레이어가 없는 컨트롤러는 회피하지 않는다)
        public override bool CanStart => _owner._animator.HasDodgeMotion;

        public override float Move(Vector3 direction)
        {
            return _owner._movement.Leap(direction, _owner._dodge.Get("Distance", 1), _owner._dodge.Get("Duration", 1));
        }

        public override void Finish(Vector3 from, Vector3 direction)
        {
            _owner._animator.PlayDodge(direction);
            SoundManager.Play(SoundId.Player_Dodge, _owner.transform.position, _owner.gameObject);   // 메이지 순간이동은 SoundEventBridge가 Teleported로 낸다
            if (_owner._combat != null)
            {
                _owner._leapCast = new SkillCastContext(_owner.gameObject, SkillSlot.Dodge, _owner._dodge, _owner._aim.AimPoint, 1,
                    AttackIds.Next(), 1f, _owner._traits?.Stats ?? StatSnapshot.Empty,
                    _owner._traits?.GetActiveTraits(SkillSlot.Dodge) ?? System.Array.Empty<TraitData>());
            }
        }
    }

    // 마법사: 즉시 순간이동한다. 모션은 없고 연출은 Teleported 이벤트를 받는 쪽이 맡는다
    private sealed class TeleportStyle : DodgeStyle
    {
        public TeleportStyle(PlayerDodge owner) : base(owner)
        {
        }

        public override bool CanStart => true;

        public override float Move(Vector3 direction)
        {
            return _owner._movement.IsLeaping ? 0f : _owner._movement.Teleport(direction, _owner._dodge.Get("Distance", 1));
        }

        public override void Finish(Vector3 from, Vector3 direction)
        {
            _owner.FinishTeleport(from);
        }
    }

    private void OnLeapEnded(bool completed)
    {
        SkillCastContext? cast = _leapCast;
        _leapCast = null;
        if (completed && cast.HasValue)
            _combat.RaiseCastEnded(cast.Value);
    }

    // 순간이동은 모션이 없다: 진행 중이던 동작을 끊고 연출에 출발·도착 위치를 알린다
    private void FinishTeleport(Vector3 from)
    {
        _teleportFrame = Time.frameCount;
        _aim.CancelFacing();
        _animator.CancelSkill();
        _animator.CancelAttackAnimation();
        _animator.CancelHitReaction();   // FullBody 모션이 없어서 피격 모션이 도착 뒤까지 이어지지 않게 끊는다
        Teleported?.Invoke(from, transform.position);
    }

    // 켜 둔 특성이 바꾼 회피 수치(StatModifier). 특성이 없으면 baseValue 그대로
    private float DodgeStat(string key, float baseValue)
    {
        return _traits != null ? _traits.Stats.Resolve(SkillSlot.Dodge, key, baseValue) : baseValue;
    }
}
