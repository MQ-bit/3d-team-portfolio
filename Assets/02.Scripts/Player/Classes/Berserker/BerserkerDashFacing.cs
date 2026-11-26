using UnityEngine;

/// <summary>
/// 광전사 Space 도약 대시: 회피를 시작하는 순간 몸을 회피 방향으로 돌려, 어느 방향으로 회피해도 앞으로 크게 뛰어드는 모션(BZ_LeapDash)으로 보이게 한다.
/// 회피 방향은 PlayerDodge와 같은 규칙(이동 입력 방향, 없으면 조준 반대쪽)으로 구한다. 도약 중에는 PlayerAim이 방향을 바꾸지 않으므로 끝날 때까지 그 방향을 유지한다.
/// </summary>
[RequireComponent(typeof(PlayerDodge), typeof(PlayerMovement), typeof(PlayerAim))]
public sealed class BerserkerDashFacing : MonoBehaviour
{
    private PlayerDodge _dodge;
    private PlayerMovement _movement;
    private PlayerAim _aim;
    private Rigidbody _body;
    private int _seenDodges;

    private void Awake()
    {
        _dodge = GetComponent<PlayerDodge>();
        _movement = GetComponent<PlayerMovement>();
        _aim = GetComponent<PlayerAim>();
        _body = GetComponent<Rigidbody>();
        _seenDodges = _dodge.DodgeCount;
    }

    // PlayerDodge가 이번 프레임에 회피를 시작했으면(DodgeCount 증가) 같은 프레임 안에 몸을 돌린다
    private void LateUpdate()
    {
        if (_dodge.DodgeCount == _seenDodges)
            return;

        _seenDodges = _dodge.DodgeCount;
        if (!_movement.IsLeaping)
            return;

        Vector3 direction = _movement.HasMoveInput ? _movement.MoveDirection : -_aim.AttackDirection;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
            return;

        var look = Quaternion.LookRotation(direction.normalized, Vector3.up);
        if (_body != null)
        {
            _body.rotation = look;
        }

        transform.rotation = look;
    }
}
