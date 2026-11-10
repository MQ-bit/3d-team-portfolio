using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 애니메이터 파라미터를 채운다. 상태 전환과 재생 속도는 Animator Controller에서 정한다.
/// 파라미터: IsMoving(bool), ComboIndex(int), Attack(trigger), Heavy(trigger)
/// </summary>
[RequireComponent(typeof(Rigidbody), typeof(PlayerMovement))]
public class PlayerAnimator : MonoBehaviour
{
    private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
    private static readonly int ComboIndexHash = Animator.StringToHash("ComboIndex");
    private static readonly int AttackHash = Animator.StringToHash("Attack");
    private static readonly int HeavyHash = Animator.StringToHash("Heavy");

    // 이 속도(m/s)보다 느리면 멈춘 것으로 본다
    private const float MoveSpeedThresholdSqr = 0.25f;

    [SerializeField] private Animator _animator;
    [SerializeField] private BoneBreaker.SkillData _dodge;
    [SerializeField] private TrailRenderer _trail;   // 임시 회피 트레일. 회피 중에만 켠다

    private Rigidbody _body;
    private PlayerMovement _movement;
    private float _nextDodgeTime;
    private int _fullBodyLayer;

    // 컨트롤러의 회피 상태 4개(Dodge 태그). 몸은 조준 쪽을 본 채 이동 방향에 맞는 클립을 재생한다.
    private static readonly int DodgeTagHash = Animator.StringToHash("Dodge");
    private static readonly int[] DodgeStates =
    {
        Animator.StringToHash("FullBody.DodgeForward"), Animator.StringToHash("FullBody.DodgeBackward"),
        Animator.StringToHash("FullBody.DodgeLeft"), Animator.StringToHash("FullBody.DodgeRight"),
    };

    public bool IsDodging => _fullBodyLayer >= 0 &&
        (_animator.GetCurrentAnimatorStateInfo(_fullBodyLayer).tagHash == DodgeTagHash ||
         (_animator.IsInTransition(_fullBodyLayer) &&
          _animator.GetNextAnimatorStateInfo(_fullBodyLayer).tagHash == DodgeTagHash));

    private void Awake()
    {
        _body = GetComponent<Rigidbody>();
        _movement = GetComponent<PlayerMovement>();
        _fullBodyLayer = _animator.GetLayerIndex("FullBody");
    }

    private void Update()
    {
        Vector3 horizontalVelocity = _body.linearVelocity;
        horizontalVelocity.y = 0f;
        _animator.SetBool(IsMovingHash, horizontalVelocity.sqrMagnitude > MoveSpeedThresholdSqr);
        if (_trail != null)
            _trail.emitting = IsDodging;
        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
            TryDodge();
    }

    // 입력이 없으면 조준 반대 방향(몸이 조준 쪽을 보므로 뒤쪽)으로 회피한다. shortcut: 무적(IDamageModifier)은 아직 없다.
    private void TryDodge()
    {
        if (_dodge == null || _fullBodyLayer < 0 || IsDodging || Time.time < _nextDodgeTime)
            return;

        Vector3 direction = _movement.MoveDirection.sqrMagnitude > 0.01f ? _movement.MoveDirection : -transform.forward;
        float distance = _movement.Leap(direction, _dodge.Get("Distance", 1), _dodge.Get("Duration", 1));
        if (distance <= 0f)
            return;

        _nextDodgeTime = Time.time + _dodge.Get("Cooldown", 1);
        Vector3 local = transform.InverseTransformDirection(direction);
        int clip = Mathf.Abs(local.z) >= Mathf.Abs(local.x) ? (local.z >= 0f ? 0 : 1) : (local.x < 0f ? 2 : 3);
        _animator.ResetTrigger(AttackHash);
        _animator.ResetTrigger(HeavyHash);
        _animator.Play(DodgeStates[clip], _fullBodyLayer, 0f);
    }

    public void PlayAttack(int comboIndex)
    {
        if (IsDodging) return;
        _animator.SetInteger(ComboIndexHash, comboIndex);
        _animator.SetTrigger(AttackHash);
    }

    public void PlayHeavy()
    {
        if (IsDodging) return;
        _animator.SetTrigger(HeavyHash);
    }
}
