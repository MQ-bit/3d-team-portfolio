using UnityEngine;

/// <summary>
/// 애니메이터 파라미터를 채운다. 상태 전환과 재생 속도는 Animator Controller에서 정한다.
/// 파라미터: IsMoving(bool), ComboIndex(int), Attack(trigger), Heavy(trigger)
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class PlayerAnimator : MonoBehaviour
{
    private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
    private static readonly int ComboIndexHash = Animator.StringToHash("ComboIndex");
    private static readonly int AttackHash = Animator.StringToHash("Attack");
    private static readonly int HeavyHash = Animator.StringToHash("Heavy");

    // 이 속도(m/s)보다 느리면 멈춘 것으로 본다
    private const float MoveSpeedThresholdSqr = 0.25f;

    [SerializeField] private Animator _animator;

    private Rigidbody _body;

    private void Awake()
    {
        _body = GetComponent<Rigidbody>();
    }

    private void Update()
    {
        Vector3 horizontalVelocity = _body.linearVelocity;
        horizontalVelocity.y = 0f;
        _animator.SetBool(IsMovingHash, horizontalVelocity.sqrMagnitude > MoveSpeedThresholdSqr);
    }

    public void PlayAttack(int comboIndex)
    {
        _animator.SetInteger(ComboIndexHash, comboIndex);
        _animator.SetTrigger(AttackHash);
    }

    public void PlayHeavy()
    {
        _animator.SetTrigger(HeavyHash);
    }
}
