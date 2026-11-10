using UnityEngine;
using UnityEngine.InputSystem;

/// 마우스 조준 커서가 가리키는 바닥 지점을 구하고, 캐릭터는 이동 방향과 상관없이 그쪽을 바라본다.
[RequireComponent(typeof(Rigidbody))]
public class PlayerAim : MonoBehaviour
{
    // 커서가 발밑 0.2m 안이면 조준 방향을 바꾸지 않는다 (방향 떨림 방지)
    private const float MinAimDistanceSqr = 0.04f;

    // shortcut: 수치를 인스펙터 값으로 둔다. MG17에서 ClassStatsData를 읽도록 바꾼다.
    [SerializeField] private float _turnSpeed = 1440f;

    private Rigidbody _body;
    private Camera _camera;

    public Vector3 AimPoint { get; private set; }
    public Vector3 AimDirection { get; private set; }

    private void Awake()
    {
        _body = GetComponent<Rigidbody>();
        _camera = Camera.main;
        AimDirection = transform.forward;
    }

    private void Update()
    {
        UpdateAim();
    }

    private void FixedUpdate()
    {
        var target = Quaternion.LookRotation(AimDirection);
        _body.MoveRotation(Quaternion.RotateTowards(_body.rotation, target, _turnSpeed * Time.fixedDeltaTime));
    }

    private void UpdateAim()
    {
        Mouse mouse = Mouse.current;
        if (_camera == null || mouse == null)
            return;

        // 발 높이의 수평면과 커서 레이가 만나는 곳을 조준점으로 쓴다
        var floor = new Plane(Vector3.up, transform.position);
        Ray ray = _camera.ScreenPointToRay(mouse.position.ReadValue());
        if (!floor.Raycast(ray, out float distance))
            return;

        AimPoint = ray.GetPoint(distance);
        Vector3 toAim = AimPoint - transform.position;
        toAim.y = 0f;
        if (toAim.sqrMagnitude > MinAimDistanceSqr)
            AimDirection = toAim.normalized;
    }
}
