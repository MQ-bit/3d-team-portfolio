using System;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 스폰 위치 규칙 (적 상세 기획서 9장). 거리·화면 여유·방향 비중은 SpawnTableData에서 채우고(FromTable),
    /// 나머지(흔드는 각도, NavMesh 검색 반경, 시도 횟수)는 위치를 찾는 기술 값이라 여기 둔다.
    /// </summary>
    [Serializable]
    public struct SpawnPointSettings
    {
        [Min(0f)] public float MinDistance;
        [Min(0f)] public float MaxDistance;
        [Tooltip("화면 가장자리 바깥 여유 (뷰포트 비율). 0.1 = 화면보다 10% 더 바깥이어야 함")]
        [Min(0f)] public float ViewportMargin;
        [Tooltip("화면 가장자리에서 더 바깥으로 떨어뜨리는 거리 (최소, 최대 m)")]
        public Vector2 BeyondEdgeRange;
        [Tooltip("앞 / 옆 / 뒤 방향 비중. 합이 1이 아니어도 비율로 계산한다")]
        public Vector3 DirectionWeights;
        [Tooltip("고른 방향(0·±90·180도)에서 좌우로 흔드는 각도")]
        [Range(0f, 90f)] public float DirectionSpread;
        [Tooltip("후보 지점 근처에서 NavMesh를 찾는 반경")]
        [Min(0.1f)] public float SampleRadius;
        [Tooltip("방향 하나(앞·옆·뒤)를 찾을 때 시도 횟수. SpawnDirector가 방향을 바꿔 가며 다시 부른다")]
        [Min(1)] public int MaxAttempts;
        [Tooltip("화면 밖 자리를 못 찾았을 때 화면 안 대비책으로 시도하는 횟수")]
        [Min(0)] public int FallbackAttempts;

        /// <summary>SpawnTableData의 거리·화면 여유·방향 비중에 기술 값(Default)을 더한 설정.</summary>
        public static SpawnPointSettings FromTable(SpawnTableData table)
        {
            SpawnPointSettings settings = Default;
            settings.MinDistance = table.SpawnDistanceRange.x;
            settings.MaxDistance = table.SpawnDistanceRange.y;
            settings.ViewportMargin = table.SpawnViewportMargin;
            settings.BeyondEdgeRange = table.SpawnBeyondEdgeRange;
            settings.DirectionWeights = table.SpawnDirectionWeights;
            return settings;
        }

        public static SpawnPointSettings Default => new SpawnPointSettings
        {
            MinDistance = 12f,
            MaxDistance = 40f,
            ViewportMargin = 0.03f,
            BeyondEdgeRange = new Vector2(1f, 4f),
            DirectionWeights = new Vector3(0.4f, 0.3f, 0.3f),
            DirectionSpread = 30f,
            SampleRadius = 1.5f,
            MaxAttempts = 6,
            FallbackAttempts = 6,
        };
    }

    /// <summary>
    /// 대상 주변에서 NavMesh 위이고, 대상까지 실제로 걸어갈 수 있는 스폰 지점을 찾는다.
    /// 11/25: 쿼터뷰 화면은 플레이어 위쪽으로 멀리(약 32m), 아래쪽으로 가깝게(약 6m) 보여서, 고정 거리(12~20m)로는
    /// 화면 위쪽(진행 방향 앞일 때가 많음)에 한 번도 못 냈다. 그래서 고른 방향마다 바닥이 화면 가장자리를 벗어나는 거리를 재고
    /// 그 바로 바깥(BeyondEdgeRange)에 낸다. 거리는 MinDistance~MaxDistance로 자른다. 화면 밖 = 발과 머리가 둘 다 화면 밖.
    /// 여유(ViewportMargin)는 뷰포트 비율이라 쿼터뷰 위쪽에서는 크게 늘어난다 (0.1이면 위쪽 가장자리 29m → 47m). 작게 둔다.
    /// 걸어오는 길이는 곧은 거리 × PathDetourRatio 안이어야 한다 (벽을 크게 돌아와야 하는 자리는 뺀다).
    /// TryFindFallback: 화면 밖 자리가 아예 없을 때(막다른 방) 화면 안이라도 MinDistance 이상 떨어진 자리를 준다.
    /// 적은 등장할 때 땅에서 솟아오르므로 화면 안에서 나와도 어색하지 않다.
    /// MonoBehaviour가 아니라서 SpawnDirector가 하나 만들어 쓴다.
    /// </summary>
    public sealed class SpawnPointFinder
    {
        private const float SideAngle = 90f;
        private const float BackAngle = 180f;
        private const float CenterSampleRadius = 2f;
        // 걸어오는 길이 허용치: 곧은 거리의 이 배수까지 (방·복도를 조금 돌아오는 것은 허용)
        private const float PathDetourRatio = 1.5f;
        // 화면 가장자리 거리 찾기: 이 거리까지 이분 탐색, 반복 횟수
        private const float EdgeSearchMax = 80f;
        private const int EdgeSearchSteps = 10;
        // 화면 안 대비책: MinDistance부터 이만큼 더 먼 곳까지
        private const float FallbackDistanceSpan = 8f;
        // 진행 경로 따라 찾기: 목표(앞 구역)를 NavMesh에서 찾는 반경, 경로를 훑는 간격(m), 경로 옆으로 흔드는 거리(m)
        private const float GoalSampleRadius = 10f;
        private const float PathScanStep = 1f;
        private const float PathLateralJitter = 1.5f;
        // 화면 밖 판정은 발과 머리(이 높이) 둘 다 본다. 화면 아래쪽 가장자리 바로 밖에 내면 머리가 보이기 때문 (판정 여유값)
        private const float BodyHeight = 2f;

        private const int CornerBufferSize = 32;

        private readonly NavMeshPath _path = new NavMeshPath();   // CalculatePath마다 새로 만들지 않는다
        private readonly Vector3[] _corners = new Vector3[CornerBufferSize];
        private SpawnPointSettings _settings;

        public SpawnPointFinder(SpawnPointSettings settings)
        {
            _settings = settings;
        }

        public void SetSettings(SpawnPointSettings settings)
        {
            _settings = settings;
        }

        /// <summary>화면 밖 자리를 찾는다. 방향 비중은 설정값.</summary>
        public bool TryFind(Vector3 center, Vector3 forward, Camera camera, out Vector3 point)
        {
            return TryFind(center, forward, camera, _settings.DirectionWeights, out point);
        }

        /// <param name="center">대상(플레이어) 위치</param>
        /// <param name="forward">‘앞’ 방향 (진행 방향)</param>
        /// <param name="camera">null이면 화면 밖 검사를 건너뛰고 MinDistance~MaxDistance에서 고른다</param>
        /// <param name="directionWeights">앞 / 옆 / 뒤 비중 (재배치는 앞쪽만 쓰는 등 호출하는 쪽이 정한다)</param>
        public bool TryFind(Vector3 center, Vector3 forward, Camera camera, Vector3 directionWeights, out Vector3 point)
        {
            point = default;
            if (!NavMesh.SamplePosition(center, out NavMeshHit centerHit, CenterSampleRadius, NavMesh.AllAreas))
                return false;

            forward = Flatten(forward);
            for (int i = 0; i < _settings.MaxAttempts; i++)
            {
                Vector3 direction = PickDirection(forward, directionWeights);
                float distance = camera != null
                    ? EdgeDistance(camera, centerHit.position, direction) + UnityEngine.Random.Range(_settings.BeyondEdgeRange.x, _settings.BeyondEdgeRange.y)
                    : UnityEngine.Random.Range(_settings.MinDistance, _settings.MaxDistance);
                distance = Mathf.Clamp(distance, _settings.MinDistance, _settings.MaxDistance);

                if (!TrySample(centerHit.position, direction, distance, out Vector3 candidate))
                    continue;
                // NavMesh로 보정하면서 화면 안으로 밀렸을 수 있으므로 다시 확인한다
                if (camera != null && IsOnScreen(camera, candidate))
                    continue;
                if (!IsReachable(candidate, centerHit.position))
                    continue;

                point = candidate;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 진행 경로 위 자리: center에서 goal(앞 또는 뒤 구역)까지 NavMesh 경로를 따라가다 화면을 처음 벗어나는 지점 바로 너머(BeyondEdgeRange).
        /// 쿼터뷰에서 화면 위쪽 30m대는 벽·빈 곳일 때가 많아 방향으로는 앞에 내기 어렵다. 경로를 따르면 길이 꺾여 있어도 앞(뒤)에서 오고 걸어올 수 있다.
        /// 경로가 MaxDistance 안에서 화면을 못 벗어나면 false. 경로가 끊겼으면(PathPartial) 끊긴 곳까지만 본다.
        /// </summary>
        /// camera가 null이면 화면은 보지 않고 경로 위 MinDistance~MaxDistance 지점에 낸다 (11/26 송재현: 등장 연출이 있어 화면 안 스폰 허용).
        public bool TryFindAlongRoute(Vector3 center, Vector3 goal, Camera camera, out Vector3 point)
        {
            point = default;
            if (!NavMesh.SamplePosition(center, out NavMeshHit centerHit, CenterSampleRadius, NavMesh.AllAreas))
                return false;
            if (!NavMesh.SamplePosition(goal, out NavMeshHit goalHit, GoalSampleRadius, NavMesh.AllAreas))
                return false;
            // 닫힌 막힌 벽·습격 방 철창에 끊긴 길(PathPartial)도 끊긴 곳까지는 걸어올 수 있으니 그 구간을 쓴다 (11/26 송재현).
            // 예전에는 끊기면 앞쪽 스폰을 통째로 포기해서, 벽을 여느라 머무는 동안 적이 옆·뒤에서만 나왔다
            if (!NavMesh.CalculatePath(centerHit.position, goalHit.position, NavMesh.AllAreas, _path) || _path.status == NavMeshPathStatus.PathInvalid)
                return false;

            int count = _path.GetCornersNonAlloc(_corners);
            float distance;
            if (camera != null)
            {
                if (!TryFindExitAlongPath(camera, count, out float exitDistance))
                    return false;

                distance = exitDistance + UnityEngine.Random.Range(_settings.BeyondEdgeRange.x, _settings.BeyondEdgeRange.y);
            }
            else
            {
                float length = PathLengthOf(count);
                if (length < _settings.MinDistance)
                    return false;

                distance = UnityEngine.Random.Range(_settings.MinDistance, Mathf.Min(_settings.MaxDistance, length));
            }

            Vector3 onPath = PointAlongPath(count, distance);
            Vector2 jitter = UnityEngine.Random.insideUnitCircle * PathLateralJitter;
            Vector3 candidate = onPath + new Vector3(jitter.x, 0f, jitter.y);
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, _settings.SampleRadius, NavMesh.AllAreas))
                return false;
            if (!IsInDistanceRange(hit.position, centerHit.position) || (camera != null && IsOnScreen(camera, hit.position)))
                return false;
            // 흔들면서 벽 너머로 넘어가지 않았는지 (경로 위 지점에서 곧장 이어져야 한다)
            if (NavMesh.Raycast(onPath, hit.position, out _, NavMesh.AllAreas))
                return false;

            point = hit.position;
            return true;
        }

        // 경로를 PathScanStep 간격으로 훑어 발·머리가 처음 화면 밖이 되는 경로 거리. MaxDistance까지 못 벗어나면 false
        private bool TryFindExitAlongPath(Camera camera, int count, out float exitDistance)
        {
            exitDistance = 0f;
            float walked = 0f;
            for (int i = 1; i < count; i++)
            {
                Vector3 a = _corners[i - 1];
                Vector3 b = _corners[i];
                float length = Vector3.Distance(a, b);
                for (float s = 0f; s < length; s += PathScanStep)
                {
                    if (walked + s > _settings.MaxDistance)
                        return false;
                    if (!IsOnScreen(camera, Vector3.Lerp(a, b, s / length)))
                    {
                        exitDistance = walked + s;
                        return true;
                    }
                }

                walked += length;
            }

            return false;
        }

        private float PathLengthOf(int count)
        {
            float length = 0f;
            for (int i = 1; i < count; i++)
                length += Vector3.Distance(_corners[i - 1], _corners[i]);
            return length;
        }

        // 경로 위에서 시작점부터 distance만큼 간 지점 (끝을 넘으면 끝)
        private Vector3 PointAlongPath(int count, float distance)
        {
            for (int i = 1; i < count; i++)
            {
                float length = Vector3.Distance(_corners[i - 1], _corners[i]);
                if (distance <= length)
                    return Vector3.Lerp(_corners[i - 1], _corners[i], length > 0f ? distance / length : 0f);
                distance -= length;
            }

            return _corners[Mathf.Max(0, count - 1)];
        }

        /// <summary>
        /// 화면 밖 자리가 없을 때 쓰는 대비책: 화면 안이어도 MinDistance~(MinDistance + 8m) 떨어진, 걸어올 수 있는 자리.
        /// 방향은 고르게 (막다른 방에서는 열린 쪽이 어디든 쓴다).
        /// </summary>
        public bool TryFindFallback(Vector3 center, out Vector3 point)
        {
            point = default;
            if (!NavMesh.SamplePosition(center, out NavMeshHit centerHit, CenterSampleRadius, NavMesh.AllAreas))
                return false;

            for (int i = 0; i < _settings.FallbackAttempts; i++)
            {
                Vector3 direction = Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), Vector3.up) * Vector3.forward;
                float distance = UnityEngine.Random.Range(_settings.MinDistance, _settings.MinDistance + FallbackDistanceSpan);
                if (!TrySample(centerHit.position, direction, distance, out Vector3 candidate))
                    continue;
                if (!IsReachable(candidate, centerHit.position))
                    continue;

                point = candidate;
                return true;
            }

            return false;
        }

        // 바닥(center 높이)에서 direction으로 가다가 화면(여유 포함)을 벗어나는 거리. 처음부터 밖이면 0
        private float EdgeDistance(Camera camera, Vector3 center, Vector3 direction)
        {
            if (!IsOnScreen(camera, center))
                return 0f;
            if (IsOnScreen(camera, center + direction * EdgeSearchMax))
                return EdgeSearchMax;

            float inside = 0f;
            float outside = EdgeSearchMax;
            for (int i = 0; i < EdgeSearchSteps; i++)
            {
                float mid = (inside + outside) * 0.5f;
                if (IsOnScreen(camera, center + direction * mid))
                    inside = mid;
                else
                    outside = mid;
            }

            return outside;
        }

        private bool TrySample(Vector3 center, Vector3 direction, float distance, out Vector3 point)
        {
            point = default;
            if (!NavMesh.SamplePosition(center + direction * distance, out NavMeshHit hit, _settings.SampleRadius, NavMesh.AllAreas))
                return false;

            // NavMesh로 보정하면서 위치가 밀렸을 수 있으므로 거리 범위를 다시 확인한다
            if (!IsInDistanceRange(hit.position, center))
                return false;

            point = hit.position;
            return true;
        }

        // 열리지 않은 벽 너머처럼 걸어갈 수 없는 곳, 크게 돌아와야 하는 곳은 뺀다
        private bool IsReachable(Vector3 from, Vector3 to)
        {
            if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, _path) || _path.status != NavMeshPathStatus.PathComplete)
                return false;

            Vector3 offset = to - from;
            offset.y = 0f;
            return PathLength() <= offset.magnitude * PathDetourRatio;
        }

        // shortcut: 꺾이는 점이 버퍼(32개)를 다 채우면 길이 매우 구불구불하다는 뜻이라 너무 먼 것으로 친다
        private float PathLength()
        {
            int count = _path.GetCornersNonAlloc(_corners);
            if (count >= CornerBufferSize)
                return float.MaxValue;

            float length = 0f;
            for (int i = 1; i < count; i++)
                length += Vector3.Distance(_corners[i - 1], _corners[i]);
            return length;
        }

        private Vector3 PickDirection(Vector3 forward, Vector3 weights)
        {
            float angle = PickDirectionAngle(weights) + UnityEngine.Random.Range(-_settings.DirectionSpread, _settings.DirectionSpread);
            return Quaternion.AngleAxis(angle, Vector3.up) * forward;
        }

        private static float PickDirectionAngle(Vector3 weights)
        {
            float total = weights.x + weights.y + weights.z;
            if (total <= 0f)
                return 0f;

            float roll = UnityEngine.Random.value * total;
            if (roll < weights.x)
                return 0f;
            if (roll < weights.x + weights.y)
                return UnityEngine.Random.value < 0.5f ? SideAngle : -SideAngle;

            return BackAngle;
        }

        private static Vector3 Flatten(Vector3 forward)
        {
            forward.y = 0f;
            return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
        }

        /// <summary>대상과의 수평 거리가 MinDistance~MaxDistance 안인지.</summary>
        public bool IsInDistanceRange(Vector3 point, Vector3 center)
        {
            Vector3 offset = point - center;
            offset.y = 0f;
            float sqr = offset.sqrMagnitude;
            return sqr >= _settings.MinDistance * _settings.MinDistance
                && sqr <= _settings.MaxDistance * _settings.MaxDistance;
        }

        // 발이나 머리 중 하나라도 화면(여유 포함) 안이면 보인다
        private bool IsOnScreen(Camera camera, Vector3 foot)
        {
            return IsPointOnScreen(camera, foot) || IsPointOnScreen(camera, foot + Vector3.up * BodyHeight);
        }

        private bool IsPointOnScreen(Camera camera, Vector3 worldPoint)
        {
            Vector3 viewport = camera.WorldToViewportPoint(worldPoint);
            float margin = _settings.ViewportMargin;
            // z가 음수면 카메라 뒤쪽이라 화면에 보이지 않는다
            return viewport.z > 0f
                && viewport.x >= -margin && viewport.x <= 1f + margin
                && viewport.y >= -margin && viewport.y <= 1f + margin;
        }
    }
}
