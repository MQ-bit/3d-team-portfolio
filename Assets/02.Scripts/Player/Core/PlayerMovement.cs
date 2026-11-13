using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;

/// 플레이어 몸의 이동 전부: 입력 이동, 속도 배율, 도약이동(Leap), 순간이동(Teleport).
/// 입력은 Update에서 읽고 속도는 FixedUpdate에서 Rigidbody에 적용한다. 거리·시간 같은 수치는 부르는 쪽(스킬 데이터)이 정한다.
[DefaultExecutionOrder(-200)]
[RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
public class PlayerMovement : MonoBehaviour, IInterruptible
{
    // 벽에 닿기 직전에서 멈추도록 남기는 간격
    private const float WallSkin = 0.05f;

    // 바닥에 닿아 있는 캡슐이 바닥을 벽으로 착각하지 않도록 쓸어 볼 때만 살짝 띄운다
    private const float FloorClearance = 0.1f;

    // 바닥 판정: 발 아래 이 거리(m) 안이고, 면의 위쪽 성분이 이 값 이상(약 45도)이면 서 있는 것으로 본다
    private const float GroundCheckDistance = 0.2f;
    private const float MinWalkableNormalY = 0.7f;
    private const float GroundCheckLift = 0.3f;

    // 순간이동 도착 지점의 땅 높이를 찾을 때 위·아래로 보는 거리(m). 위는 오르막 45도로 가장 멀리 갔을 때 오르는 높이 정도까지 본다
    private const float TeleportProbeUp = 4f;
    private const float TeleportProbeDown = 2f;
    // shortcut: 아래 버퍼들은 짧은 레이·캡슐 쓸기라 넘칠 일이 없다고 본다. 넘치면 가장 가까운 면이 빠질 수 있다(NonAlloc은 가까운 순을 보장하지 않는다).
    private static readonly RaycastHit[] GroundHits = new RaycastHit[16];
    private static readonly RaycastHit[] CastHits = new RaycastHit[16];
    private static readonly RaycastHit[] RaisedHits = new RaycastHit[16];

    // 이 높이(m) 이하의 턱(램프와 플랫폼 이음새 등)은 이동 가능 거리를 줄이지 않는다
    private const float StepHeight = 0.3f;

    // 이동 가능 거리를 이 길이(m)씩 끊어 땅 높이를 따라가며 잰다. 구간마다 땅이 StepHeight 넘게 높아지면 그것은 경사가 아니라
    // 벽(낮은 벽 포함)이므로 따라 오르지 않고 막힌다. 구간 0.25m에서 45도 경사의 오름(0.25m)은 StepHeight 안이라 따라 오른다.
    private const float SweepStep = 0.25f;
    private const float SweepProbeUp = StepHeight;
    private const float SweepProbeDown = 0.6f;

    // 도약 중에는 한 스텝이 최대 0.5m(25m/s)라 45도 경사에서 그만큼 오를 수 있어 더 높은 곳에서 땅을 찾는다
    private const float LeapProbeUp = 0.6f;

    // 쓸기를 몸이 서 있는 자리에서 이만큼(m) 뒤에서 시작한다. 벽에 붙어 있거나 살짝 겹쳐 선 몸은 처음부터 겹친 것으로 보여 벽이 무시되는데,
    // 조금 뒤에서 시작하면 그 벽이 정상적으로 앞을 막는 면으로 잡힌다.
    private const float BackOff = 0.1f;

    // 서 있는 몸이 땅 위에 자연스럽게 남는 간격. 둥근 발이 45도 경사에 서면 원점이 면 위 약 0.2m에 떠 있다 (접촉 여유 포함). 이보다 많이 떠 있는 것은 공중으로 본다
    private const float MaxRestOffset = 0.25f;

    // 서 있는 몸이 정상 간격(RestGap + 경사에 따른 둥근 발 간격)보다 SettleGap(m) 넘게 떠 있으면 정상 간격까지 내려앉힌다 (MaxSettleSpeed m/s 이하로)
    private const float SettleGap = 0.03f;
    private const float RestGap = 0.03f;
    private const float MaxSettleSpeed = 8f;
    private static readonly Collider[] Overlaps = new Collider[8];

    // 이 값 미만이면 평지가 아니라 경사로 본다 (이음새 같은 평지 법선 오차에는 경사 처리를 하지 않는다)
    private const float FlatGroundNormalY = 0.999f;

    // 기본 이동 속도는 직업 데이터에서 읽는다
    [SerializeField] private ClassStatsData _classStats;

    [Tooltip("이동 입력을 시작하거나 방향을 바꿀 때 속도가 따라가는 가속도 (m/s²). 클수록 반응이 빠르다")]
    [SerializeField, Min(1f)] private float _acceleration = 45f;

    [Tooltip("이동 입력을 뗐을 때 멈추는 감속도 (m/s²). 클수록 빨리 멈춘다")]
    [SerializeField, Min(1f)] private float _deceleration = 60f;

    private readonly List<(Object owner, float scale)> _speedScales = new();

    public ClassStatsData ClassStats => _classStats;

    private Rigidbody _body;
    private CapsuleCollider _capsule;
    private Camera _camera;
    private CharacterControl _control;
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
        _control = GetComponent<CharacterControl>();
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
        bool grounded = TryGetGroundNormal(out Vector3 ground);
        bool standing = !HasMoveInput && grounded;
        _body.useGravity = !standing;

        // 수평 속도는 목표 속도를 향해 가속·감속하며 따라간다 (입력이 바뀌어도 속도가 뚝 바뀌지 않는다)
        Vector3 target = MoveDirection * (_classStats.MoveSpeed * CurrentSpeedScale());
        Vector3 current = _body.linearVelocity;
        current.y = 0f;
        float rate = HasMoveInput ? _acceleration : _deceleration;
        var velocity = Vector3.MoveTowards(current, target, rate * Time.fixedDeltaTime);
        float feetY = _body.position.y;
        // 경사에서는 둥근 발 때문에 원점이 원래 면 위 radius*(1/cos-1)만큼 떠 있다. 그만큼은 정상이므로 공중으로 보지 않는다
        float restOffset = _capsule.radius * (1f / ground.y - 1f) + RestGap;
        if (standing && TrySweepGroundHeight(_body.position, feetY, SweepProbeUp, out float standY) && feetY - standY > restOffset + SettleGap)
        {
            // 서 있는데 땅에서 떠 있으면(0.2m 안이라 중력을 껐다) 그대로 얼어붙지 않고 땅으로 내려앉는다
            velocity.y = -Mathf.Min((feetY - standY - restOffset) / Time.fixedDeltaTime, MaxSettleSpeed);
        }
        else if (grounded && ground.y < FlatGroundNormalY)
        {
            // 경사 위에서는 면을 따라 오르내린다 (내리막에서 떠서 튀지 않고, 오르막이 벽처럼 막히지도 않는다)
            velocity.y = -(ground.x * velocity.x + ground.z * velocity.z) / ground.y;
        }
        else
        {
            // 경사 끝에서 남은 위쪽 속도로 위로 튀어 오르지 않도록 막는다. 점프는 없으므로 위로 가는 속도는 필요 없고, 낙하는 중력에 맡긴다
            velocity.y = standing ? 0f : Mathf.Min(_body.linearVelocity.y, 0f);
        }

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
        // 경사나 턱 위로 옮겨도 땅에 파묻히거나 허공에 뜨지 않도록 도착 지점의 땅 높이에 맞춘다
        bool snapped = TryFindGroundHeight(target, out float groundY);
        if (snapped)
            target.y = groundY;

        _body.position = target;
        transform.position = target;   // 보간 중이던 이전 위치가 남지 않도록 같이 옮긴다

        // 순간이동 전 속도를 이어받지 않는다: 이동 입력이 있으면 그 방향으로 계속 달리고, 없으면 선다
        Vector3 velocity = HasMoveInput ? MoveDirection * (_classStats.MoveSpeed * CurrentSpeedScale()) : Vector3.zero;
        velocity.y = snapped ? 0f : _body.linearVelocity.y;
        _body.linearVelocity = velocity;
        return clear;
    }

    // position 근처에 서도 되는 땅 높이. 충분히 높은 곳에서 아래로 쏘아 나온 걷는 면들 중, 몸이 들어가고(경사 속이나 지붕 위가 아님)
    // 지금 서 있는 높이와 가장 가까운 면을 고른다. 자기 몸과 움직이는 물체(적), 걸을 수 없는 급경사 면은 건너뛴다.
    private bool TryFindGroundHeight(Vector3 position, out float y)
    {
        y = position.y;
        float startY = _body.position.y;
        var origin = new Vector3(position.x, startY + TeleportProbeUp, position.z);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, GroundHits, TeleportProbeUp + TeleportProbeDown, ~0, QueryTriggerInteraction.Ignore);
        float bestGap = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = GroundHits[i];
            if (hit.collider.attachedRigidbody != null || hit.normal.y < MinWalkableNormalY)
                continue;

            float gap = Mathf.Abs(hit.point.y - startY);
            if (gap >= bestGap || !FitsAt(new Vector3(position.x, hit.point.y, position.z), hit.normal.y))
                continue;

            bestGap = gap;
            y = hit.point.y;
            found = true;
        }

        return found;
    }

    // feet에 서면 몸이 자기 말고 다른 콜라이더와 겹치지 않는가. 반지름을 조금 줄이고, 경사면 위에서는 둥근 발이 면에 닿지 않도록 경사만큼 더 띄워서 잰다.
    private bool FitsAt(Vector3 feet, float groundNormalY)
    {
        float radius = _capsule.radius * 0.9f;
        float lift = Mathf.Max(FloorClearance, radius * (1f / groundNormalY - 1f) + 0.05f);
        Vector3 center = feet + transform.TransformVector(_capsule.center) + Vector3.up * lift;
        float half = Mathf.Max(_capsule.height * 0.5f - radius, 0f);
        int count = Physics.OverlapCapsuleNonAlloc(center + Vector3.up * half, center - Vector3.up * half, radius, Overlaps, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (Overlaps[i] != _capsule)
                return false;
        }

        return true;
    }

    // ---------------------------------------------------------------- 내부: 입력 이동과 속도 배율

    // 진행 중인 도약을 끊는다 (조종이 바뀔 때). 속도 배율은 건 쪽이 푼다.
    public void CancelActions()
    {
        CancelLeap();
    }

    private Vector3 ReadMoveDirection()
    {
        // 조종 의도가 있으면 그것을 쓴다 (플레이어든 AI든 같은 경로)
        // shortcut: CharacterControl이 없는 프리팹(쌍석궁·메이지)은 아직 키보드를 직접 읽는다. 붙이면 이 아래 키 읽기를 지운다.
        if (_control != null)
            return Vector3.ClampMagnitude(_control.Intent.Move, 1f);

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
        float feetY = _body.position.y;
        Vector3 next = _body.position + velocity * Time.fixedDeltaTime;
        if (TrySweepGroundHeight(next, feetY, LeapProbeUp, out float nextGroundY))
        {
            // 이번 스텝이 닿을 지점의 땅 높이로 정확히 올라가거나 내려간다. 경사를 오를 때 위쪽 속도가 남아 램프 끝에서 몸이 뜨거나,
            // 위쪽 속도를 막아서 오르막이 벽처럼 막히는 일이 없다. 서 있을 때 땅 위에 남는 간격(몸 오프셋)은 그대로 유지한다.
            float offset = TrySweepGroundHeight(_body.position, feetY, LeapProbeUp, out float nowGroundY) ? Mathf.Clamp(feetY - nowGroundY, 0f, MaxRestOffset) : 0f;
            velocity.y = (nextGroundY + offset - feetY) / Time.fixedDeltaTime;
        }
        else
        {
            // 땅이 없으면(낭떠러지) 위로 튀지 않도록 위쪽 속도는 막고 낙하는 중력에 맡긴다
            velocity.y = Mathf.Min(_body.linearVelocity.y, 0f);
        }

        _body.linearVelocity = velocity;
        _leapRemaining -= step;
    }

    private void EndLeap()
    {
        IsLeaping = false;
        _leapRemaining = 0f;
        // 경사를 따라 오르던 위쪽 속도가 남아 도약이 끝나는 순간 몸이 튀어 오르지 않게 한다
        _body.linearVelocity = new Vector3(0f, Mathf.Min(_body.linearVelocity.y, 0f), 0f);
        LeapFinished?.Invoke();
    }

    // 발 아래 짧은 거리에 걸을 수 있는 면(약 45도 이하 경사의 정지한 면)이 있는가. 적·움직이는 물체 위는 바닥으로 보지 않는다.
    private bool IsOnWalkableGround()
    {
        return TryGetGroundNormal(out _);
    }

    private bool TryGetGroundNormal(out Vector3 normal)
    {
        Vector3 center = transform.TransformPoint(_capsule.center);
        float halfSegment = Mathf.Max(_capsule.height * 0.5f - _capsule.radius, 0f);
        // 경사면 위에서는 구가 처음부터 경사면과 겹쳐 아무것도 못 맞히므로, 위에서 시작해 그만큼 더 쏜다
        Vector3 start = center - Vector3.up * halfSegment + Vector3.up * GroundCheckLift;
        normal = Vector3.up;
        if (!Physics.SphereCast(start, _capsule.radius * 0.9f, Vector3.down, out RaycastHit hit, GroundCheckLift + GroundCheckDistance, ~0, QueryTriggerInteraction.Ignore)
            || hit.rigidbody != null || hit.normal.y < MinWalkableNormalY)
        {
            return false;
        }

        normal = hit.normal;
        return true;
    }

    /// <summary>direction(수평)으로 maxDistance만큼 움직일 때 벽에 막히기 전까지 갈 수 있는 거리. 막히지 않으면 maxDistance.</summary>
    private float ClearDistance(Vector3 direction, float maxDistance)
    {
        if (direction.sqrMagnitude < 0.0001f)
            return 0f;

        direction.y = 0f;
        direction.Normalize();

        // 서 있는 높이에서 수평으로 한 번에 쓸면 오르막 끝의 플랫폼이 "앞에 선 벽"으로 보인다. 몸은 경사를 따라 오르므로,
        // 짧은 구간(SweepStep)씩 그 지점의 땅 높이를 따라가며 쓸어서 막히는 곳까지의 수평 거리를 더한다.
        Vector3 feet = transform.position;
        float travelled = 0f;
        while (travelled < maxDistance - 0.001f)
        {
            float stepLength = Mathf.Min(SweepStep, maxDistance - travelled);
            Vector3 end = feet + direction * stepLength;
            end.y = SweepGroundHeight(end, feet.y);

            Vector3 move = end - feet;
            float blockedAt = SweepBody(feet, move.normalized, move.magnitude);
            if (blockedAt >= 0f)
                return Mathf.Max(travelled + blockedAt * (stepLength / move.magnitude) - WallSkin, 0f);

            feet = end;
            travelled += stepLength;
        }

        return maxDistance;
    }

    // feet에 선 몸을 direction(길이 1)으로 distance만큼 쓸었을 때 처음 막히는 거리. 막히지 않으면 -1.
    private float SweepBody(Vector3 feet, Vector3 direction, float distance)
    {
        Vector3 center = feet + (transform.TransformPoint(_capsule.center) - transform.position) + Vector3.up * FloorClearance - direction * BackOff;
        float halfSegment = Mathf.Max(_capsule.height * 0.5f - _capsule.radius, 0f);
        Vector3 top = center + Vector3.up * halfSegment;
        Vector3 bottom = center - Vector3.up * halfSegment;
        float castDistance = distance + BackOff + WallSkin;

        // 걸을 수 있는 경사면(법선이 위쪽에 가까운 면)은 벽이 아니므로 건너뛰고, 서 있는 몸으로 막는 면만 벽으로 센다.
        // NonAlloc은 처음부터 겹친 콜라이더(자기 몸, 몸에 붙은 적)를 거리 0에 접점 (0,0,0)으로 돌려주므로 단일 CapsuleCast처럼 무시한다.
        int count = Physics.CapsuleCastNonAlloc(top, bottom, _capsule.radius, direction, CastHits, castDistance, ~0, QueryTriggerInteraction.Ignore);

        // 램프 끝과 플랫폼 모서리 같은 아주 낮은 턱은 막는 것이 아니다. 바닥을 StepHeight까지 띄운 몸으로 한 번 더 쏴서,
        // 그 몸이 닿지 않는 콜라이더(턱 높이 아래만 걸리는 것)는 넘을 수 있는 턱으로 보고 건너뛴다.
        Vector3 raisedBottom = bottom + Vector3.up * (StepHeight - FloorClearance);
        int raisedCount = Physics.CapsuleCastNonAlloc(top, raisedBottom, _capsule.radius, direction, RaisedHits, castDistance, ~0, QueryTriggerInteraction.Ignore);

        float nearest = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = CastHits[i];
            bool startedOverlapping = hit.distance <= 0f && hit.point == Vector3.zero;
            if (startedOverlapping || hit.normal.y >= MinWalkableNormalY || !BlocksRaisedBody(hit.collider, raisedCount))
                continue;

            nearest = Mathf.Min(nearest, hit.distance);
        }

        return nearest < float.MaxValue ? Mathf.Max(nearest - BackOff, 0f) : -1f;
    }

    // position 근처의 땅 높이. refY 위쪽 SweepProbeUp에서 아래로 쏘아 걸을 수 있는 면 중 가장 높은 곳을 쓴다. 없으면 refY를 그대로 쓴다.
    private static float SweepGroundHeight(Vector3 position, float refY)
    {
        return TrySweepGroundHeight(position, refY, SweepProbeUp, out float y) ? y : refY;
    }

    private static bool TrySweepGroundHeight(Vector3 position, float refY, float probeUp, out float y)
    {
        var origin = new Vector3(position.x, refY + probeUp, position.z);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, GroundHits, probeUp + SweepProbeDown, ~0, QueryTriggerInteraction.Ignore);
        y = float.MinValue;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = GroundHits[i];
            if (hit.collider.attachedRigidbody == null && hit.normal.y >= MinWalkableNormalY)
                y = Mathf.Max(y, hit.point.y);
        }

        if (y > float.MinValue)
            return true;

        y = refY;
        return false;
    }

    // 바닥을 띄운 몸의 쓸기 결과(RaisedHits)에 collider가 있는가. 없으면 그 콜라이더는 StepHeight 아래만 가로막는 낮은 턱이다.
    private static bool BlocksRaisedBody(Collider collider, int raisedCount)
    {
        for (int i = 0; i < raisedCount; i++)
        {
            if (RaisedHits[i].collider == collider)
                return true;
        }

        return false;
    }
}
