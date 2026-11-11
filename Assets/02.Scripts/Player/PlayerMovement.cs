using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;

/// 플레이어 몸의 이동 전부: 입력 이동, 속도 배율, 도약이동(Leap), 순간이동(Teleport).
/// 입력은 Update에서 읽고 속도는 FixedUpdate에서 Rigidbody에 적용한다. 거리·시간 같은 수치는 부르는 쪽(스킬 데이터)이 정한다.
[DefaultExecutionOrder(-200)]
[RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
public class PlayerMovement : MonoBehaviour
{
    // 벽에 닿기 직전에서 멈추도록 남기는 간격
    private const float WallSkin = 0.05f;

    // 바닥에 닿아 있는 캡슐이 바닥을 벽으로 착각하지 않도록 쓸어 볼 때만 살짝 띄운다
    private const float FloorClearance = 0.1f;

    // 바닥 판정: 발 아래 이 거리(m) 안이고, 면의 위쪽 성분이 이 값 이상(약 45도)이면 서 있는 것으로 본다
    private const float GroundCheckDistance = 0.2f;
    private const float MinWalkableNormalY = 0.7f;
    private const float GroundCheckLift = 0.3f;

    // 기본 이동 속도는 직업 데이터에서 읽는다
    [SerializeField] private ClassStatsData _classStats;

    [Tooltip("이동 입력을 시작하거나 방향을 바꿀 때 속도가 따라가는 가속도 (m/s²). 클수록 반응이 빠르다")]
    [SerializeField, Min(1f)] private float _acceleration = 45f;

    [Tooltip("이동 입력을 뗐을 때 멈추는 감속도 (m/s²). 클수록 빨리 멈춘다")]
    [SerializeField, Min(1f)] private float _deceleration = 60f;

    private readonly List<(Object owner, float scale)> _speedScales = new();

    private Rigidbody _body;
    private CapsuleCollider _capsule;
    private Camera _camera;
    private Vector3 _leapVelocity;
    private float _leapRemaining;

    // ---------------------------------------------------------------- 상태와 이벤트

    /// <summary>지금 입력이 가리키는 수평 방향 (입력이 없으면 0). 바라보는 방향(PlayerAim)과 회피 방향 계산에 쓴다.</summary>
    public Vector3 MoveDirection { get; private set; }

    /// <summary>이동 입력이 있는가: 이 프레임의 입력 벡터가 0이 아니다 (요구사항의 "이동 방향" 정의).</summary>
    public bool HasMoveInput => MoveDirection.sqrMagnitude > 0.0001f;

    public bool IsLeaping { get; private set; }

    /// <summary>도약이 끝났을 때(중단 포함) 한 번 호출된다.</summary>
    public event System.Action LeapFinished;

    // ---------------------------------------------------------------- Unity 생명주기

    private void Awake()
    {
        _body = GetComponent<Rigidbody>();
        _capsule = GetComponent<CapsuleCollider>();
        _camera = Camera.main;
    }

    private void Update()
    {
        MoveDirection = ReadMoveDirection();
    }

    private void FixedUpdate()
    {
        if (IsLeaping)
        {
            _body.useGravity = true;
            StepLeap();
            return;
        }

        // 입력이 없고 바닥에 서 있으면 중력을 끄고 멈춘다: 마찰 0인 캡슐은 경사에서 중력에 조금씩 밀려 내려온다
        bool standing = !HasMoveInput && IsOnWalkableGround();
        _body.useGravity = !standing;

        // 수평 속도는 목표 속도를 향해 가속·감속하며 따라간다 (입력이 바뀌어도 속도가 뚝 바뀌지 않는다). 낙하 속도(y)는 중력에 맡긴다
        Vector3 target = MoveDirection * (_classStats.MoveSpeed * CurrentSpeedScale());
        Vector3 current = _body.linearVelocity;
        current.y = 0f;
        float rate = HasMoveInput ? _acceleration : _deceleration;
        var velocity = Vector3.MoveTowards(current, target, rate * Time.fixedDeltaTime);
        velocity.y = standing ? 0f : _body.linearVelocity.y;
        _body.linearVelocity = velocity;
    }

    private void OnDisable()
    {
        CancelLeap();
    }

    // ---------------------------------------------------------------- 공개 API: 속도 배율

    /// <summary>이동 속도에 배율을 건다 (감속은 1 미만, 패시브 보너스는 1 초과). 같은 owner가 다시 부르면 값만 바뀐다.</summary>
    public void SetSpeedScale(Object owner, float scale)
    {
        for (int i = 0; i < _speedScales.Count; i++)
        {
            if (_speedScales[i].owner == owner)
            {
                _speedScales[i] = (owner, scale);
                return;
            }
        }

        _speedScales.Add((owner, scale));
    }

    /// <summary>SetSpeedScale로 건 배율을 같은 owner로 푼다.</summary>
    public void ClearSpeedScale(Object owner)
    {
        for (int i = _speedScales.Count - 1; i >= 0; i--)
        {
            if (_speedScales[i].owner == owner)
                _speedScales.RemoveAt(i);
        }
    }

    // ---------------------------------------------------------------- 공개 API: 도약이동

    /// <summary>
    /// 도약이동: direction(수평)으로 distance를 duration초에 이동한다. 도약 중에는 입력 이동이 멈추고, 벽에 막히면 그 앞에서 멈춘다.
    /// 실제로 이동할 거리를 돌려주고, 0이면 시작하지 않은 것이다(이미 도약 중이거나 바로 앞이 벽).
    /// </summary>
    public float Leap(Vector3 direction, float distance, float duration)
    {
        // shortcut: 포물선 높이(도약 강타 연출)는 지원하지 않는다. 필요해지면 높이 곡선을 더한다.
        if (IsLeaping || duration <= 0f || distance <= 0f)
            return 0f;

        direction.y = 0f;
        float clear = ClearDistance(direction, distance);
        if (clear <= 0.01f)
            return 0f;

        // 막혀서 거리가 줄면 속도는 그대로 두고 시간만 줄인다
        float speed = distance / duration;
        _leapVelocity = direction.normalized * speed;
        _leapRemaining = clear / speed;
        IsLeaping = true;
        return clear;
    }

    /// <summary>붙잡힘·사망처럼 밖에서 도약을 끊어야 할 때 부른다.</summary>
    public void CancelLeap()
    {
        if (IsLeaping)
            EndLeap();
    }

    // ---------------------------------------------------------------- 공개 API: 순간이동

    /// <summary>
    /// 순간이동: direction(수평)으로 즉시 이동한다. 벽이 있으면 갈 수 있는 가장 먼 지점으로 가고, 실제 이동 거리를 돌려준다.
    /// 0이면 이동하지 않은 것이므로 부르는 쪽이 시전을 취소(쿨타임 시작 안 함)한다.
    /// </summary>
    public float Teleport(Vector3 direction, float maxDistance)
    {
        direction.y = 0f;
        float clear = ClearDistance(direction, maxDistance);
        if (clear <= 0.01f)
            return 0f;

        Vector3 target = _body.position + direction.normalized * clear;
        _body.position = target;
        transform.position = target;   // 보간 중이던 이전 위치가 남지 않도록 같이 옮긴다
        return clear;
    }

    // ---------------------------------------------------------------- 내부: 입력 이동과 속도 배율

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

    // 파괴된 owner가 남기고 간 값은 여기서 걸러낸다 (Unity 객체는 파괴되면 == null)
    private float CurrentSpeedScale()
    {
        float scale = 1f;
        for (int i = _speedScales.Count - 1; i >= 0; i--)
        {
            if (_speedScales[i].owner == null)
                _speedScales.RemoveAt(i);
            else
                scale *= _speedScales[i].scale;
        }

        return Mathf.Max(scale, 0f);
    }

    // ---------------------------------------------------------------- 내부: 도약과 순간이동이 같이 쓰는 것

    private void StepLeap()
    {
        // 마지막 물리 스텝까지 속도를 적용한 뒤 다음 스텝에서 끝낸다 (바로 끝내면 마지막 스텝이 정지로 지나가 거리가 모자란다)
        if (_leapRemaining <= 0f)
        {
            EndLeap();
            return;
        }

        // 남은 시간이 한 스텝보다 짧으면 그만큼만 움직여서 정해진 거리에 맞춘다
        float step = Mathf.Min(Time.fixedDeltaTime, _leapRemaining);
        Vector3 velocity = _leapVelocity * (step / Time.fixedDeltaTime);
        // 빠른 도약이 바닥 이음새나 턱에 걸려 위로 튀지 않도록 위쪽 속도는 막는다 (낙하는 중력에 맡긴다)
        velocity.y = Mathf.Min(_body.linearVelocity.y, 0f);
        _body.linearVelocity = velocity;
        _leapRemaining -= step;
    }

    private void EndLeap()
    {
        IsLeaping = false;
        _leapRemaining = 0f;
        _body.linearVelocity = new Vector3(0f, _body.linearVelocity.y, 0f);
        LeapFinished?.Invoke();
    }

    // 발 아래 짧은 거리에 걸을 수 있는 면(약 45도 이하 경사의 정지한 면)이 있는가. 적·움직이는 물체 위는 바닥으로 보지 않는다.
    private bool IsOnWalkableGround()
    {
        Vector3 center = transform.TransformPoint(_capsule.center);
        float halfSegment = Mathf.Max(_capsule.height * 0.5f - _capsule.radius, 0f);
        // 경사면 위에서는 구가 처음부터 경사면과 겹쳐 아무것도 못 맞히므로, 위에서 시작해 그만큼 더 쏜다
        Vector3 start = center - Vector3.up * halfSegment + Vector3.up * GroundCheckLift;
        return Physics.SphereCast(start, _capsule.radius * 0.9f, Vector3.down, out RaycastHit hit, GroundCheckLift + GroundCheckDistance, ~0, QueryTriggerInteraction.Ignore)
               && hit.rigidbody == null && hit.normal.y >= MinWalkableNormalY;
    }

    /// <summary>direction(수평)으로 maxDistance만큼 움직일 때 벽에 막히기 전까지 갈 수 있는 거리. 막히지 않으면 maxDistance.</summary>
    private float ClearDistance(Vector3 direction, float maxDistance)
    {
        if (direction.sqrMagnitude < 0.0001f)
            return 0f;

        direction.y = 0f;
        direction.Normalize();
        Vector3 center = transform.TransformPoint(_capsule.center) + Vector3.up * FloorClearance;
        float halfSegment = Mathf.Max(_capsule.height * 0.5f - _capsule.radius, 0f);
        Vector3 top = center + Vector3.up * halfSegment;
        Vector3 bottom = center - Vector3.up * halfSegment;

        // 자기 자신과 이미 겹친 콜라이더는 CapsuleCast가 무시한다
        if (Physics.CapsuleCast(top, bottom, _capsule.radius, direction, out RaycastHit hit, maxDistance + WallSkin, ~0, QueryTriggerInteraction.Ignore))
            return Mathf.Max(hit.distance - WallSkin, 0f);

        return maxDistance;
    }
}
