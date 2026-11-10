using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 캐릭터가 바라보는 방향의 단일 소유자 (요구사항: 캐릭터 이동·공격 방향 전환).
/// - 평소: 이동 입력이 있으면 이동 방향을 바라보고(FR-01), 입력이 0이면 회전하지 않고 마지막 방향을 유지한다(FR-02).
/// - 공격·스킬: Face로 방향을 요청하면 그쪽으로 먼저 돌고, 회전이 끝난 뒤에 콜백(공격 시작)을 부른다(FR-03·04).
///   Hold 시간 동안 그 방향을 유지하고, 끝나면 이동 입력이 있을 때 이동 방향으로 다시 돈다(FR-06).
/// 마우스 커서가 가리키는 바닥 지점(AimPoint)은 계속 구해 둔다. 볼트 발사처럼 지점이 필요한 곳에서 쓴다.
/// </summary>
[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(Rigidbody), typeof(PlayerMovement))]
public class PlayerAim : MonoBehaviour
{
    // 커서가 발밑 0.2m 안이면 조준 입력이 없는 것으로 본다 (방향 떨림 방지)
    private const float MinAimDistanceSqr = 0.04f;

    // 콜백이 없는 방향 요청의 기본 유지 시간. 회전 대기 중에는 시간 초과로 공격을 버리지 않는다.
    private const float RequestTimeout = 0.5f;

    // shortcut: 수치를 인스펙터 값으로 둔다. MG17에서 ClassStatsData를 읽도록 바꾼다. 기획에서 회전 속도와 시간 상한을 정하면 이 값을 바꾼다.
    [SerializeField] private float _turnSpeed = 1440f;

    [Tooltip("바라보는 방향과 목표 방향의 차이가 이 각도 이하면 회전 완료로 본다")]
    [SerializeField, Range(0.5f, 30f)] private float _facingTolerance = 5f;

    private PlayerMovement _movement;
    private Rigidbody _body;
    private Camera _camera;

    private Vector3 _requested;
    private bool _hasRequest;
    private float _requestUntil;
    private Action _onFaced;
    private bool _stopped;
    private int _requestFrame;
    public bool IsTurning => _onFaced != null;
    public bool IsStopped => _stopped;

    /// <summary>마우스 커서가 가리키는 바닥 지점.</summary>
    public Vector3 AimPoint { get; private set; }

    /// <summary>마지막으로 유효했던 커서 방향(수평 단위 벡터).</summary>
    public Vector3 AimDirection { get; private set; }

    /// <summary>지금 커서가 조준 입력으로 유효한가 (마우스가 없거나 발밑이면 false).</summary>
    public bool HasAimInput { get; private set; }

    /// <summary>캐릭터 모델이 향하는 정면(수평 단위 벡터).</summary>
    public Vector3 FacingDirection => Flat(_body.rotation * Vector3.forward);

    /// <summary>공격·스킬 기본 방향: 이동 입력이 있으면 그 방향, 없으면 현재 바라보는 방향.</summary>
    public Vector3 AttackDirection => _movement.HasMoveInput ? Flat(_movement.MoveDirection) : FacingDirection;

    private void Awake()
    {
        _movement = GetComponent<PlayerMovement>();
        _body = GetComponent<Rigidbody>();
        _camera = Camera.main;
        AimDirection = Flat(transform.forward);
    }

    private void Update()
    {
        UpdateAim();

        if (!_hasRequest || _stopped || _movement.IsLeaping)
            return;

        // 회전이 끝난 뒤의 다음 업데이트에서 시작 신호를 준다 (회전과 공격이 같은 프레임에 시작하지 않는다)
        if (_onFaced != null && Time.frameCount > _requestFrame && IsFacing(_requested))
            FireFaced();

        if (_onFaced == null && Time.time >= _requestUntil)
        {
            _hasRequest = false;
            _onFaced = null;
        }
    }

    private void FixedUpdate()
    {
        // 도약(회피) 중에는 방향을 바꾸지 않는다
        if (_stopped || _movement.IsLeaping)
            return;

        Vector3 target;
        if (_hasRequest)
            target = _requested;
        else if (_movement.HasMoveInput)
            target = Flat(_movement.MoveDirection);
        else
            return;   // 입력이 없으면 회전하지 않고 마지막 방향을 유지한다

        var look = Quaternion.LookRotation(target);
        _body.MoveRotation(Quaternion.RotateTowards(_body.rotation, look, _turnSpeed * Time.fixedDeltaTime));
    }

    /// <summary>
    /// direction을 요청 순간에 고정하고 회전 완료 후 다음 프레임부터 onFaced를 한 번 부른다.
    /// 공격·스킬은 onFaced에서 시작하고 Hold로 동작 시간만큼 방향을 유지한다. 대기 중인 요청은 다시 보내지 않는다.
    /// </summary>
    public void Face(Vector3 direction, Action onFaced = null)
    {
        if (_stopped)
            return;

        direction = Flat(direction);
        _requested = direction.sqrMagnitude > 0.0001f ? direction : FacingDirection;
        _hasRequest = true;
        _requestUntil = Time.time + RequestTimeout;
        _onFaced = onFaced;
        _requestFrame = Time.frameCount;
    }

    /// <summary>요청한 방향을 seconds 동안 유지한다 (공격·스킬 동작 시간). 끝나면 이동 방향으로 돌아간다.</summary>
    public void Hold(float seconds)
    {
        _requestUntil = Time.time + Mathf.Max(seconds, 0f);
    }

    /// <summary>피격·사망처럼 회전을 바로 멈춰야 할 때. Resume을 부를 때까지 요청도 이동 방향 회전도 하지 않는다.</summary>
    public void Interrupt()
    {
        _hasRequest = false;
        _onFaced = null;
        _stopped = true;
    }

    public void Resume()
    {
        _stopped = false;
    }

    public void CancelFacing()
    {
        _hasRequest = false;
        _onFaced = null;
    }

    private void OnDisable()
    {
        CancelFacing();
    }

    private void FireFaced()
    {
        Action callback = _onFaced;
        _onFaced = null;
        callback?.Invoke();
    }

    private bool IsFacing(Vector3 direction)
    {
        return Vector3.Angle(FacingDirection, direction) <= _facingTolerance;
    }

    private static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.zero;
    }

    private void UpdateAim()
    {
        Mouse mouse = Mouse.current;
        HasAimInput = false;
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
        {
            AimDirection = toAim.normalized;
            HasAimInput = true;
        }
    }
}
