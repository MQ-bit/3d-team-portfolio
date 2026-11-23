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
        [Tooltip("앞 / 옆 / 뒤 방향 비중. 합이 1이 아니어도 비율로 계산한다")]
        public Vector3 DirectionWeights;
        [Tooltip("고른 방향(0·±90·180도)에서 좌우로 흔드는 각도")]
        [Range(0f, 90f)] public float DirectionSpread;
        [Tooltip("후보 지점 근처에서 NavMesh를 찾는 반경")]
        [Min(0.1f)] public float SampleRadius;
        [Min(1)] public int MaxAttempts;

        /// <summary>SpawnTableData의 거리·화면 여유·방향 비중에 기술 값(Default)을 더한 설정.</summary>
        public static SpawnPointSettings FromTable(SpawnTableData table)
        {
            SpawnPointSettings settings = Default;
            settings.MinDistance = table.SpawnDistanceRange.x;
            settings.MaxDistance = table.SpawnDistanceRange.y;
            settings.ViewportMargin = table.SpawnViewportMargin;
            settings.DirectionWeights = table.SpawnDirectionWeights;
            return settings;
        }

        public static SpawnPointSettings Default => new SpawnPointSettings
        {
            MinDistance = 12f,
            MaxDistance = 20f,
            ViewportMargin = 0.1f,
            DirectionWeights = new Vector3(0.5f, 0.35f, 0.15f),
            DirectionSpread = 30f,
            SampleRadius = 1.5f,
            MaxAttempts = 16,
        };
    }

    /// <summary>
    /// 대상 주변에서 화면 밖이고, NavMesh 위이고, 대상까지 실제로 걸어갈 수 있는 스폰 지점을 찾는다.
    /// 걸어가는 길이도 MaxDistance 안이어야 한다 (11/23). 직선으로는 가까워도 벽을 돌아 멀리 와야 하는 자리는 뺀다.
    /// MonoBehaviour가 아니라서 SpawnDirector가 하나 만들어 쓴다.
    /// </summary>
    public sealed class SpawnPointFinder
    {
        private const float SideAngle = 90f;
        private const float BackAngle = 180f;
        private const float CenterSampleRadius = 2f;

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

        /// <param name="center">대상(플레이어) 위치</param>
        /// <param name="forward">‘앞’ 방향. 진행 방향을 받을 수 있게 되면 그것을 넘긴다</param>
        /// <param name="camera">null이면 화면 밖 검사를 건너뛴다</param>
        public bool TryFind(Vector3 center, Vector3 forward, Camera camera, out Vector3 point)
        {
            point = default;
            if (!NavMesh.SamplePosition(center, out NavMeshHit centerHit, CenterSampleRadius, NavMesh.AllAreas))
                return false;

            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;

            for (int i = 0; i < _settings.MaxAttempts; i++)
            {
                float angle = PickDirectionAngle() + UnityEngine.Random.Range(-_settings.DirectionSpread, _settings.DirectionSpread);
                Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * forward;
                float distance = UnityEngine.Random.Range(_settings.MinDistance, _settings.MaxDistance);
                Vector3 candidate = centerHit.position + direction * distance;

                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, _settings.SampleRadius, NavMesh.AllAreas))
                    continue;
                // NavMesh로 보정하면서 위치가 밀렸을 수 있으므로 거리 범위를 다시 확인한다
                if (!IsInDistanceRange(hit.position, centerHit.position))
                    continue;
                if (camera != null && IsOnScreen(camera, hit.position))
                    continue;
                // 열리지 않은 벽 너머처럼 걸어갈 수 없는 곳은 뺀다
                if (!NavMesh.CalculatePath(hit.position, centerHit.position, NavMesh.AllAreas, _path)
                    || _path.status != NavMeshPathStatus.PathComplete)
                {
                    continue;
                }
                // 바로 플레이어 쪽으로 올 수 있는 자리만: 걸어가는 길이가 최대 거리를 넘으면 뺀다
                if (PathLength() > _settings.MaxDistance)
                    continue;

                point = hit.position;
                return true;
            }

            return false;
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

        private float PickDirectionAngle()
        {
            Vector3 weights = _settings.DirectionWeights;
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

        /// <summary>대상과의 수평 거리가 MinDistance~MaxDistance 안인지. 묶음 흩뿌리기도 이 기준을 쓴다.</summary>
        public bool IsInDistanceRange(Vector3 point, Vector3 center)
        {
            Vector3 offset = point - center;
            offset.y = 0f;
            float sqr = offset.sqrMagnitude;
            return sqr >= _settings.MinDistance * _settings.MinDistance
                && sqr <= _settings.MaxDistance * _settings.MaxDistance;
        }

        private bool IsOnScreen(Camera camera, Vector3 worldPoint)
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
