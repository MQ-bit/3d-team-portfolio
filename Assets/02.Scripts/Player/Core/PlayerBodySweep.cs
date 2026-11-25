using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// 플레이어 몸이 서 있는 땅과 앞길을 재는 물리 질의 모음 (PlayerMovement이 도약·순간이동·바닥 판정에 쓴다).
/// 이동 상태는 갖지 않는다: 질의 결과를 돌려주고, 도약 중 적과의 충돌 무시만 목록으로 들고 있다.
public class PlayerBodySweep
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

    // 묻힘 판정에 쓰는 몸 반지름 배율(발이 면에 정상으로 닿아 있는 것은 묻힘으로 보지 않는다)
    private const float BuriedRadiusScale = 0.8f;
    private const float TeleportProbeDown = 2f;
    // shortcut: 아래 버퍼들은 짧은 레이·캡슐 쓸기라 넘칠 일이 없다고 본다. 넘치면 가장 가까운 면이 빠질 수 있다(NonAlloc은 가까운 순을 보장하지 않는다).
    private static readonly RaycastHit[] GroundHits = new RaycastHit[16];
    private static readonly RaycastHit[] CastHits = new RaycastHit[16];
    private static readonly RaycastHit[] RaisedHits = new RaycastHit[16];
    private static readonly Collider[] Overlaps = new Collider[8];

    // 이 높이(m) 이하의 턱(램프와 플랫폼 이음새 등)은 이동 가능 거리를 줄이지 않는다
    private const float StepHeight = 0.3f;

    /// <summary>
    /// 이동 가능 거리를 이 길이(m)씩 끊어 땅 높이를 따라가며 잰다. 구간마다 땅이 StepHeight 넘게 높아지면 그것은 경사가 아니라
    /// 벽(낮은 벽 포함)이므로 따라 오르지 않고 막힌다. 구간 0.25m에서 45도 경사의 오름(0.25m)은 StepHeight 안이라 따라 오른다.
    /// </summary>
    public const float SweepStep = 0.25f;

    /// <summary>땅 높이를 찾을 때 기준 높이 위로 올라가서 시작하는 거리(m).</summary>
    public const float SweepProbeUp = StepHeight;
    private const float SweepProbeDown = 0.6f;

    // 쓸기를 몸이 서 있는 자리에서 이만큼(m) 뒤에서 시작한다. 벽에 붙어 있거나 살짝 겹쳐 선 몸은 처음부터 겹친 것으로 보여 벽이 무시되는데,
    // 조금 뒤에서 시작하면 그 벽이 정상적으로 앞을 막는 면으로 잡힌다.
    private const float BackOff = 0.1f;

    // 도약 중 이번 스텝에 닿을 적을 찾을 때 몸 둘레에 더하는 여유(m)
    private const float PassMargin = 0.3f;
    // shortcut: 한 번에 16개까지만 잡는다. 넘치면 일부 적이 이번 스텝에 몸을 막을 수 있고 다음 스텝에 잡힌다.
    private static readonly Collider[] NearHits = new Collider[16];

    private readonly Rigidbody _body;
    private readonly CapsuleCollider _capsule;
    private readonly Transform _transform;

    // 도약 동안 충돌을 꺼 둔 적 콜라이더 (RestoreEnemyCollisions에서 복구)
    private readonly List<Collider> _passedEnemies = new();

    // 몸이 실제로 부딪히는 레이어 (충돌 매트릭스 기준). 조종 전환으로 몸 레이어가 Player↔Companion으로 바뀌므로 그때그때 읽는다
    private int BodyCollisionMask => GameLayers.CollisionMaskOf(_transform.gameObject.layer);

    public PlayerBodySweep(Rigidbody body, CapsuleCollider capsule, Transform transform)
    {
        _body = body;
        _capsule = capsule;
        _transform = transform;
    }

    // ---------------------------------------------------------------- 바닥

    // 발 아래 짧은 거리에 걸을 수 있는 면(약 45도 이하 경사의 정지한 면)이 있는가. 적·움직이는 물체 위는 바닥으로 보지 않는다.
    public bool TryGetGroundNormal(out Vector3 normal)
    {
        Vector3 center = _transform.TransformPoint(_capsule.center);
        float halfSegment = Mathf.Max(_capsule.height * 0.5f - _capsule.radius, 0f);
        // 경사면 위에서는 구가 처음부터 경사면과 겹쳐 아무것도 못 맞히므로, 위에서 시작해 그만큼 더 쏜다
        Vector3 start = center - Vector3.up * halfSegment + Vector3.up * GroundCheckLift;
        normal = Vector3.up;
        if (!Physics.SphereCast(start, _capsule.radius * 0.9f, Vector3.down, out RaycastHit hit, GroundCheckLift + GroundCheckDistance, GameLayers.TerrainMask, QueryTriggerInteraction.Ignore)
            || hit.rigidbody != null || hit.normal.y < MinWalkableNormalY)
        {
            return false;
        }

        normal = hit.normal;
        return true;
    }

    /// <summary>몸이 지면 콜라이더 속에 들어가 있는가(경사 위에 도약해 내린 경우 등). 정상으로 서 있을 때의 접촉은 반지름을 줄여서 제외한다.</summary>
    public bool IsBuried()
    {
        // 구의 중심은 실제 몸과 같게 두고 반지름만 줄인다(아래 끝을 발에 맞추면 경사면에 정상으로 서도 면에 파고든 것으로 잰다)
        float radius = _capsule.radius * BuriedRadiusScale;
        Vector3 center = _transform.TransformPoint(_capsule.center);
        float half = Mathf.Max(_capsule.height * 0.5f - _capsule.radius, 0f);
        return Physics.OverlapCapsuleNonAlloc(center + Vector3.up * half, center - Vector3.up * half, radius, Overlaps, GameLayers.TerrainMask, QueryTriggerInteraction.Ignore) > 0;
    }

    /// <summary>position 근처의 땅 높이. refY 위쪽 probeUp에서 아래로 쏘아 걸을 수 있는 면 중 가장 높은 곳을 쓴다. 없으면 false이고 y는 refY.</summary>
    public static bool TrySweepGroundHeight(Vector3 position, float refY, float probeUp, out float y)
    {
        var origin = new Vector3(position.x, refY + probeUp, position.z);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, GroundHits, probeUp + SweepProbeDown, GameLayers.TerrainMask, QueryTriggerInteraction.Ignore);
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

    // position 근처의 땅 높이. 없으면 refY를 그대로 쓴다.
    private static float SweepGroundHeight(Vector3 position, float refY)
    {
        return TrySweepGroundHeight(position, refY, SweepProbeUp, out float y) ? y : refY;
    }

    // ---------------------------------------------------------------- 앞길

    /// <summary>가장 최근 ClearDistance가 막힌 콜라이더. 막히지 않았으면 null. 막은 것이 벽인지 아군인지 알아야 할 때 읽는다.</summary>
    public Collider LastBlocker { get; private set; }

    private Collider _sweepBlocker;

    /// <summary>direction(수평)으로 maxDistance만큼 움직일 때 벽에 막히기 전까지 갈 수 있는 거리. 막히지 않으면 maxDistance.</summary>
    public float ClearDistance(Vector3 direction, float maxDistance)
    {
        LastBlocker = null;
        if (direction.sqrMagnitude < 0.0001f)
            return 0f;

        direction.y = 0f;
        direction.Normalize();

        // 서 있는 높이에서 수평으로 한 번에 쓸면 오르막 끝의 플랫폼이 "앞에 선 벽"으로 보인다. 몸은 경사를 따라 오르므로,
        // 짧은 구간(SweepStep)씩 그 지점의 땅 높이를 따라가며 쓸어서 막히는 곳까지의 수평 거리를 더한다.
        Vector3 feet = _transform.position;
        float travelled = 0f;
        while (travelled < maxDistance - 0.001f)
        {
            float stepLength = Mathf.Min(SweepStep, maxDistance - travelled);
            Vector3 end = feet + direction * stepLength;
            end.y = SweepGroundHeight(end, feet.y);

            Vector3 move = end - feet;
            float blockedAt = SweepBody(feet, move.normalized, move.magnitude);
            if (blockedAt >= 0f)
            {
                LastBlocker = _sweepBlocker;
                return Mathf.Max(travelled + blockedAt * (stepLength / move.magnitude) - WallSkin, 0f);
            }

            feet = end;
            travelled += stepLength;
        }

        return maxDistance;
    }

    // feet에 선 몸을 direction(길이 1)으로 distance만큼 쓸었을 때 처음 막히는 거리. 막히지 않으면 -1.
    private float SweepBody(Vector3 feet, Vector3 direction, float distance)
    {
        Vector3 center = feet + (_transform.TransformPoint(_capsule.center) - _transform.position) + Vector3.up * FloorClearance - direction * BackOff;
        float halfSegment = Mathf.Max(_capsule.height * 0.5f - _capsule.radius, 0f);
        Vector3 top = center + Vector3.up * halfSegment;
        Vector3 bottom = center - Vector3.up * halfSegment;
        float castDistance = distance + BackOff + WallSkin;
        int blockMask = BodyCollisionMask;

        // 걸을 수 있는 경사면(법선이 위쪽에 가까운 면)은 벽이 아니므로 건너뛰고, 서 있는 몸으로 막는 면만 벽으로 센다.
        // 단, 걸을 수 있는 경사처럼 보이거나 처음부터 겹친 첫 접촉이어도 띄운 몸이 같은 콜라이더의 수직에 가까운 면에 닿으면 벽이다 (아래 TryGetRaisedWall).
        // NonAlloc은 처음부터 겹친 콜라이더(자기 몸, 몸에 붙은 적)를 거리 0에 접점 (0,0,0)으로 돌려주므로 단일 CapsuleCast처럼 무시한다.
        int count = Physics.CapsuleCastNonAlloc(top, bottom, _capsule.radius, direction, CastHits, castDistance, blockMask, QueryTriggerInteraction.Ignore);

        // 램프 끝과 플랫폼 모서리 같은 아주 낮은 턱은 막는 것이 아니다. 바닥을 StepHeight까지 띄운 몸으로 한 번 더 쏴서,
        // 그 몸이 닿지 않는 콜라이더(턱 높이 아래만 걸리는 것)는 넘을 수 있는 턱으로 보고 건너뛴다.
        Vector3 raisedBottom = bottom + Vector3.up * (StepHeight - FloorClearance);
        int raisedCount = Physics.CapsuleCastNonAlloc(top, raisedBottom, _capsule.radius, direction, RaisedHits, castDistance, blockMask, QueryTriggerInteraction.Ignore);

        float nearest = float.MaxValue;
        _sweepBlocker = null;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = CastHits[i];
            if (IsPassable(hit.collider))
                continue;

            // 첫 접촉이 서 있는 몸으로 막는 면(걸을 수 없는 면)이고 띄운 몸도 그 콜라이더에 닿으면 그 거리에서 막는다.
            // 아니면(걸을 수 있는 경사로 보이거나, 처음부터 겹친 접촉) 그 첫 접촉이 같은 콜라이더의 벽 면을 가렸을 수 있으므로
            // 띄운 몸이 수직에 가까운 면에 닿는지 따로 본다.
            bool startedOverlapping = hit.distance <= 0f && hit.point == Vector3.zero;
            float blockedAt = hit.distance;
            bool firstContactBlocks = !startedOverlapping && hit.normal.y < MinWalkableNormalY && BlocksRaisedBody(hit.collider, raisedCount);
            if (!firstContactBlocks && !TryGetRaisedWall(hit.collider, raisedCount, out blockedAt))
                continue;

            if (blockedAt < nearest)
            {
                nearest = blockedAt;
                _sweepBlocker = hit.collider;
            }
        }

        return nearest < float.MaxValue ? Mathf.Max(nearest - BackOff, 0f) : -1f;
    }

    // 캡슐 쓸기는 콜라이더 하나당 첫 접촉만 돌려준다. 벽에 바짝 붙으면 몸 아래 반구가 벽 아래쪽의 경사진 몰딩에 먼저 닿거나(법선이 45도쯤)
    // 몰딩 위로 오르는 걸음에서는 그 몰딩과 처음부터 겹쳐서, 첫 접촉이 걸을 수 있는 경사로 건너뛰어지거나 겹침으로 무시되고
    // 같은 콜라이더의 수직 벽 면이 통째로 무시되어 벽을 뚫고 갔다.
    // 바닥에서 띄운 몸은 그 몰딩에 닿지 않으므로, 같은 콜라이더에서 띄운 몸이 수직에 가까운 면(걸을 수 없는 면)에 닿으면 그것을 벽으로 보고 그 거리를 돌려준다.
    // 띄운 몸 자신이 처음부터 겹친 접촉(거리 0, 접점 (0,0,0))은 면의 방향을 알 수 없어 쓰지 않는다.
    private static bool TryGetRaisedWall(Collider collider, int raisedCount, out float distance)
    {
        for (int i = 0; i < raisedCount; i++)
        {
            RaycastHit raised = RaisedHits[i];
            bool startedOverlapping = raised.distance <= 0f && raised.point == Vector3.zero;
            if (raised.collider == collider && !startedOverlapping && raised.normal.y < MinWalkableNormalY)
            {
                distance = raised.distance;
                return true;
            }
        }

        distance = 0f;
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

    // ---------------------------------------------------------------- 순간이동 도착 지점

    /// <summary>
    /// position 근처에 서도 되는 땅 높이. 충분히 높은 곳에서 아래로 쏘아 나온 걷는 면들 중, 몸이 들어가고(경사 속이나 지붕 위가 아님)
    /// 지금 서 있는 높이와 가장 가까운 면을 고른다. 자기 몸과 움직이는 물체(적), 걸을 수 없는 급경사 면은 건너뛴다.
    /// </summary>
    public bool TryFindGroundHeight(Vector3 position, out float y, float probeUp = TeleportProbeUp)
    {
        return TryFindGroundHeight(position, out y, probeUp, TeleportProbeDown, GameLayers.TerrainMask);
    }

    /// <summary>
    /// 포물선 도약의 착지 높이. TryFindGroundHeight와 같지만 Ground 레이어(바닥·계단·받침)에만 내린다:
    /// 벽·기둥·소품 위(Environment)는 이동 경로가 아니므로 착지하지 않는다.
    /// </summary>
    public bool TryFindLandingHeight(Vector3 position, float probeUp, float probeDown, out float y)
    {
        return TryFindGroundHeight(position, out y, probeUp, probeDown, GameLayers.GroundMask);
    }

    private bool TryFindGroundHeight(Vector3 position, out float y, float probeUp, float probeDown, int mask)
    {
        y = position.y;
        float startY = _body.position.y;
        var origin = new Vector3(position.x, startY + probeUp, position.z);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, GroundHits, probeUp + probeDown, mask, QueryTriggerInteraction.Ignore);
        float bestGap = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = GroundHits[i];
            if (hit.collider.attachedRigidbody != null || hit.normal.y < MinWalkableNormalY || IsPassable(hit.collider))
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
        Vector3 center = feet + _transform.TransformVector(_capsule.center) + Vector3.up * lift;
        float half = Mathf.Max(_capsule.height * 0.5f - radius, 0f);
        int count = Physics.OverlapCapsuleNonAlloc(center + Vector3.up * half, center - Vector3.up * half, radius, Overlaps, BodyCollisionMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (Overlaps[i] != _capsule)
                return false;
        }

        return true;
    }

    // ---------------------------------------------------------------- 벽 넘기 판정 (포물선 도약)

    // Environment 장애물이 서 있는 바닥에서 이 높이(m) 넘게 솟았으면 넘을 수 없는 벽이다.
    // 계단 난간(1.2m)·높이 차 울타리(1.4m 이하)는 넘고, 던전 벽·기둥(4m)은 넘지 않는다
    private const float WallMinHeight = 1.8f;
    // 지나가는 장애물을 찾는 선의 높이(발 위, m). 바닥에 서 있는 장애물은 모두 이 높이를 지난다
    private const float WallLineHeight = 1f;
    // 장애물 꼭대기를 잴 때 위에서 쏘는 거리(m)
    private const float ObstacleTopProbe = 20f;
    // 장애물 면에서 안쪽으로 들어가 꼭대기·바닥을 재는 거리(m). 난간 두께(0.3m)보다 얇게
    private const float ObstacleInset = 0.1f;
    private static readonly int EnvironmentMask = 1 << GameLayers.Environment;
    // shortcut: 한 번에 16개까지만 본다. 도약 한 번(수 m)에 장애물 16개를 지나는 일은 없다고 본다
    private static readonly RaycastHit[] LineHits = new RaycastHit[16];

    /// <summary>
    /// from에서 to(발 위치)로 갈 때 넘을 수 없는 벽을 지나는가. 발 위 WallLineHeight 높이로 선을 그어 걸리는 Environment 장애물마다
    /// 자기 바닥에서 얼마나 솟았는지 잰다. 바닥·계단·받침(Ground)은 높이가 다른 땅이라 벽으로 보지 않는다.
    /// </summary>
    public static bool HasWallBetween(Vector3 from, Vector3 to)
    {
        Vector3 origin = from + Vector3.up * WallLineHeight;
        Vector3 line = to - from;
        float length = line.magnitude;
        if (length < 0.001f)
            return false;

        int count = Physics.RaycastNonAlloc(origin, line / length, LineHits, length, EnvironmentMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (IsWall(LineHits[i]))
                return true;
        }

        return false;
    }

    // 맞은 면에서 장애물 안쪽으로 조금 들어간 자리의 꼭대기 높이와 그 밑 바닥 높이를 비교한다. 잴 수 없으면 벽으로 본다
    private static bool IsWall(RaycastHit hit)
    {
        Vector3 inward = -new Vector3(hit.normal.x, 0f, hit.normal.z).normalized;
        Vector3 inside = hit.point + inward * ObstacleInset;
        var down = new Ray(new Vector3(inside.x, hit.point.y + ObstacleTopProbe, inside.z), Vector3.down);
        if (!hit.collider.Raycast(down, out RaycastHit top, ObstacleTopProbe * 2f))
            return true;

        if (!Physics.Raycast(top.point, Vector3.down, out RaycastHit ground, ObstacleTopProbe, GameLayers.GroundMask, QueryTriggerInteraction.Ignore))
            return true;

        return top.point.y - ground.point.y > WallMinHeight;
    }

    // ---------------------------------------------------------------- 적 통과

    // 도약·순간이동이 지나갈 수 있는 것: 적 캐릭터. 같은 편과 부서지는 소품(Team.Enemy지만 Kind가 Prop)은 계속 벽이다.
    private static bool IsPassable(Collider collider)
    {
        return collider.GetComponentInParent<IDamageable>() is { Team: Team.Enemy, Kind: TargetKind.Character };
    }

    /// <summary>feet에 서면 몸이 적 콜라이더와 겹치는가 (반지름을 줄여 몸에 붙어 선 적은 겹침으로 보지 않는다).</summary>
    public bool IsEnemyAt(Vector3 feet)
    {
        float radius = _capsule.radius * 0.9f;
        Vector3 center = feet + (_transform.TransformPoint(_capsule.center) - _transform.position) + Vector3.up * FloorClearance;
        float half = Mathf.Max(_capsule.height * 0.5f - radius, 0f);
        int count = Physics.OverlapCapsuleNonAlloc(center + Vector3.up * half, center - Vector3.up * half, radius, Overlaps, GameLayers.EnemyMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (Overlaps[i] != _capsule && IsPassable(Overlaps[i]))
                return true;
        }

        return false;
    }

    /// <summary>
    /// 도약하는 동안 이번 스텝(stepDistance만큼 움직인다)에 닿을 적과는 충돌을 끈다 (RestoreEnemyCollisions에서 복구).
    /// 경로에 새로 들어온 적도 매 스텝 잡는다.
    /// </summary>
    public void IgnoreEnemiesAhead(float stepDistance)
    {
        float reach = _capsule.radius + stepDistance + PassMargin;
        Vector3 center = _body.position + (_transform.TransformPoint(_capsule.center) - _transform.position);
        float half = Mathf.Max(_capsule.height * 0.5f - _capsule.radius, 0f);
        int count = Physics.OverlapCapsuleNonAlloc(center + Vector3.up * half, center - Vector3.up * half, reach, NearHits, GameLayers.EnemyMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider hit = NearHits[i];
            if (hit == _capsule || _passedEnemies.Contains(hit) || !IsPassable(hit))
                continue;

            Physics.IgnoreCollision(_capsule, hit, true);
            _passedEnemies.Add(hit);
        }
    }

    public void RestoreEnemyCollisions()
    {
        foreach (Collider enemy in _passedEnemies)
        {
            if (enemy != null)
                Physics.IgnoreCollision(_capsule, enemy, false);
        }

        _passedEnemies.Clear();
    }
}
