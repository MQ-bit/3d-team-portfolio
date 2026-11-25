using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 캐릭터가 바라보는 방향의 단일 소유자 (요구사항: 캐릭터 이동·공격 방향 전환).
/// - 평소: 이동 입력이 있으면 이동 방향을 바라보고(FR-01), 입력이 0이면 회전하지 않고 마지막 방향을 유지한다(FR-02).
/// - 공격·스킬: Face로 방향을 요청하면 그쪽으로 먼저 돌고, 회전이 끝난 뒤에 콜백(공격 시작)을 부른다(FR-03·04).
///   Hold 시간 동안 그 방향을 유지하고, 끝나면 이동 입력이 있을 때 이동 방향으로 다시 돈다(FR-06).
/// 마우스 커서가 가리키는 바닥 지점(AimPoint)은 계속 구해 둔다. 볼트 발사처럼 지점이 필요한 곳에서 쓴다.
/// </summary>
[DefaultExecutionOrder(ControlOrder.Aim)]
[RequireComponent(typeof(Rigidbody), typeof(PlayerMovement))]
public class PlayerAim : MonoBehaviour, IInterruptible
{
    // 커서가 발밑 0.2m 안이면 조준 입력이 없는 것으로 본다 (방향 떨림 방지)
    private const float MinAimDistanceSqr = 0.04f;

    // 조준 각도의 한계(도): 걸어 설 수 있는 경사(45도)까지 따라가고 더 가파른 면은 이 각도로 자른다
    private const float MaxAimPitch = 45f;

    /// <summary>
    /// 근접·부채꼴 판정이 후보를 모으는 구의 반경에 곱하는 여유 배율. 구는 발 기준 3D 거리라 경사에서는 수평 사거리가 cos(경사각)만큼 짧아진다.
    /// 후보만 넓히고 정확한 거리·각도 검사는 수평 기준으로 다시 하므로 과하게 맞지 않는다. 1.3배는 약 40도 경사까지 덮는다.
    /// </summary>
    public const float SlopeReachScale = 1.3f;

    // 이 값 이상 위를 보는 면만 바닥으로 본다 (0.5면 약 60도까지의 경사)
    private const float MinGroundNormalY = 0.5f;

    // 법선의 위쪽 성분이 이 값 이상이면 평평한 면(약 8도 이하)으로 본다
    private const float FlatNormalY = 0.99f;

    private const float GroundRayLength = 200f;
    // shortcut: 커서 레이가 8개를 넘는 콜라이더를 지나면 가장 가까운 바닥이 빠질 수 있다(NonAlloc은 가까운 순을 보장하지 않는다). 지형이 겹겹이 쌓이면 늘린다.
    private const int MaxHits = 8;
    private static readonly RaycastHit[] Hits = new RaycastHit[MaxHits];

    // 콜백이 없는 방향 요청의 기본 유지 시간. 회전 대기 중에는 시간 초과로 공격을 버리지 않는다.
    private const float RequestTimeout = 0.5f;

    // 회전 속도(공격 방향 맞추기, 이동 방향 바라보기)는 직업 데이터(ClassStatsData)에서 읽는다
    [Tooltip("바라보는 방향과 목표 방향의 차이가 이 각도 이하면 회전 완료로 본다")]
    [SerializeField, Range(0.5f, 30f)] private float _facingTolerance = 5f;

    private PlayerMovement _movement;
    private Rigidbody _body;
    private CharacterControl _control;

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

    /// <summary>
    /// 커서 방향으로 경사면과 평행하게 겨눌 때의 각도(도). 오르막 쪽이면 +, 내리막이면 −.
    /// 커서가 경사면 위면 그 면의 기울기, 평평한 면 위면 지금 서 있는 땅의 기울기를 쓴다. 평지에서는 0이다.
    /// 공격·볼트가 지형을 따라 날고 상체가 그쪽으로 기울 때 쓴다.
    /// </summary>
    public float AimPitch { get; private set; }

    /// <summary>지금 커서가 조준 입력으로 유효한가 (마우스가 없거나 발밑이면 false).</summary>
    public bool HasAimInput { get; private set; }

    /// <summary>캐릭터 모델이 향하는 정면(수평 단위 벡터).</summary>
    public Vector3 FacingDirection => Flat(_body.rotation * Vector3.forward);

    /// <summary>
    /// 공격·스킬 방향: 마우스 커서가 유효하면 커서 방향(360도 어느 쪽이든), 없으면(마우스 없음·커서가 발밑) 지금 바라보는 방향.
    /// 이동 입력(WASD)은 쓰지 않는다: 쓰면 공격이 입력 키가 가리키는 몇 방향으로만 나간다.
    /// </summary>
    public Vector3 AttackDirection => HasAimInput ? AimDirection : FacingDirection;

    private void Awake()
    {
        _movement = GetComponent<PlayerMovement>();
        _body = GetComponent<Rigidbody>();
        _control = GetComponent<CharacterControl>();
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
        // 공격·스킬 때 방향을 맞추는 회전은 빠르게, 걸으며 방향을 바꾸는 회전은 부드럽게
        float turnSpeed = _hasRequest ? _movement.ClassStats.TurnSpeed : _movement.ClassStats.MoveTurnSpeed;
        _body.MoveRotation(Quaternion.RotateTowards(_body.rotation, look, turnSpeed * Time.fixedDeltaTime));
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

    /// <summary>조종이 바뀔 때: 진행 중인 방향 요청을 버린다.</summary>
    public void CancelActions()
    {
        CancelFacing();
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

    /// <summary>
    /// 수평 방향 flat을 AimPitch만큼 위(아래)로 기울인 3D 방향. 경사에서 볼트·시선이 지형을 따라가게 할 때 쓴다.
    /// </summary>
    public Vector3 WithPitch(Vector3 flat, float pitchDegrees)
    {
        flat = Flat(flat);
        if (flat == Vector3.zero)
            return flat;

        // 위로 올리는 회전: 수평 방향의 오른쪽 축을 중심으로 -pitch (양의 회전은 아래쪽)
        return Quaternion.AngleAxis(-pitchDegrees, Vector3.Cross(Vector3.up, flat)) * flat;
    }

    /// <summary>position 근처의 걷는 땅 높이. 몸보다 높은 경사면도 찾도록 위 1.5m에서 아래로 쏜다.</summary>
    public bool TryGroundHeight(Vector3 position, out float y)
    {
        return TryGroundBelow(position, out y, out _, 1.5f, 2.5f);
    }

    private void UpdateAim()
    {
        HasAimInput = false;

        // AI 모드는 마우스 대신 조종 의도의 조준점을 쓴다. 공격 코드는 그대로 AimPoint·AttackDirection만 읽는다.
        if (_control != null && _control.Mode == ControlMode.AI)
        {
            if (_control.Intent.HasAim)
                ApplyAimPoint(_control.Intent.AimPoint, false, Vector3.up);
            return;
        }

        // 플레이어 모드는 조종 의도의 커서 레이를 바닥에 맞춘다. 조종 구조가 없는 테스트 더미는 키보드·마우스 의도를 바로 쓴다
        ControlIntent intent = _control != null ? _control.Intent : PlayerDeviceInput.Current;
        if (intent.HasAimRay)
            ResolveAim(intent.AimRay);
    }

    // 커서 레이로 조준점과 경사 각도를 구한다 (시험할 수 있게 입력과 분리했다)
    private void ResolveAim(Ray ray)
    {
        HasAimInput = false;

        // 커서가 적을 가리키면(GameCursor가 공격 커서·발밑 고리를 띄운 적) 그 적의 발 위치를 조준점으로 쓴다 (11/23).
        // 레이가 적을 지나 닿는 바닥은 적보다 뒤쪽이라, 커서가 표시한 적과 공격 방향이 어긋났다.
        // 닿은 몸통 높이가 아니라 발밑 바닥 높이를 써서 경사 각도가 위로 튀지 않게 한다.
        if (GameCursor.TryGetHoveredEnemy(out Vector3 enemyFeet))
        {
            bool grounded = TryGroundBelow(enemyFeet, out float groundY, out Vector3 groundNormal);
            if (grounded)
                enemyFeet.y = groundY;

            ApplyAimPoint(enemyFeet, grounded, groundNormal);

            // 위아래 각도는 바닥 기울기가 아니라 적까지의 실제 높이 차로 정한다 (윗층·아래층 적도 맞게)
            Vector3 toEnemy = enemyFeet - transform.position;
            float flatDistance = new Vector2(toEnemy.x, toEnemy.z).magnitude;
            if (HasAimInput && flatDistance > 0.01f)
                AimPitch = Mathf.Clamp(Mathf.Atan2(toEnemy.y, flatDistance) * Mathf.Rad2Deg, -MaxAimPitch, MaxAimPitch);

            return;
        }

        // 실제 바닥(경사 포함)에 닿는 곳을 조준점으로 쓴다. 닿는 곳이 없거나 벽 옆면이면 발 높이의 수평면으로 대신한다.
        bool hitGround = TryGroundHit(ray, out Vector3 point, out Vector3 normal);
        if (!hitGround)
        {
            var floor = new Plane(Vector3.up, transform.position);
            if (!floor.Raycast(ray, out float distance))
                return;

            point = ray.GetPoint(distance);
        }

        ApplyAimPoint(point, hitGround, normal);
    }

    // 조준점에서 조준 방향과 경사 각도를 구한다. 마우스 레이와 AI 조준점이 같이 쓴다.
    private void ApplyAimPoint(Vector3 point, bool hitGround, Vector3 normal)
    {
        AimPoint = point;
        Vector3 toAim = AimPoint - transform.position;
        toAim.y = 0f;
        if (toAim.sqrMagnitude <= MinAimDistanceSqr)
            return;

        AimDirection = toAim.normalized;
        HasAimInput = true;

        // 경사 각도: 커서가 경사면 위면 그 면과, 평평한 면(바닥·상자 윗면)이면 지금 서 있는 땅과 평행하게 겨눈다.
        // 높이 차가 아니라 면의 기울기로 구하므로 커서가 가까워도 각도가 튀지 않고, 높은 상자 윗면은 오르막으로 치지 않는다.
        Vector3 surface = hitGround && normal.y < FlatNormalY ? normal : FeetNormal();
        Vector3 along = Vector3.ProjectOnPlane(AimDirection, surface).normalized;
        AimPitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(along.y, -1f, 1f)) * Mathf.Rad2Deg, -MaxAimPitch, MaxAimPitch);
    }

    // 발 밑 땅의 법선. 땅이 없으면 위쪽(평지)으로 본다.
    private Vector3 FeetNormal()
    {
        return TryGroundBelow(transform.position, out _, out Vector3 normal) ? normal : Vector3.up;
    }

    // 레이가 처음 닿는 걷는 면(법선이 위쪽에 가까운 면)을 찾는다. 자기 자신, 움직이는 물체, 피해를 받는 대상(적)은 건너뛴다.
    // 바닥(Ground)만 본다: 벽·기둥 윗면(Environment)도 위를 향해 있어 앞쪽 벽이 조준점을 뺏어 갔다 (11/24)
    private bool TryGroundHit(Ray ray, out Vector3 point, out Vector3 normal)
    {
        point = default;
        normal = Vector3.up;
        int count = Physics.RaycastNonAlloc(ray, Hits, GroundRayLength, GameLayers.GroundMask, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            Collider collider = Hits[i].collider;
            if (Hits[i].distance >= nearest || collider.transform.IsChildOf(transform) || collider.attachedRigidbody != null
                || collider.GetComponentInParent<IDamageable>() != null)
            {
                continue;
            }

            // 벽 옆면 같은 가파른 면은 바닥이 아니다 (그 면에 닿은 레이가 조준을 위로 끌어올리지 않게)
            if (Hits[i].normal.y < MinGroundNormalY)
                continue;

            nearest = Hits[i].distance;
            point = Hits[i].point;
            normal = Hits[i].normal;
            found = true;
        }

        return found;
    }

    private bool TryGroundBelow(Vector3 position, out float y, out Vector3 normal, float up = 0.5f, float length = 1.5f)
    {
        y = 0f;
        normal = Vector3.up;
        int count = Physics.RaycastNonAlloc(position + Vector3.up * up, Vector3.down, Hits, length, GameLayers.TerrainMask, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            Collider collider = Hits[i].collider;
            if (Hits[i].distance >= nearest || collider.transform.IsChildOf(transform) || collider.attachedRigidbody != null
                || collider.GetComponentInParent<IDamageable>() != null)
            {
                continue;
            }

            nearest = Hits[i].distance;
            y = Hits[i].point.y;
            normal = Hits[i].normal;
            found = true;
        }

        return found;
    }
}
