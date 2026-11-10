using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public class PlayerMovement : MonoBehaviour
{
    // shortcut: 수치를 인스펙터 값으로 둔다. MG17에서 ClassStatsData를 읽도록 바꾼다.
    [SerializeField] private float _moveSpeed = 5f;

    private Rigidbody _body;
    private Camera _camera;
    private Vector3 _moveDirection;

    // 공격·회피 같은 행동이 이동 속도를 줄일 때 쓴다 (1 = 기본, 0 = 정지)
    public float MoveSpeedScale { get; set; } = 1f;

    private void Awake()
    {
        _body = GetComponent<Rigidbody>();
        _camera = Camera.main;
    }

    private void Update()
    {
        _moveDirection = ReadMoveDirection();
    }

    private void FixedUpdate()
    {
        // 수평 속도만 입력으로 정하고, 낙하 속도(y)는 중력에 맡긴다
        Vector3 velocity = _moveDirection * (_moveSpeed * MoveSpeedScale);
        velocity.y = _body.linearVelocity.y;
        _body.linearVelocity = velocity;
    }

    private Vector3 ReadMoveDirection()
    {
        Keyboard keyboard = Keyboard.current;
        if (_camera == null || keyboard == null)
            return Vector3.zero;

        float x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
        float y = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);

        // 카메라가 바라보는 수평 방향을 앞으로 삼는다
        Vector3 forward = Vector3.ProjectOnPlane(_camera.transform.forward, Vector3.up).normalized;
        var right = Vector3.Cross(Vector3.up, forward);

        // 길이를 1로 제한해 대각선도 직선과 같은 속도로 움직인다
        return Vector3.ClampMagnitude(forward * y + right * x, 1f);
    }
}
