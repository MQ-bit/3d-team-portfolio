using UnityEngine;

/// <summary>
/// 애니메이터 파라미터를 채운다. 상태 전환과 재생 속도는 Animator Controller에서 정한다.
/// 파라미터: IsMoving(bool), ComboIndex(int), Attack(trigger), Heavy(trigger), SkillQ/SkillE/SkillR/SkillCancel(trigger), SkillSpeed(float)
/// </summary>
[RequireComponent(typeof(Rigidbody), typeof(PlayerMovement), typeof(PlayerAim))]
public class PlayerAnimator : MonoBehaviour, BoneBreaker.IInterruptible
{
    // 반응 클래스(PlayerReaction)도 쓴다
    internal static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
    private static readonly int ComboIndexHash = Animator.StringToHash("ComboIndex");
    private static readonly int AttackHash = Animator.StringToHash("Attack");
    private static readonly int HeavyHash = Animator.StringToHash("Heavy");
    private static readonly int SkillQHash = Animator.StringToHash("SkillQ");
    private static readonly int SkillEHash = Animator.StringToHash("SkillE");
    private static readonly int SkillRHash = Animator.StringToHash("SkillR");
    private static readonly int SkillCancelHash = Animator.StringToHash("SkillCancel");
    private static readonly int SkillSpeedHash = Animator.StringToHash("SkillSpeed");
    private static readonly int AttackSpeedHash = Animator.StringToHash("AttackSpeed");

    // 이 속도(m/s)보다 느리면 멈춘 것으로 본다
    private const float MoveSpeedThresholdSqr = 0.25f;

    [SerializeField] private Animator _animator;
    [SerializeField] private BoneBreaker.SkillData _dodge;
    [SerializeField] private TrailRenderer _trail;   // 임시 회피 트레일. 회피 중에만 켠다

    private Rigidbody _body;
    private PlayerMovement _movement;
    private PlayerAim _aim;
    private BoneBreaker.CharacterControl _control;
    private float _nextDodgeTime;
    private int _fullBodyLayer;
    private int _skillLayer;
    private BoneBreaker.MageTeleport _teleport;
    private bool _hasAttackSpeed;   // 컨트롤러에 AttackSpeed(float)가 있는가. 없으면 속도 인자는 무시한다
    private RuntimeAnimatorController _attackSpeedController;

    private const int NoRequest = -10;   // 요청이 없는 상태 (프레임 번호와 겹치지 않게 충분히 작은 값)
    private int _skillRequestFrame = NoRequest;
    private static readonly int SkillTagHash = Animator.StringToHash("Skill");

    // 컨트롤러의 회피 상태 4개(Dodge 태그). 회피 방향이 몸 정면 기준 어느 쪽인지에 맞는 클립을 재생한다.
    private static readonly int DodgeTagHash = Animator.StringToHash("Dodge");
    private static readonly int[] DodgeStates =
    {
        Animator.StringToHash("FullBody.DodgeForward"), Animator.StringToHash("FullBody.DodgeBackward"),
        Animator.StringToHash("FullBody.DodgeLeft"), Animator.StringToHash("FullBody.DodgeRight"),
    };

    // 평타·강공격 모션 상태는 태그 Attack을 달아 둔다 (피격 모션이 공격 모션을 덮지 않게 한다)
    private static readonly int AttackTagHash = Animator.StringToHash("Attack");

    private PlayerReaction _reaction;
    private bool _started;

    /// <summary>체력이 0인 동안 true. 입력은 CharacterControl이 막고, 모션은 Death → DeathPose가 맡는다.</summary>
    public bool IsDead => _reaction.IsDead;

    /// <summary>피격 모션이 재생 중인가. 몸을 절차적으로 움직이는 연출(쌍석궁 팔 등)이 이 동안 물러나는 데 쓴다.</summary>
    public bool IsHitReacting => _reaction.IsHitReacting;

    /// <summary>쓰러져 있거나 피격·쓰러짐·일어나는 모션이 몸 전체를 쓰는 중인가. 발 IK처럼 몸 자세를 보정하는 연출이 물러나는 데 쓴다.</summary>
    public bool IsReacting => _reaction.IsReacting;

    /// <summary>넘어짐·붙잡힘이 걸려 있는 동안 true. 일어나는 모션이 끝나기 전에도 false가 된다.</summary>
    public bool IsDown => _reaction.IsDown;

    public bool IsDodging => (_teleport != null && _teleport.IsTeleporting) || _fullBodyLayer >= 0 &&
        (_animator.GetCurrentAnimatorStateInfo(_fullBodyLayer).tagHash == DodgeTagHash ||
         (_animator.IsInTransition(_fullBodyLayer) &&
          _animator.GetNextAnimatorStateInfo(_fullBodyLayer).tagHash == DodgeTagHash));

    private void Awake()
    {
        _body = GetComponent<Rigidbody>();
        _movement = GetComponent<PlayerMovement>();
        _aim = GetComponent<PlayerAim>();
        _teleport = GetComponent<BoneBreaker.MageTeleport>();
        _control = GetComponent<BoneBreaker.CharacterControl>();
        _fullBodyLayer = _animator.GetLayerIndex("FullBody");
        _skillLayer = _animator.GetLayerIndex("Skill");
        RefreshAttackSpeedParameter();
        _reaction = new PlayerReaction(this, _animator, _fullBodyLayer);
        _reaction.Subscribe();
    }

    private void OnDestroy()
    {
        _reaction.Unsubscribe();
    }

    private void OnEnable()
    {
        _reaction.Resume(_started);
    }

    private void Start()
    {
        _started = true;
    }

    // 컨트롤러가 바뀌면(광폭화) AttackSpeed 파라미터 유무도 다시 본다. 없는 파라미터에 SetFloat하면 경고가 난다
    private void RefreshAttackSpeedParameter()
    {
        _attackSpeedController = _animator.runtimeAnimatorController;
        _hasAttackSpeed = false;
        foreach (AnimatorControllerParameter parameter in _animator.parameters)
            _hasAttackSpeed |= parameter.nameHash == AttackSpeedHash && parameter.type == AnimatorControllerParameterType.Float;
    }

    // 평타·강공격 모션(태그 Attack)이 어느 레이어에서든 재생 중이거나 막 넘어가는 중인가
    internal bool IsAttackMotionPlaying()
    {
        for (int layer = 0; layer < _animator.layerCount; layer++)
        {
            if (_animator.GetCurrentAnimatorStateInfo(layer).tagHash == AttackTagHash ||
                (_animator.IsInTransition(layer) && _animator.GetNextAnimatorStateInfo(layer).tagHash == AttackTagHash))
            {
                return true;
            }
        }

        return false;
    }

    private void Update()
    {
        Vector3 horizontalVelocity = _body.linearVelocity;
        horizontalVelocity.y = 0f;
        _animator.SetBool(IsMovingHash, horizontalVelocity.sqrMagnitude > MoveSpeedThresholdSqr);
        if (_trail != null)
            _trail.emitting = IsDodging;
        if (_control.Intent.DodgePressed)
            TryDodge();

        _reaction.Tick();
    }

    /// <summary>조종이 바뀔 때: 평타·스킬 모션 요청을 지운다. 회피 쿨타임은 캐릭터 몫이라 그대로 둔다.</summary>
    public void CancelActions()
    {
        CancelAttackAnimation();
        CancelSkill();
    }

    // 입력이 없으면 조준 반대 방향으로 회피한다. 이제 몸은 조준이 아니라 이동 방향을 보므로 조준 방향은 PlayerAim에서 가져온다.
    // shortcut: 무적(IDamageModifier)은 아직 없다.
    private void TryDodge()
    {
        if (_reaction.IsDead || _reaction.IsDown || _dodge == null || _fullBodyLayer < 0 || IsDodging || Time.time < _nextDodgeTime)
            return;
        // 스킬이 회피를 막는 동안은 구르지 않는다 (어떤 스킬을 언제 막는지는 스킬 코드가 정한다)
        if (PlayerSkill.BlocksDodge(gameObject))
            return;

        Vector3 direction = _movement.HasMoveInput ? _movement.MoveDirection : -_aim.AttackDirection;
        float distance = _movement.Leap(direction, _dodge.Get("Distance", 1), _dodge.Get("Duration", 1));
        if (distance <= 0f)
            return;

        _nextDodgeTime = Time.time + _dodge.Get("Cooldown", 1);
        Vector3 local = transform.InverseTransformDirection(direction);
        int clip = Mathf.Abs(local.z) >= Mathf.Abs(local.x) ? (local.z >= 0f ? 0 : 1) : (local.x < 0f ? 2 : 3);
        _animator.ResetTrigger(AttackHash);
        _animator.ResetTrigger(HeavyHash);
        CancelSkill();   // 회피는 스킬 모션을 끊는다 (스킬 쪽에서 판정을 멈추는 것은 스킬 코드가 맡는다)
        _animator.Play(DodgeStates[clip], _fullBodyLayer, 0f);
    }

    public void PlayAttack(int comboIndex)
    {
        if (IsDodging) return;
        CancelHitReaction();
        _animator.SetInteger(ComboIndexHash, comboIndex);
        _animator.SetTrigger(AttackHash);
    }

    /// <summary>평타 모션을 speed배속으로 재생한다 (컨트롤러의 AttackSpeed). 직업이 평타 간격에 모션 길이를 맞출 때 쓴다.</summary>
    public void PlayAttack(int comboIndex, float speed)
    {
        if (IsDodging) return;
        if (_attackSpeedController != _animator.runtimeAnimatorController)
            RefreshAttackSpeedParameter();
        if (_hasAttackSpeed)
            _animator.SetFloat(AttackSpeedHash, speed);
        PlayAttack(comboIndex);
    }

    /// <summary>
    /// 재생 중인 피격 모션을 끊는다. 공격·스킬을 시작하거나 순간이동할 때 부른다: 입력은 막지 않고,
    /// 몸 전체를 덮은 피격 모션이 다음 동작을 가리지 않게 한다.
    /// </summary>
    public void CancelHitReaction()
    {
        _reaction.CancelHit();
    }

    public void CancelAttackAnimation()
    {
        _animator.ResetTrigger(AttackHash);
        _animator.ResetTrigger(HeavyHash);
        int layer = _animator.GetLayerIndex("Basic");
        if (layer >= 0)
            _animator.Play("Basic.Empty", layer, 0f);
    }

    public void PlayHeavy()
    {
        if (IsDodging) return;
        CancelHitReaction();
        _animator.SetTrigger(HeavyHash);
    }

    /// <summary>
    /// Q·E·R 스킬 모션을 재생한다. 컨트롤러의 Skill 레이어 상태(SkillQ/E/R)로 가고, 클립은 직업별 Override로 끼운다.
    /// speed는 재생 속도 배율(시전 시간에 맞출 때 쓴다). 회피 중이거나 Q·E·R이 아닌 슬롯이면 무시한다.
    /// </summary>
    public void PlaySkill(BoneBreaker.SkillSlot slot, float speed = 1f)
    {
        if (IsDodging) return;

        int trigger;
        switch (slot)
        {
            case BoneBreaker.SkillSlot.Q: trigger = SkillQHash; break;
            case BoneBreaker.SkillSlot.E: trigger = SkillEHash; break;
            case BoneBreaker.SkillSlot.R: trigger = SkillRHash; break;
            default: return;
        }

        CancelHitReaction();
        _animator.ResetTrigger(SkillCancelHash);   // 남은 캔슬 요청이 새 스킬을 끊지 않게
        _animator.SetFloat(SkillSpeedHash, speed);
        _animator.SetTrigger(trigger);
        _skillRequestFrame = Time.frameCount;
    }

    /// <summary>재생 중인 스킬 모션을 끊는다 (피격, 회피 등). 재생 중이 아니면 아직 처리되지 않은 요청만 지운다.</summary>
    public void CancelSkill()
    {
        _animator.ResetTrigger(SkillQHash);
        _animator.ResetTrigger(SkillEHash);
        _animator.ResetTrigger(SkillRHash);
        _skillRequestFrame = NoRequest;

        // 재생 중일 때만 건다: 걸어 두면 Empty에서 소비되지 않아 다음 스킬이 시작하자마자 끊긴다
        if (InSkillState())
            _animator.SetTrigger(SkillCancelHash);
    }

    /// <summary>스킬 모션이 재생 중이거나 막 요청된 상태. 이동·평타 입력을 막거나 시전 중 규칙을 정할 때 쓴다.</summary>
    public bool IsCastingSkill => _skillLayer >= 0 && (Time.frameCount - _skillRequestFrame <= 1 || InSkillState());

    // 트리거는 애니메이터가 다음 갱신에서 처리하므로, 요청 직후 한 프레임은 재생 중으로 본다
    private bool InSkillState()
    {
        return _skillLayer >= 0 &&
               (_animator.GetCurrentAnimatorStateInfo(_skillLayer).tagHash == SkillTagHash ||
                (_animator.IsInTransition(_skillLayer) && _animator.GetNextAnimatorStateInfo(_skillLayer).tagHash == SkillTagHash));
    }
}
