using BoneBreaker;
using UnityEngine;

/// <summary>
/// 피격·사망·부활·넘어짐(붙잡힘) 모션과 그 상태. 몸마다 하나이고 PlayerAnimator가 만들어 쓴다(PlayerBodySweep과 같은 방식).
/// FullBody 레이어의 상태를 회피처럼 직접 재생한다. 컨트롤러에 상태가 없는 직업은 건너뛴다(HasState).
/// 상태: HitA·HitB(태그 Hit), Death(태그 Death) → DeathPose(마지막 자세 유지), Revive, KnockdownFall → KnockdownLie(반복) → KnockdownGetUp(태그 Down).
/// 평타·강공격 상태는 태그 Attack을 달아 둔다.
/// </summary>
public sealed class PlayerReaction
{
    /// <summary>맞은 뒤의 짧은 경직. Normal = 이동 감속 + 행동 입력 보류, Strong = 완전히 멈춤 + 행동 입력 보류. Space 회피는 둘 다 막지 않는다.</summary>
    public enum StaggerKind
    {
        None,
        Normal,
        Strong,
    }

    private static readonly int[] HitStates = { Animator.StringToHash("FullBody.HitA"), Animator.StringToHash("FullBody.HitB") };
    private static readonly int DeathState = Animator.StringToHash("FullBody.Death");
    private static readonly int ReviveState = Animator.StringToHash("FullBody.Revive");
    private static readonly int DeathPoseState = Animator.StringToHash("FullBody.DeathPose");
    private static readonly int EmptyState = Animator.StringToHash("FullBody.Empty");
    private static readonly int HitTagHash = Animator.StringToHash("Hit");
    private static readonly int DeathTagHash = Animator.StringToHash("Death");
    private static readonly int ReviveTagHash = Animator.StringToHash("Revive");
    private static readonly int KnockdownFallState = Animator.StringToHash("FullBody.KnockdownFall");
    private static readonly int KnockdownGetUpState = Animator.StringToHash("FullBody.KnockdownGetUp");
    private static readonly int DownTagHash = Animator.StringToHash("Down");

    // 연출 값: 연속으로 맞아도 모션이 계속 처음부터 다시 시작하지 않게 하는 최소 간격(초)
    private const float HitReactCooldown = 0.5f;

    private readonly PlayerAnimator _owner;
    private readonly Animator _animator;
    private readonly int _fullBodyLayer;
    private readonly Health _health;
    private readonly IStatusReceiver _status;
    private readonly GameFeelData _feel;            // 없으면 경직을 걸지 않는다(피격 모션만)
    private readonly PlayerMovement _movement;
    private readonly CharacterControl _control;     // 없는 몸(테스트 더미)은 경직을 걸지 않는다
    private readonly BerserkSkill _berserk;         // 광전사만 있다

    private RuntimeAnimatorController _deathController;   // 쓰러질 때의 컨트롤러. 이후 바뀌면 쓰러진 자세를 다시 맞춘다
    private float _nextHitTime;
    private int _hitIndex;
    private StaggerKind _staggerKind;
    private float _staggerEnd;
    private float _staggerImmuneUntil;
    private bool _slowApplied;

    public PlayerReaction(PlayerAnimator owner, Animator animator, int fullBodyLayer, GameFeelData feel)
    {
        _owner = owner;
        _animator = animator;
        _fullBodyLayer = fullBodyLayer;
        _feel = feel;
        _health = owner.GetComponent<Health>();
        _status = owner.GetComponent<IStatusReceiver>();   // 없는 프리팹은 넘어짐 모션만 빠진다
        _movement = owner.GetComponent<PlayerMovement>();
        _control = owner.GetComponent<CharacterControl>();
        _berserk = owner.GetComponent<BerserkSkill>();
    }

    /// <summary>지금 걸려 있는 경직. 시간이 지나면 저절로 None이 된다(컴포넌트가 꺼져 있어도 입력이 영원히 막히지 않는다). CharacterControl이 읽는다.</summary>
    public StaggerKind Stagger => Time.time < _staggerEnd ? _staggerKind : StaggerKind.None;

    /// <summary>체력이 0인 동안 true. 입력은 CharacterControl이 막고, 모션은 Death → DeathPose가 맡는다.</summary>
    public bool IsDead { get; private set; }

    /// <summary>넘어짐·붙잡힘이 걸려 있는 동안 true. 일어나는 모션이 끝나기 전에도 false가 된다.</summary>
    public bool IsDown { get; private set; }

    /// <summary>피격 모션이 재생 중인가.</summary>
    public bool IsHitReacting => _fullBodyLayer >= 0 && FullBodyTagIs(HitTagHash);

    /// <summary>쓰러져 있거나 피격·쓰러짐·일어나는 모션이 몸 전체를 쓰는 중인가.</summary>
    public bool IsReacting => IsDead || (_fullBodyLayer >= 0 &&
        (FullBodyTagIs(HitTagHash) || FullBodyTagIs(DeathTagHash) || FullBodyTagIs(ReviveTagHash) || FullBodyTagIs(DownTagHash)));

    /// <summary>일어나는 모션(KnockdownGetUp)이 재생 중인가. 넘어짐 상태가 풀린 뒤에도 이 모션이 끝날 때까지 행동 입력을 막는 데 쓴다. 피격 모션은 포함하지 않는다.</summary>
    public bool IsGettingUp => _fullBodyLayer >= 0 &&
        (_animator.GetCurrentAnimatorStateInfo(_fullBodyLayer).fullPathHash == KnockdownGetUpState ||
         (_animator.IsInTransition(_fullBodyLayer) && _animator.GetNextAnimatorStateInfo(_fullBodyLayer).fullPathHash == KnockdownGetUpState));

    /// <summary>탈진·조종 전환으로 컴포넌트가 꺼져 있는 동안에도 사망·피격을 놓치지 않도록 Awake~OnDestroy 동안 구독한다.</summary>
    public void Subscribe()
    {
        if (_health != null)
        {
            _health.Damaged += OnDamaged;
            _health.Died += OnDied;
            _health.Revived += OnRevived;
        }

        if (_status != null)
            _status.StatusChanged += OnStatusChanged;
    }

    public void Unsubscribe()
    {
        if (_status != null)
            _status.StatusChanged -= OnStatusChanged;

        if (_health == null)
            return;

        _health.Damaged -= OnDamaged;
        _health.Died -= OnDied;
        _health.Revived -= OnRevived;
    }

    /// <summary>
    /// 컴포넌트가 켜질 때: 꺼져 있는 동안 쓰러졌다면 쓰러진 자세로 맞춘다.
    /// 처음 켜질 때(생성 직후)는 검사하지 않는다: Health.Awake보다 먼저 불리면 체력이 아직 0으로 읽혀,
    /// 살아 있는데 쓰러짐이 켜지고 회피가 막히며 컨트롤러 교체(광폭화 해제) 때 쓰러진 자세가 재생됐다.
    /// </summary>
    public void Resume(bool started)
    {
        if (started && _health != null && !_health.IsAlive && !IsDead)
            OnDied();
    }

    /// <summary>
    /// 매 프레임: 쓰러진 뒤 컨트롤러가 바뀌면(광폭화 해제의 Rebind) 쓰러진 자세가 지워지므로 다시 맞춘다.
    /// 상태를 보고 판단하면 Play 직후(아직 갱신 전)를 잘못 읽어 Death를 건너뛰므로 컨트롤러 교체만 본다.
    /// </summary>
    public void Tick()
    {
        // 경직 감속은 끝나거나 회피로 빠져나오면 푼다 (입력 보류는 Stagger가 시간으로 스스로 끝난다)
        if (_slowApplied && (Time.time >= _staggerEnd || _owner.IsDodging))
            EndStagger();

        if (!IsDead || _animator.runtimeAnimatorController == _deathController)
            return;

        _deathController = _animator.runtimeAnimatorController;
        if (_fullBodyLayer >= 0 && _animator.HasState(_fullBodyLayer, DeathPoseState))
            _animator.Play(DeathPoseState, _fullBodyLayer, 0f);
    }

    /// <summary>
    /// 재생 중인 피격 모션을 끊는다. 공격·스킬을 시작하거나 순간이동할 때 부른다: 입력은 막지 않고,
    /// 몸 전체를 덮은 피격 모션이 다음 동작을 가리지 않게 한다.
    /// </summary>
    public void CancelHit()
    {
        if (_fullBodyLayer >= 0 && !IsDead && FullBodyTagIs(HitTagHash) && _animator.HasState(_fullBodyLayer, EmptyState))
            _animator.Play(EmptyState, _fullBodyLayer, 0f);
    }

    // 맞았을 때: 공격·스킬·회피 중이거나 실제로 깎인 피해가 없으면(무적 등) 재생하지 않는다. 조작 중인 동작이 우선이다
    private void OnDamaged(DamageInfo info, DamageResult result)
    {
        if (IsDead || IsDown || result.FinalAmount <= 0f)
            return;

        TryStagger(info);

        if (Time.time < _nextHitTime || _fullBodyLayer < 0)
            return;
        if (_owner.IsDodging || _owner.IsCastingSkill || _owner.IsAttackMotionPlaying())
            return;

        int state = HitStates[_hitIndex];
        if (!_animator.HasState(_fullBodyLayer, state))
            return;

        _hitIndex = 1 - _hitIndex;
        _nextHitTime = Time.time + HitReactCooldown;
        _animator.Play(state, _fullBodyLayer, 0f);
    }

    // 조종 중인 플레이어가 맞으면 짧게 경직을 건다: 일반 피격은 이동만 감속(입력은 CharacterControl이 보류), 특수 몬스터 스킬(강한 피격)은 완전히 멈춘다.
    // 연속으로 묶이지 않도록 한 번 걸리면 면역 시간 동안 다시 걸지 않는다. 시전·광폭화·회피 중에는 걸지 않는다(피격 연출만).
    private void TryStagger(in DamageInfo info)
    {
        if (_feel == null || _control == null || _control.Mode != ControlMode.Player || Time.time < _staggerImmuneUntil)
            return;
        if (_owner.IsDodging || _owner.IsCastingSkill || IsSkillActive() || (_berserk != null && _berserk.IsBerserk))
            return;

        bool strong = PlayerHitFeedback.IsStrongHit(info);
        _staggerKind = strong ? StaggerKind.Strong : StaggerKind.Normal;
        _staggerEnd = Time.time + (strong ? _feel.PlayerStrongStaggerSeconds : _feel.NormalStaggerSeconds);
        _staggerImmuneUntil = Time.time + _feel.PlayerStaggerImmunitySeconds;
        if (!strong && _movement != null)
        {
            _movement.SetSpeedScale(_owner, _feel.PlayerStaggerMoveMultiplier);
            _slowApplied = true;
        }
    }

    private bool IsSkillActive()
    {
        foreach (SkillBehaviour skill in _owner.GetComponents<SkillBehaviour>())
        {
            if (skill.IsCasting || skill.IsChanneling)
                return true;
        }

        return false;
    }

    // 경직을 끝낸다(감속도 푼다). 면역 시간은 그대로 둔다
    private void EndStagger()
    {
        _staggerEnd = 0f;
        if (_slowApplied && _movement != null)
            _movement.ClearSpeedScale(_owner);
        _slowApplied = false;
    }

    // 쓰러졌을 때: 예약된 타격·스킬·연출을 모두 끊고(IInterruptible) Death를 재생한다. 죽은 뒤에 타격이 들어가지 않게 한다
    private void OnDied()
    {
        EndStagger();
        IsDead = true;
        IsDown = false;   // 쓰러진 자세는 Death가 맡는다
        _deathController = _animator.runtimeAnimatorController;
        StopActions();
        _animator.SetBool(PlayerAnimator.IsMovingHash, false);
        if (_fullBodyLayer >= 0 && _animator.HasState(_fullBodyLayer, DeathState))
            _animator.Play(DeathState, _fullBodyLayer, 0f);
    }

    // 예약된 타격·스킬·연출을 모두 끊는다 (죽거나 넘어지면 이후에 타격이 들어가지 않게)
    private void StopActions()
    {
        foreach (IInterruptible interruptible in _owner.GetComponents<IInterruptible>())
            interruptible.CancelActions();
        // 일반 시전도 끊어야 도약·마법 준비가 사망이나 붙잡힘 뒤에 이어지지 않는다.
        // PlayerSkill이 꺼진 동료도 있으므로 실제 스킬 컴포넌트에 직접 전달한다.
        foreach (SkillBehaviour skill in _owner.GetComponents<SkillBehaviour>())
            skill.Cancel();
    }

    // 넘어짐·붙잡힘이 걸리면 쓰러지고, 둘 다 풀리면 일어난다. 죽음이 우선이다
    private void OnStatusChanged(StatusType type, bool isOn)
    {
        if (type != StatusType.Knockdown && type != StatusType.Grabbed)
            return;

        bool down = _status.Has(StatusType.Knockdown) || _status.Has(StatusType.Grabbed);
        if (down == IsDown)
            return;

        // 사망으로 수신기가 전부 풀릴 때 일어나는 모션이 Death를 덮지 않게 한다 (Died 순서와 상관없이 체력으로 본다)
        if (IsDead || (_health != null && !_health.IsAlive))
            return;

        IsDown = down;
        if (down)
        {
            EndStagger();
            StopActions();
            _animator.SetBool(PlayerAnimator.IsMovingHash, false);
        }

        int state = down ? KnockdownFallState : KnockdownGetUpState;
        if (_fullBodyLayer >= 0 && _animator.HasState(_fullBodyLayer, state))
            _animator.Play(state, _fullBodyLayer, 0f);
    }

    // 되살아났을 때(구출·리스폰): Revive가 있으면 일어나는 모션을, 없으면 FullBody를 비워 서 있는 자세로 돌아간다
    private void OnRevived()
    {
        IsDead = false;
        _nextHitTime = 0f;
        if (_fullBodyLayer < 0)
            return;

        if (_animator.HasState(_fullBodyLayer, ReviveState))
            _animator.Play(ReviveState, _fullBodyLayer, 0f);
        else if (_animator.HasState(_fullBodyLayer, EmptyState))
            _animator.Play(EmptyState, _fullBodyLayer, 0f);
    }

    private bool FullBodyTagIs(int tagHash)
    {
        return _animator.GetCurrentAnimatorStateInfo(_fullBodyLayer).tagHash == tagHash ||
               (_animator.IsInTransition(_fullBodyLayer) && _animator.GetNextAnimatorStateInfo(_fullBodyLayer).tagHash == tagHash);
    }
}
