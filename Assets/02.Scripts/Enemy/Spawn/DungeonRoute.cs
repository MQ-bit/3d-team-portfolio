using System.Collections.Generic;
using BoneBreaker.Generation;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 절차 생성 던전에서 플레이어의 진행을 본다 (11/25). SpawnDirector가 하나 만들어 쓴다.
    /// LeftStart: 시작 구역(ZoneRole.Start) 밖으로 한 번이라도 나갔는지. 다시 들어와도 true로 남는다.
    /// Forward: 진행 방향. 지금까지 들어간 주 경로 구역 중 지금 있는(없으면 마지막으로 있던) 구역의 다음 구역 가운데 쪽.
    /// 잔가지에 들어가도 주 경로 기준을 유지한다. 마지막 구역이면 그 구역 가운데 쪽.
    /// TryGetRouteGoal: 앞·뒤 스폰(SpawnPointFinder.TryFindAlongRoute)이 경로를 따라갈 목표 = 두 구역 앞(뒤) 가운데. 감옥 구역은 건너뛴다.
    /// 생성기가 없는 씬(테스트 씬)은 LeftStart가 처음부터 true이고, Forward는 플레이어가 움직인 방향(멈춰 있으면 바라보는 방향)이다.
    /// </summary>
    public sealed class DungeonRoute
    {
        // 움직인 방향을 갱신하는 최소 이동 거리(m)
        private const float MoveSampleDistance = 0.5f;

        private DungeonGenerator _generator;
        private int _mainIndex;
        private int _maxMainIndex;
        private Vector3 _lastSample;
        private bool _hasSample;
        private Vector3 _moveDirection;

        /// <summary>시작 구역 밖으로 나간 적이 있는지.</summary>
        public bool LeftStart { get; private set; } = true;

        /// <summary>
        /// 맵 진행률 0~1 (11/26, 뼈 진행률 대신): 지금까지 밟은 주 경로 구역 중 가장 먼 순번 ÷ (주 경로 구역 수 - 1).
        /// 되돌아가도 줄지 않는다. 맵이 없으면 0.
        /// </summary>
        public float MapProgress => HasPlan && _generator.Plan.MainPath.Count > 1
            ? Mathf.Clamp01((float)_maxMainIndex / (_generator.Plan.MainPath.Count - 1))
            : 0f;

        public void Bind(DungeonGenerator generator)
        {
            Unbind();
            _generator = generator;
            if (_generator != null)
                _generator.Generated += OnGenerated;
            ResetRun();
        }

        public void Unbind()
        {
            if (_generator != null)
                _generator.Generated -= OnGenerated;
            _generator = null;
        }

        /// <summary>새 판(새 맵)이 시작되면 처음부터 센다.</summary>
        public void ResetRun()
        {
            LeftStart = !HasPlan;
            _mainIndex = 0;
            _maxMainIndex = 0;
            _hasSample = false;
            _moveDirection = Vector3.zero;
        }

        public void Tick(Vector3 playerPosition)
        {
            TrackMovement(playerPosition);

            Zone zone = FindZone(playerPosition);
            if (zone == null)
                return;

            if (zone.Role != ZoneRole.Start)
                LeftStart = true;
            if (zone.IsMain)
            {
                _mainIndex = zone.MainIndex;
                _maxMainIndex = Mathf.Max(_maxMainIndex, zone.MainIndex);
            }
        }

        /// <summary>진행 방향 (수평, 단위 벡터). fallback은 플레이어가 바라보는 방향.</summary>
        public Vector3 GetForward(Vector3 playerPosition, Vector3 fallback)
        {
            Vector3 direction = Vector3.zero;
            if (HasPlan)
            {
                MapPlan plan = _generator.Plan;
                int next = Mathf.Min(_mainIndex + 1, plan.MainPath.Count - 1);
                // 감옥 구역은 건너뛰고 그다음 구역 쪽을 앞으로 본다 (감옥 가운데는 창살 안쪽, 11/26 송재현)
                while (plan.MainPath[next].Role == ZoneRole.Jail && next + 1 < plan.MainPath.Count)
                    next++;
                direction = ZoneCenter(plan.MainPath[next]) - playerPosition;
            }
            else
            {
                direction = _moveDirection;
            }

            direction.y = 0f;
            if (direction.sqrMagnitude < 0.01f)
                direction = fallback;
            direction.y = 0f;
            return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
        }

        /// <summary>
        /// 경로 따라 스폰할 목표: 지금 주 경로 구역에서 zoneOffset만큼(앞 +2, 뒤 -2) 떨어진 구역 가운데 (끝을 넘으면 끝).
        /// 생성기가 없거나 목표가 지금 구역이면(시작·끝) false.
        /// </summary>
        public bool TryGetRouteGoal(int zoneOffset, out Vector3 goal)
        {
            goal = default;
            if (!HasPlan)
                return false;

            List<Zone> path = _generator.Plan.MainPath;
            int index = Mathf.Clamp(_mainIndex + zoneOffset, 0, path.Count - 1);
            // 감옥 구역 가운데는 창살 안쪽이라 걸어서 닿지 않는다 (11/26 송재현). 같은 쪽으로 한 구역 더 간다
            int step = zoneOffset > 0 ? 1 : -1;
            while (path[index].Role == ZoneRole.Jail && index + step >= 0 && index + step < path.Count)
                index += step;
            if (index == _mainIndex)
                return false;

            Zone zone = path[index];
            goal = ZoneCenter(zone) + Vector3.up * (zone.Level * _generator.Rules.LevelHeight);
            return true;
        }

        private bool HasPlan => _generator != null && _generator.Plan != null && _generator.Rules != null;

        private void OnGenerated(DungeonGenerator generator) => ResetRun();

        private void TrackMovement(Vector3 position)
        {
            if (!_hasSample)
            {
                _lastSample = position;
                _hasSample = true;
                return;
            }

            Vector3 moved = position - _lastSample;
            moved.y = 0f;
            if (moved.sqrMagnitude < MoveSampleDistance * MoveSampleDistance)
                return;

            _moveDirection = moved.normalized;
            _lastSample = position;
        }

        private Vector3 ZoneCenter(Zone zone)
        {
            float size = _generator.Plan.ZoneTiles * _generator.Rules.TileSize;
            return _generator.transform.TransformPoint(new Vector3((zone.Cell.x + 0.5f) * size, 0f, (zone.Cell.y + 0.5f) * size));
        }

        // 월드 좌표 → 생성기 기준 4m 타일 → 그 타일의 20m 구역. 맵 밖이면 null
        private Zone FindZone(Vector3 position)
        {
            if (!HasPlan)
                return null;

            MapPlan plan = _generator.Plan;
            Vector3 local = _generator.transform.InverseTransformPoint(position);
            float tileSize = _generator.Rules.TileSize;
            var tile = new Vector2Int(Mathf.FloorToInt(local.x / tileSize), Mathf.FloorToInt(local.z / tileSize));
            if (!plan.InTiles(tile))
                return null;

            Zone zone = plan.ZoneOfTile(tile);
            return zone.Used ? zone : null;
        }
    }
}
