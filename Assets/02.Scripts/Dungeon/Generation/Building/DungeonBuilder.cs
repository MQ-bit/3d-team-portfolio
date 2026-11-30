using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Generation
{
    /// <summary>
    /// 생성 9~10단계: 타일 격자를 보고 KayKit 에셋을 놓는다. 벽 모양·단상 블록·난간은 이웃 타일을 보고 고른다.
    /// 충돌체는 BoxCollider(메시 경계)와 직접 만든 상자(바닥·받침·경사로)를 쓰고, NavMesh도 이 충돌체로 굽는다.
    /// </summary>
    public sealed class DungeonBuilder
    {
        private const float TorchHeight = 2.6f;
        private const float WallHalfThickness = 0.5f;
        // 화로를 벽면에서 띄우는 거리 (화로 받침이 벽에 묻히지 않을 만큼)
        private const float BrazierWallGap = 0.5f;
        // 회복 제단 둘레로 비워 둘 칸 수 (2 = 5×5칸, 가로세로 20m). 회복 원(반지름 약 7m)이 들어가는 크기
        private const int AltarClearReach = 2;
        // 탈출문 자리를 고를 때 북쪽 벽(카메라를 마주 봄)에 더하고 남쪽 벽에서 빼는 점수 (m 단위)
        private const float EscapeNorthBonus = 8f;
        // 통·상자 배치 여유값 (m): 벽·모서리 기둥과의 틈, 무더기 안 소품 사이 틈
        private const float PropWallGap = 0.08f;
        private const float PropGap = 0.08f;
        // 통·상자 바닥 한 변의 반 (m): 작은 것 1m, 큰 것 1.8m에 살짝 돌린 여유를 더한 값
        private const float SmallPropHalf = 0.55f;
        private const float LargePropHalf = 0.95f;
        // 벽에 맞춘 방향에서 무작위로 돌리는 폭 (도)
        private const float PropYawJitter = 12f;

        private readonly MapPlan _plan;
        private readonly MapRules _rules;
        private readonly DungeonKit _kit;
        private readonly System.Random _rng;
        private readonly Transform _root;
        private readonly Dictionary<string, Transform> _groups = new Dictionary<string, Transform>();
        // 꼭짓점마다 걸친 벽: (가로 수, 세로 수, 가장 낮은 높이)
        private readonly Dictionary<Vector2Int, (int h, int v, int level)> _corners = new Dictionary<Vector2Int, (int, int, int)>();
        private readonly Dictionary<Opening, (BlockedWallSlot slot, Vector3 sum, int count)> _slots = new Dictionary<Opening, (BlockedWallSlot, Vector3, int)>();
        private int _torchCounter;
        // 지금까지 놓은 불빛 위치 (횃불·화로). 화로는 여기서 LightSpacing 이상 떨어진 곳에만 놓는다
        private readonly List<Vector3> _lights = new List<Vector3>();
        // 바닥에 세운 화로 위치. 함정은 화로가 있는 칸을 피한다
        private readonly List<Vector3> _braziers = new List<Vector3>();
        // 통·상자 무더기를 놓은 칸. 함정은 이 칸을 피한다
        private readonly HashSet<Vector2Int> _propTiles = new HashSet<Vector2Int>();
        // 회복 제단을 놓은 넓은 방. 습격 방은 이 방을 피한다
        private readonly HashSet<List<Zone>> _altarHalls = new HashSet<List<Zone>>();
        // 탈출문을 낼 바깥벽 (탈출 구역 칸, 바깥 방향). 못 찾으면 탈출구를 구역 가운데에 둔다
        private bool _hasEscapeWall;
        private Vector2Int _escapeTile;
        private Dir _escapeDir;

        public readonly List<Transform> Jails = new List<Transform>();
        public readonly List<BlockedWallSlot> BlockedWalls = new List<BlockedWallSlot>();
        public Transform StartPoint { get; private set; }
        public Transform Escape { get; private set; }

        public DungeonBuilder(MapPlan plan, MapRules rules, DungeonKit kit, Transform root)
        {
            _plan = plan;
            _rules = rules;
            _kit = kit;
            _root = root;
            _rng = new System.Random(plan.Seed);
        }

        private float T => _rules.TileSize;
        private float H => _rules.LevelHeight;

        public void Build()
        {
            FindEscapeWall();
            ClearPillarsAroundEscapeDoor();
            for (int x = 0; x < _plan.TilesX; x++)
            {
                for (int y = 0; y < _plan.TilesY; y++)
                {
                    var tile = new Vector2Int(x, y);
                    Tile t = _plan.Tiles[x, y];
                    if (!t.Walkable)
                    {
                        continue;
                    }

                    BuildSurface(tile, t);
                    BuildFoundation(tile, t);
                    BuildProp(tile, t);
                    foreach (Dir dir in Dirs.All)
                    {
                        BuildEdge(tile, t, dir);
                    }
                }
            }

            BuildCornerPillars();
            PlaceGimmicks();
            PlaceBraziers();
            // 통·상자·함정보다 먼저 놓는다: 제단 둘레(3×3칸)는 그쪽에서 비운다. 난수를 따로 써서 기존 시드의 배치를 바꾸지 않는다
            PlaceAltars();
            // 제단 다음, 기둥·통·상자·함정보다 먼저: 상자 둘레는 그쪽에서 비운다. 난수를 따로 쓴다 (11/29)
            PlaceChests();
            // 제단 다음, 통·상자·함정·습격 방보다 먼저: 기둥 칸은 그쪽에서 피한다. 난수를 따로 써서 기존 시드의 배치를 바꾸지 않는다
            PlaceHallPillars();
            // 화로 다음에 놓는다: 화로가 놓인 칸은 피한다. 난수를 따로 써서 기존 시드의 함정 배치는 바꾸지 않는다
            PlaceBreakables();
            // 화로·통·상자 다음에 놓는다: 그 칸은 피하고, 기존 시드의 화로 배치도 그대로 둔다
            PlaceTraps();
            // 통·상자 다음에 놓는다: 적 등장 자리는 그 칸을 피한다. 난수를 따로 써서 기존 시드의 배치를 바꾸지 않는다
            PlaceRaidRooms();
            AssignLayers();
        }

        // 바닥·계단·받침은 Ground, 나머지(벽·기둥·소품·감옥)는 Environment. 프리팹에서 이미 정한 레이어(감옥 상호작용 범위 등)와
        // 용도 없는 트리거(탈출 구역)는 그대로 둔다
        private void AssignLayers()
        {
            foreach (KeyValuePair<string, Transform> group in _groups)
            {
                bool walkable = group.Key == "Floors" || group.Key == "Stairs" || group.Key == "Foundations";
                int layer = walkable ? GameLayers.Ground : GameLayers.Environment;
                foreach (Collider collider in group.Value.GetComponentsInChildren<Collider>(true))
                {
                    if (!collider.isTrigger && collider.gameObject.layer == 0)
                    {
                        collider.gameObject.layer = layer;
                    }
                }

                // 보이는 바닥 메시는 콜라이더와 따로라 렌더링 레이어를 따로 붙인다 (바닥 데칼은 이 표면에만 그려진다)
                if (walkable)
                {
                    foreach (Renderer meshRenderer in group.Value.GetComponentsInChildren<Renderer>(true))
                    {
                        meshRenderer.renderingLayerMask |= GameLayers.GroundRenderingLayerMask;
                    }
                }
            }
        }

        public Vector3 TileCenter(Vector2Int tile, int level) => new Vector3((tile.x + 0.5f) * T, level * H, (tile.y + 0.5f) * T);

        private void BuildSurface(Vector2Int tile, Tile t)
        {
            Vector3 center = TileCenter(tile, t.Level);
            if (t.Kind == TileKind.Stairs)
            {
                BuildStairs(tile, t, center);
                return;
            }

            int variant = _kit.FloorWeights != null && _kit.FloorWeights.Length == _kit.Floors.Length
                ? LayoutPlanner.PickWeighted(_kit.FloorWeights, _rng)
                : 0;
            Place(_kit.Floors[variant], "Floors", center, _rng.Next(4) * 90f, collider: false);
            // 바닥은 변형마다 메시 높이가 달라서(돌무더기 0.54m 등) 같은 높이의 얇은 판으로 통일한다.
            // 윗면을 정확히 높이 단(L×H)에 맞춘다: 경사로 끝과 높이가 같아야 이음새에 턱이 생기지 않는다 (5cm 턱에도 캐릭터가 막힌다)
            AddBox("Floors", "FloorCollider", center + Vector3.down * 0.1f, Quaternion.identity, new Vector3(T, 0.2f, T));
        }

        // 계단 기준점은 위쪽 끝. 오르는 쪽 가장자리에 두고 +Z가 내려가는 쪽을 보게 한다.
        // 타일마다 난간 없는 2m 조각 둘을 놓고, 옆 타일이 같은 계단이 아닐 때만 그쪽 끝에 난간을 단다 (넓은 계단이 한 덩어리로 보이게).
        private void BuildStairs(Vector2Int tile, Tile t, Vector3 center)
        {
            Dir down = t.StairsDir.Opposite();
            var posX = (Dir)(((int)down + 1) % 4);
            Vector3 top = center + t.StairsDir.World() * (T * 0.5f);
            var scale = new Vector3(T / 4f, H / 4f, T / 4f);
            float quarter = T * 0.25f;

            foreach (float side in new[] { -1f, 1f })
            {
                Scale(Place(_kit.StairsCenter, "Stairs", top + posX.World() * (side * quarter), down.Yaw(), collider: false), scale);
            }

            // 계단 메시 대신 매끈한 경사로 충돌체를 쓴다 (계단 턱에 걸리지 않고, NavMesh도 이걸로 굽는다)
            Vector3 slope = t.StairsDir.World() * T + Vector3.up * H;
            var rotation = Quaternion.LookRotation(slope, Vector3.up);
            Vector3 middle = center + Vector3.up * (H * 0.5f);
            AddBox("Stairs", "Ramp", middle - rotation * Vector3.up * 0.1f, rotation, new Vector3(T, 0.2f, slope.magnitude));

            if (!SameStairs(tile + posX.Offset(), t))
            {
                Scale(Place(_kit.StairsRailPosX, "Stairs", top, down.Yaw(), collider: false), scale);
                AddRail(middle, rotation, posX, slope.magnitude);
            }

            if (!SameStairs(tile - posX.Offset(), t))
            {
                Scale(Place(_kit.StairsRailNegX, "Stairs", top, down.Yaw(), collider: false), scale);
                AddRail(middle, rotation, posX.Opposite(), slope.magnitude);
            }
        }

        // 계단 옆 난간 충돌체: 옆으로 떨어지거나 옆에서 계단 중간으로 올라타지 못하게 한다
        private void AddRail(Vector3 middle, Quaternion rotation, Dir side, float length)
        {
            Vector3 position = middle + side.World() * (T * 0.5f - 0.15f) + rotation * Vector3.up * 0.6f;
            // 난간은 계단 그룹에 있지만 세워진 벽이라 Environment로 둔다
            AddBox("Stairs", "Rail", position, rotation, new Vector3(0.3f, 1.2f, length)).layer = GameLayers.Environment;
        }

        private GameObject AddBox(string group, string name, Vector3 localPosition, Quaternion localRotation, Vector3 size)
        {
            Transform box = new GameObject(name).transform;
            box.SetParent(Group(group), false);
            box.localPosition = localPosition;
            box.localRotation = localRotation;
            box.gameObject.AddComponent<BoxCollider>().size = size;
            return box.gameObject;
        }

        private bool SameStairs(Vector2Int tile, Tile stairs)
        {
            if (!_plan.InTiles(tile))
            {
                return false;
            }

            Tile other = _plan.Tiles[tile.x, tile.y];
            return other.Kind == TileKind.Stairs && other.StairsDir == stairs.StairsDir && other.Level == stairs.Level;
        }

        private static void Scale(GameObject instance, Vector3 scale)
        {
            if (instance != null)
            {
                instance.transform.localScale = scale;
            }
        }

        // 높이가 1단 이상인 타일 아래를 단상 블록으로 채운다. 드러나는 면에만 블록을 놓는다 (안 보이는 블록은 생략).
        private void BuildFoundation(Vector2Int tile, Tile t)
        {
            if (t.Level > 0)
            {
                // 단상 블록 메시는 가장자리가 0.1m 튀어나와 있어 그대로 충돌체로 쓰면 계단 끝을 막는다.
                // 블록은 보이기만 하고, 충돌은 타일 크기에 딱 맞는 받침 상자 하나로 한다.
                float height = t.Level * H;
                AddBox("Foundations", "FoundationCollider", TileCenter(tile, 0) + Vector3.up * (height * 0.5f), Quaternion.identity, new Vector3(T, height, T));
            }

            for (int layer = 1; layer <= t.Level; layer++)
            {
                bool[] exposed = new bool[4];
                foreach (Dir dir in Dirs.All)
                {
                    Vector2Int next = tile + dir.Offset();
                    exposed[(int)dir] = !_plan.InTiles(next) || !_plan.Tiles[next.x, next.y].Walkable || _plan.Tiles[next.x, next.y].Level < layer;
                }

                float baseY = (layer - 1) * H;
                Vector3 center = TileCenter(tile, 0) + Vector3.up * baseY;
                float q = T * 0.25f;
                PlaceFoundationBlock(center + new Vector3(q, 0f, q), exposed[(int)Dir.N], exposed[(int)Dir.E], Dir.N, Dir.E);
                PlaceFoundationBlock(center + new Vector3(q, 0f, -q), exposed[(int)Dir.E], exposed[(int)Dir.S], Dir.E, Dir.S);
                PlaceFoundationBlock(center + new Vector3(-q, 0f, -q), exposed[(int)Dir.S], exposed[(int)Dir.W], Dir.S, Dir.W);
                PlaceFoundationBlock(center + new Vector3(-q, 0f, q), exposed[(int)Dir.W], exposed[(int)Dir.N], Dir.W, Dir.N);
            }
        }

        // 2×2m 블록 하나. first·second는 이 블록이 타일 바깥으로 맞닿은 두 면(시계 방향 순)이다.
        private void PlaceFoundationBlock(Vector3 position, bool firstExposed, bool secondExposed, Dir first, Dir second)
        {
            if (firstExposed && secondExposed)
            {
                // 모서리 블록은 +Z(N)·+X(E)가 드러난다. 시계 방향 첫 면을 N에 맞춘다.
                Place(_kit.FoundationCorner, "Foundations", position, first.Yaw(), collider: false);
            }
            else if (firstExposed || secondExposed)
            {
                Place(_kit.FoundationFront, "Foundations", position, (firstExposed ? first : second).Yaw(), collider: false);
            }
        }

        private void BuildProp(Vector2Int tile, Tile t)
        {
            Vector3 center = TileCenter(tile, t.Level);
            switch (t.Prop)
            {
                case Prop.Pillar:
                    Fadeable(PlacePillar(center));
                    break;
                case Prop.Barrier:
                    Place(_kit.Barrier, "Props", center, t.PropDir.Yaw());
                    break;
                case Prop.Rubble:
                    var yaw = Quaternion.Euler(0f, t.PropDir.Yaw(), 0f);
                    Fadeable(Place(_kit.Rubble, "Props", center + yaw * new Vector3(T * 0.5f, 0f, 0f), t.PropDir.Yaw()));
                    break;
                case Prop.Start:
                    StartPoint = Marker("Start", center);
                    break;
                case Prop.Jail:
                    PlaceJail(tile, t, center);
                    break;
                case Prop.Escape:
                    // 바깥벽 탈출문을 찾았으면 그쪽에서 놓는다 (BuildEscapeDoor). 못 찾으면 예전처럼 구역 가운데
                    if (_hasEscapeWall)
                    {
                        break;
                    }

                    Escape = Marker("Escape", center);
                    if (_kit.EscapeMarker != null)
                    {
                        Object.Instantiate(_kit.EscapeMarker, Escape, false);
                    }

                    break;
            }
        }

        // 감옥 표시는 문 방향으로 돌려 두고, 감옥 프리팹(문이 로컬 +X)을 그 아래에 놓는다.
        // NavMesh를 굽기 전에 놓아야 감옥 벽이 길 계산에 들어간다 (창살은 프리팹 쪽에서 굽기에서 뺀다)
        private void PlaceJail(Vector2Int tile, Tile t, Vector3 center)
        {
            Transform marker = Marker($"Jail_{Jails.Count + 1}", center);
            marker.localRotation = Quaternion.Euler(0f, GateDir(tile, t).Yaw() - 90f, 0f);
            Jails.Add(marker);

            if (_kit.Jail == null)
            {
                Debug.LogWarning("[DungeonBuilder] DungeonKit에 감옥 프리팹이 없어 감옥 자리에 표시만 남깁니다. 동료가 나오지 않습니다.");
                return;
            }

            Object.Instantiate(_kit.Jail, marker, false);
        }

        // 감옥 문은 같은 높이로 걸어 나갈 수 있는 이웃 칸 중, 플레이어가 들어오는 쪽(메인 길의 앞 구역)에 가장 가까운 방향으로 낸다
        private Dir GateDir(Vector2Int tile, Tile t)
        {
            Zone zone = _plan.ZoneOfTile(tile);
            Vector3 toward = Vector3.back;
            if (zone.MainIndex > 0)
            {
                Zone previous = _plan.MainPath[zone.MainIndex - 1];
                float zoneSize = _rules.ZoneTiles * T;
                var previousCenter = new Vector3((previous.Cell.x + 0.5f) * zoneSize, 0f, (previous.Cell.y + 0.5f) * zoneSize);
                Vector3 here = TileCenter(tile, t.Level);
                toward = new Vector3(previousCenter.x - here.x, 0f, previousCenter.z - here.z).normalized;
            }

            Dir best = Dir.S;
            float bestScore = float.MinValue;
            foreach (Dir dir in Dirs.All)
            {
                Vector2Int next = tile + dir.Offset();
                bool open = _plan.InTiles(next) && _plan.Tiles[next.x, next.y].Walkable && _plan.Tiles[next.x, next.y].Level == t.Level;
                float score = Vector3.Dot(dir.World(), toward) + (open ? 10f : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = dir;
                }
            }

            return best;
        }

        private void BuildEdge(Vector2Int tile, Tile t, Dir dir)
        {
            if (_hasEscapeWall && tile == _escapeTile && dir == _escapeDir)
            {
                BuildEscapeDoor(tile, dir, t.Level);
                return;
            }

            Vector2Int next = tile + dir.Offset();
            bool neighborWalkable = _plan.InTiles(next) && _plan.Tiles[next.x, next.y].Walkable;
            bool open = _plan.IsOpenEdge(tile, dir);

            // 걸을 수 있는 두 타일 사이 경계는 북·동쪽에서 한 번만 처리한다
            if (neighborWalkable && (dir == Dir.S || dir == Dir.W))
            {
                return;
            }

            Tile n = neighborWalkable ? _plan.Tiles[next.x, next.y] : default;

            if (!neighborWalkable || !open)
            {
                int level = neighborWalkable ? Mathf.Min(t.Level, n.Level) : t.Level;
                // 횃불은 안쪽 면이 카메라를 향하는 북·동쪽 바깥벽에만 단다
                bool torchSide = !neighborWalkable && (dir == Dir.N || dir == Dir.E);
                PlaceWall(tile, dir, level, torchSide);

                // 11/27: 높이가 두 단 이상 차이 나면 낮은 쪽 벽 꼭대기가 높은 쪽 바닥과 같아져 위에서 떨어질 수 있었다 (시드 44693).
                // 높은 쪽 바닥 높이에도 벽을 하나 더 세운다
                int high = neighborWalkable ? Mathf.Max(t.Level, n.Level) : level;
                if (high - level >= 2)
                {
                    PlaceWall(tile, dir, high, false);
                }

                return;
            }

            Opening opening = _plan.ZoneOfTile(tile) != _plan.ZoneOfTile(next) ? _plan.ZoneOfTile(tile).Openings[(int)dir] : null;
            if (opening != null && opening.Gimmick)
            {
                AddToBlockedWallSlot(opening, tile, dir, t.Level);
                return;
            }

            // 같은 구역 안 높이가 다른데 계단으로 이어지지 않은 면: 높은 쪽 가장자리에 난간
            if (t.Level != n.Level && t.Kind != TileKind.Stairs && n.Kind != TileKind.Stairs && !_plan.CanWalk(tile, dir))
            {
                bool tileHigher = t.Level > n.Level;
                Vector2Int high = tileHigher ? tile : next;
                Dir toward = tileHigher ? dir : dir.Opposite();
                Place(_kit.Railing, "Railings", EdgePosition(high, toward, Mathf.Max(t.Level, n.Level)) - toward.World() * 0.3f, toward.Yaw());
            }
        }

        // 벽은 모두 같은 높이. 카메라와 플레이어 사이에서 가리는 벽은 OcclusionFader가 반투명하게 만든다.
        private void PlaceWall(Vector2Int tile, Dir dir, int level, bool torchSide)
        {
            Fadeable(Place(_kit.Wall, "Walls", EdgePosition(tile, dir, level), (dir.Yaw() + 180f) % 360f));
            RecordCorners(tile, dir, level);

            if (torchSide && ++_torchCounter % _rules.TorchEveryWalls == 0)
            {
                Vector3 face = TileCenter(tile, level) + dir.World() * (T * 0.5f - WallHalfThickness) + Vector3.up * TorchHeight;
                Place(_kit.Torch, "Torches", face, dir.Opposite().Yaw(), collider: false);
                _lights.Add(face);
            }
        }

        /// <summary>
        /// 막힌 벽 기믹(JH27) 자리. 지금은 길을 비워 두고 자리만 표시한다.
        /// 열린 면 하나에 슬롯 하나를 두고, 열린 면에 걸친 타일들의 가장자리 가운데에 놓는다.
        /// DungeonKit.GimmickWall에 기믹 프리팹을 넣으면 그 자리에 그대로 생성된다.
        /// </summary>
        private void AddToBlockedWallSlot(Opening opening, Vector2Int tile, Dir dir, int level)
        {
            Vector3 edge = EdgePosition(tile, dir, level);
            // 경계는 북·동쪽에서만 처리하므로, 막힌 벽 구역 쪽에서 본 방향이 아니면 뒤집어 진행 방향을 맞춘다
            Dir forward = _plan.ZoneOfTile(tile).Role == ZoneRole.BlockedWall ? dir : dir.Opposite();
            if (!_slots.TryGetValue(opening, out (BlockedWallSlot slot, Vector3 sum, int count) entry))
            {
                BlockedWallSlot slot = new GameObject($"BlockedWall_{BlockedWalls.Count + 1}").AddComponent<BlockedWallSlot>();
                slot.transform.SetParent(Group("Gimmicks"), false);
                slot.Init(forward, opening.Width, T);
                BlockedWalls.Add(slot);
                entry = (slot, Vector3.zero, 0);
            }

            entry.sum += edge;
            entry.count++;
            entry.slot.transform.localPosition = entry.sum / entry.count;
            entry.slot.transform.localRotation = Quaternion.Euler(0f, forward.Yaw(), 0f);
            _slots[opening] = entry;
        }

        /// <summary>
        /// 탈출문을 낼 바깥벽을 고른다: 탈출 구역의 빈 바닥 칸 중 바깥쪽이 막힌(맵 밖 또는 단단한 칸) 면.
        /// 문 오른쪽(레버 자리) 칸도 같은 높이 바닥이어야 한다. 입구(이전 메인 구역)에서 먼 면을 고르고,
        /// 카메라를 마주 보는 북쪽 벽을 우선한다. 같은 시드면 같은 자리를 고른다 (난수를 쓰지 않는다).
        /// </summary>
        private void FindEscapeWall()
        {
            Zone escape = null;
            foreach (Zone zone in _plan.MainPath)
            {
                if (zone.Role == ZoneRole.Escape)
                {
                    escape = zone;
                }
            }

            int index = escape != null ? escape.MainIndex : -1;
            if (index <= 0)
            {
                return;
            }

            float zoneSize = _plan.ZoneTiles * T;
            Zone previous = _plan.MainPath[index - 1];
            var entrance = new Vector3((previous.Cell.x + 0.5f) * zoneSize, 0f, (previous.Cell.y + 0.5f) * zoneSize);
            float bestScore = float.NegativeInfinity;
            int startX = escape.Cell.x * _plan.ZoneTiles;
            int startY = escape.Cell.y * _plan.ZoneTiles;
            for (int x = startX; x < startX + _plan.ZoneTiles; x++)
            {
                for (int y = startY; y < startY + _plan.ZoneTiles; y++)
                {
                    var tile = new Vector2Int(x, y);
                    Tile t = _plan.Tiles[x, y];
                    if (t.Kind != TileKind.Floor || (t.Prop != Prop.None && t.Prop != Prop.Escape))
                    {
                        continue;
                    }

                    foreach (Dir dir in Dirs.All)
                    {
                        Vector2Int outside = tile + dir.Offset();
                        Vector2Int right = tile + ((Dir)(((int)dir + 1) % 4)).Offset();
                        if ((_plan.InTiles(outside) && _plan.Tiles[outside.x, outside.y].Walkable) || !IsFloorAt(right, t.Level))
                        {
                            continue;
                        }

                        Vector3 edge = EdgePosition(tile, dir, 0);
                        edge.y = 0f;
                        float score = Vector3.Distance(edge, entrance) + (dir == Dir.N ? EscapeNorthBonus : dir == Dir.S ? -EscapeNorthBonus : 0f);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            _escapeTile = tile;
                            _escapeDir = dir;
                            _hasEscapeWall = true;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 탈출문 칸·레버 칸과 맞닿은 칸(대각선 포함)의 기둥 소품을 뺀다.
        /// 데이터에서 기둥은 칸 가운데만 막아 돌아갈 수 있다고 보지만, 문틀·레버·벽 모서리 기둥과 붙으면 실제로는 틈이 막혀
        /// 탈출문까지 NavMesh 길이 끊긴다. 문을 고른 뒤 데이터에서도 지워 검사·배치가 같은 상태를 본다.
        /// </summary>
        private void ClearPillarsAroundEscapeDoor()
        {
            if (!_hasEscapeWall)
            {
                return;
            }

            Vector2Int lever = _escapeTile + ((Dir)(((int)_escapeDir + 1) % 4)).Offset();
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    var offset = new Vector2Int(dx, dy);
                    ClearPillar(_escapeTile + offset);
                    ClearPillar(lever + offset);
                }
            }
        }

        private void ClearPillar(Vector2Int tile)
        {
            if (_plan.InTiles(tile) && _plan.Tiles[tile.x, tile.y].Prop == Prop.Pillar)
            {
                _plan.Tiles[tile.x, tile.y].Prop = Prop.None;
            }
        }

        // 탈출문 칸과 그 양옆 칸 (문 앞·레버 자리는 비워 둔다)
        private bool NearEscapeDoor(Vector2Int tile) =>
            _hasEscapeWall && (tile == _escapeTile || (tile - _escapeTile).sqrMagnitude == 1 && Vector2.Dot(tile - _escapeTile, _escapeDir.Offset()) == 0f);

        private bool IsFloorAt(Vector2Int tile, int level) =>
            _plan.InTiles(tile) && _plan.Tiles[tile.x, tile.y].Kind == TileKind.Floor && _plan.Tiles[tile.x, tile.y].Level == level;

        // 벽 대신 탈출구(문틀·레버, 로컬 +Z가 바깥)를 세우고, 문 바깥에 나가는 바닥 한 칸을 깐다
        private void BuildEscapeDoor(Vector2Int tile, Dir dir, int level)
        {
            RecordCorners(tile, dir, level);
            Escape = Marker("Escape", EdgePosition(tile, dir, level));
            Escape.localRotation = Quaternion.Euler(0f, dir.Yaw(), 0f);
            if (_kit.EscapeMarker != null)
            {
                Object.Instantiate(_kit.EscapeMarker, Escape, false);
            }

            Vector3 outside = TileCenter(tile + dir.Offset(), level);
            Place(_kit.Floors[0], "Floors", outside, dir.Yaw(), collider: false);
            GameObject outsideFloor = AddBox("Floors", "FloorCollider", outside + Vector3.down * 0.1f, Quaternion.identity, new Vector3(T, 0.2f, T));
            // 문 밖 칸은 플레이어만 간다 (11/26): NavMesh에서 빼서 적·동료가 길을 잡지 않게 한다. 바닥 충돌체는 플레이어가 밟도록 남긴다
            outsideFloor.AddComponent<Unity.AI.Navigation.NavMeshModifier>().ignoreFromBuild = true;

            // 11/27: 문 밖 칸 세 면(앞·양옆)에 보이지 않는 벽을 세운다. 벽이 없어 맵 밖으로 걸어 나가 떨어질 수 있었다
            Vector3 forward = dir.World();
            var side = Vector3.Cross(Vector3.up, forward);
            Vector3 up = Vector3.up * (EscapeBoundHeight * 0.5f);
            AddEscapeBound(outside + forward * (T * 0.5f) + up, Quaternion.LookRotation(forward));
            AddEscapeBound(outside + side * (T * 0.5f) + up, Quaternion.LookRotation(side));
            AddEscapeBound(outside - side * (T * 0.5f) + up, Quaternion.LookRotation(side));
        }

        // 문 밖 칸을 막는 보이지 않는 벽 높이·두께 (판정 여유값, m)
        private const float EscapeBoundHeight = 4f;
        private const float EscapeBoundThickness = 0.4f;

        private void AddEscapeBound(Vector3 position, Quaternion rotation)
        {
            GameObject bound = AddBox("EscapeBounds", "EscapeBound", position, rotation, new Vector3(T + EscapeBoundThickness, EscapeBoundHeight, EscapeBoundThickness));
            bound.layer = GameLayers.Environment;
            bound.AddComponent<Unity.AI.Navigation.NavMeshModifier>().ignoreFromBuild = true;
        }

        private void PlaceGimmicks()
        {
            if (_kit.GimmickWall == null)
            {
                return;
            }

            foreach (BlockedWallSlot slot in BlockedWalls)
            {
                // 기믹 프리팹은 충돌체·상호작용을 스스로 갖고 있으므로 충돌체를 붙이지 않는다
                Object.Instantiate(_kit.GimmickWall, slot.transform, false);
            }
        }

        /// <summary>
        /// 가시 함정을 빈 바닥 칸 가운데에 놓는다.
        /// 시작·감옥·탈출 구역은 비운다. 함정끼리는 MapRules 간격만큼 떨어뜨린다.
        /// </summary>
        private void PlaceTraps()
        {
            if (_kit.SpikeTrap == null || _rules.SpikeTrapSpacing <= 0f)
            {
                return;
            }

            var floorSpots = new List<Vector2Int>();
            for (int x = 0; x < _plan.TilesX; x++)
            {
                for (int y = 0; y < _plan.TilesY; y++)
                {
                    var tile = new Vector2Int(x, y);
                    Tile t = _plan.Tiles[x, y];
                    ZoneRole role = _plan.ZoneOfTile(tile).Role;
                    if (t.Kind != TileKind.Floor || t.Prop != Prop.None || _propTiles.Contains(tile) ||
                        role == ZoneRole.Start || role == ZoneRole.Jail || role == ZoneRole.Escape)
                    {
                        continue;
                    }

                    floorSpots.Add(tile);
                }
            }

            Shuffle(floorSpots);
            var spikes = new List<Vector3>();
            float spacingSqr = _rules.SpikeTrapSpacing * _rules.SpikeTrapSpacing;
            foreach (Vector2Int tile in floorSpots)
            {
                Vector3 position = TileCenter(tile, _plan.Tiles[tile.x, tile.y].Level);
                // 화로와 같은 칸(칸 가운데에서 3m 안)은 피한다: (0.75T)² = T² × 0.5625
                if (IsNear(spikes, position, spacingSqr) || IsNear(_braziers, position, T * T * 0.5625f))
                {
                    continue;
                }

                Place(_kit.SpikeTrap, "Traps", position, _rng.Next(4) * 90f, collider: false);
                spikes.Add(position);
            }
        }

        // 시드 기반으로 섞어서 같은 시드면 같은 자리에 놓인다
        private void Shuffle<TItem>(List<TItem> items) => Shuffle(items, _rng);

        private static void Shuffle<TItem>(List<TItem> items, System.Random rng)
        {
            for (int i = items.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (items[i], items[j]) = (items[j], items[i]);
            }
        }

        /// <summary>
        /// 부서지는 통·상자 무더기를 구역마다 MapRules.PropClustersPerZone개씩 벽가에 놓는다 (HJ22).
        /// 길을 막지 않게 한다: 벽에 붙이고, 한 칸에 한 무더기만 놓고, 맞은편도 벽인 좁은 칸에는 작은 것만 벽을 따라 한 줄로 놓는다.
        /// 구역 사이 입구 칸, 계단·감옥·시작 지점 옆 칸, 탈출문 앞, 화로가 선 칸은 비운다. 함정은 무더기를 놓은 칸을 피한다.
        /// 다른 배치와 따로 만든 난수를 써서 같은 시드의 화로·함정 자리를 바꾸지 않는다.
        /// 길찾기: 통·상자는 NavMesh 굽기에서 빠지고 NavMeshObstacle로 서 있는 동안만 길을 막는다 (BreakableProp).
        /// </summary>
        private void PlaceBreakables()
        {
            if (_kit.SmallBreakables == null || _kit.SmallBreakables.Length == 0)
            {
                return;
            }

            var rng = new System.Random(unchecked(_plan.Seed * 31 + 7));
            var clusters = new List<Vector3>();
            var candidates = new List<(Vector2Int tile, Dir wall)>();
            float spacingSqr = _rules.PropClusterSpacing * _rules.PropClusterSpacing;
            Vector2Int range = _rules.PropClustersPerZone;

            foreach (Zone zone in _plan.Zones)
            {
                if (!zone.Used)
                {
                    continue;
                }

                candidates.Clear();
                int startX = zone.Cell.x * _plan.ZoneTiles;
                int startY = zone.Cell.y * _plan.ZoneTiles;
                for (int x = startX; x < startX + _plan.ZoneTiles; x++)
                {
                    for (int y = startY; y < startY + _plan.ZoneTiles; y++)
                    {
                        var tile = new Vector2Int(x, y);
                        if (!CanHoldProps(tile))
                        {
                            continue;
                        }

                        foreach (Dir dir in Dirs.All)
                        {
                            if (IsWall(tile, dir))
                            {
                                candidates.Add((tile, dir));
                            }
                        }
                    }
                }

                Shuffle(candidates, rng);
                int target = rng.Next(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y) + 1);
                int placed = 0;
                foreach ((Vector2Int tile, Dir wall) in candidates)
                {
                    if (placed >= target)
                    {
                        break;
                    }

                    Vector3 face = TileCenter(tile, _plan.Tiles[tile.x, tile.y].Level) + wall.World() * (T * 0.5f - WallHalfThickness);
                    if (_propTiles.Contains(tile) || IsNear(clusters, face, spacingSqr))
                    {
                        continue;
                    }

                    PlaceCluster(tile, wall, rng);
                    clusters.Add(face);
                    _propTiles.Add(tile);
                    placed++;
                }
            }
        }

        // 통·상자를 놓아도 길목을 좁히지 않는 빈 바닥 칸인지
        private bool CanHoldProps(Vector2Int tile)
        {
            Tile t = _plan.Tiles[tile.x, tile.y];
            // 화로와 같은 칸(칸 가운데에서 3m 안)은 피한다: (0.75T)² = T² × 0.5625
            if (t.Kind != TileKind.Floor || t.Prop != Prop.None || NearEscapeDoor(tile)
                || IsNear(_braziers, TileCenter(tile, t.Level), T * T * 0.5625f))
            {
                return false;
            }

            Zone zone = _plan.ZoneOfTile(tile);
            foreach (Dir dir in Dirs.All)
            {
                Vector2Int next = tile + dir.Offset();
                if (!_plan.InTiles(next))
                {
                    continue;
                }

                Tile n = _plan.Tiles[next.x, next.y];
                // 계단을 오르내리는 길목, 감옥 문 앞, 시작 지점 옆은 비운다
                if (n.Kind == TileKind.Stairs || n.Prop == Prop.Jail || n.Prop == Prop.Start)
                {
                    return false;
                }

                // 구역 사이 입구 칸은 비운다 (입구 폭이 좁아지지 않게, 막힌 벽 기믹 앞 포함)
                if (n.Walkable && _plan.ZoneOfTile(next) != zone && _plan.IsOpenEdge(tile, dir))
                {
                    return false;
                }
            }

            return true;
        }

        // 이 칸의 dir 쪽 경계에 벽이 서는지 (맵 밖, 막힌 칸, 구역 경계의 닫힌 면)
        private bool IsWall(Vector2Int tile, Dir dir)
        {
            Vector2Int next = tile + dir.Offset();
            bool neighborWalkable = _plan.InTiles(next) && _plan.Tiles[next.x, next.y].Walkable;
            return !neighborWalkable || !_plan.IsOpenEdge(tile, dir);
        }

        /// <summary>
        /// 통·상자 무더기 하나. wall 쪽 벽 안쪽 면에 붙여, 벽을 따라 한쪽 끝(옆도 벽이면 그 구석)부터 채운다.
        /// 좁은 칸: 작은 것 1~2개를 벽 따라 한 줄. 넓은 칸: 거기에 앞줄 하나를 더하거나, 구석에 큰 것과 작은 것 하나.
        /// 무더기 깊이는 벽에서 최대 2m라 칸(벽 안쪽 3.5m)에 지나갈 폭이 남는다.
        /// </summary>
        private void PlaceCluster(Vector2Int tile, Dir wall, System.Random rng)
        {
            Tile t = _plan.Tiles[tile.x, tile.y];
            Vector3 center = TileCenter(tile, t.Level);
            float faceDistance = T * 0.5f - WallHalfThickness;

            // 벽을 따라 채워 나갈 끝: 옆이 벽인 쪽(구석)을 먼저 고른다
            var side = (Dir)(((int)wall + (rng.Next(2) == 0 ? 1 : 3)) % 4);
            if (!IsWall(tile, side) && IsWall(tile, side.Opposite()))
            {
                side = side.Opposite();
            }

            bool roomy = !IsWall(tile, wall.Opposite());
            bool hasLarge = roomy && _kit.LargeBreakables != null && _kit.LargeBreakables.Length > 0;
            int pattern = rng.Next(roomy ? (hasLarge ? 4 : 3) : 2);

            // 벽 따라 한 줄 (구석부터). 크기는 반 변 길이
            float[] wallRow;
            bool front;
            switch (pattern)
            {
                case 0: wallRow = new[] { SmallPropHalf }; front = false; break;
                case 1: wallRow = new[] { SmallPropHalf, SmallPropHalf }; front = false; break;
                case 2: wallRow = new[] { SmallPropHalf, SmallPropHalf }; front = true; break;
                default: wallRow = new[] { LargePropHalf, SmallPropHalf }; front = false; break;
            }

            float cursor = faceDistance - PropWallGap;
            float firstAlong = 0f;
            for (int i = 0; i < wallRow.Length; i++)
            {
                float half = wallRow[i];
                float along = cursor - half;
                cursor = along - half - PropGap;
                if (i == 0)
                {
                    firstAlong = along;
                }

                PlaceProp(center, wall, side, along, PropWallGap + half, half, rng);
            }

            if (front)
            {
                // 첫 번째(구석) 소품 바로 앞에 하나 더
                float depth = PropWallGap + wallRow[0] * 2f + PropGap + SmallPropHalf;
                PlaceProp(center, wall, side, firstAlong, depth, SmallPropHalf, rng);
            }
        }

        // 칸 가운데 기준: 벽을 따라 along(side 쪽 +), 벽 안쪽 면에서 fromWall만큼 떨어진 자리에 half 크기의 통·상자 하나
        private void PlaceProp(Vector3 center, Dir wall, Dir side, float along, float fromWall, float half, System.Random rng)
        {
            GameObject[] pool = half > SmallPropHalf ? _kit.LargeBreakables : _kit.SmallBreakables;
            GameObject prefab = pool[rng.Next(pool.Length)];
            float faceDistance = T * 0.5f - WallHalfThickness;
            Vector3 position = center + wall.World() * (faceDistance - fromWall) + side.World() * along;
            float yaw = wall.Opposite().Yaw() + (float)(rng.NextDouble() * 2.0 - 1.0) * PropYawJitter;
            // 통·상자 프리팹은 충돌체·레이어·NavMesh 처리를 스스로 갖고 있다
            Place(prefab, "Breakables", position, yaw, collider: false);
        }

        private static bool IsNear(List<Vector3> points, Vector3 position, float distanceSqr)
        {
            foreach (Vector3 point in points)
            {
                if ((point - position).sqrMagnitude < distanceSqr)
                {
                    return true;
                }
            }

            return false;
        }

        private static void Fadeable(GameObject instance)
        {
            if (instance != null)
            {
                instance.AddComponent<FadeableWall>();
            }
        }

        private Vector3 EdgePosition(Vector2Int tile, Dir dir, int level) => TileCenter(tile, level) + dir.World() * (T * 0.5f);

        private void RecordCorners(Vector2Int tile, Dir dir, int level)
        {
            Vector2Int a;
            Vector2Int b;
            switch (dir)
            {
                case Dir.N: a = new Vector2Int(tile.x, tile.y + 1); b = new Vector2Int(tile.x + 1, tile.y + 1); break;
                case Dir.S: a = new Vector2Int(tile.x, tile.y); b = new Vector2Int(tile.x + 1, tile.y); break;
                case Dir.E: a = new Vector2Int(tile.x + 1, tile.y); b = new Vector2Int(tile.x + 1, tile.y + 1); break;
                default: a = new Vector2Int(tile.x, tile.y); b = new Vector2Int(tile.x, tile.y + 1); break;
            }

            bool horizontal = dir.IsVertical();
            AddCorner(a, horizontal, level);
            AddCorner(b, horizontal, level);
        }

        private void AddCorner(Vector2Int vertex, bool horizontal, int level)
        {
            _corners.TryGetValue(vertex, out (int h, int v, int level) c);
            bool first = c.h + c.v == 0;
            _corners[vertex] = (
                c.h + (horizontal ? 1 : 0),
                c.v + (horizontal ? 0 : 1),
                first ? level : Mathf.Min(c.level, level));
        }

        // 벽이 꺾이는 꼭짓점과 끝나는 꼭짓점에 기둥을 세워 이음매를 가린다
        private void BuildCornerPillars()
        {
            foreach (KeyValuePair<Vector2Int, (int h, int v, int level)> corner in _corners)
            {
                (int h, int v, int level) = corner.Value;
                bool bend = h > 0 && v > 0;
                bool end = h + v == 1;
                if (!bend && !end)
                {
                    continue;
                }

                var position = new Vector3(corner.Key.x * T, level * H, corner.Key.y * T);
                Fadeable(Place(_kit.WallPillar, "Walls", position, 0f));
            }
        }

        private Transform Marker(string name, Vector3 position)
        {
            Transform marker = new GameObject(name).transform;
            marker.SetParent(Group("Markers"), false);
            marker.localPosition = position;
            return marker;
        }

        /// <summary>
        /// 횃불이 닿지 않는 어두운 곳을 화로로 채운다. 벽에 붙은 빈 바닥 칸을 무작위 순서로 보면서,
        /// 이미 놓인 불빛과 LightSpacing 이상 떨어진 칸에만 벽 쪽으로 붙여 세운다. 길 가운데는 막지 않는다.
        /// </summary>
        /// <summary>
        /// 회복 제단을 넓은 방에 놓는다 (11/25). 넓은 방을 메인 길 순서로 줄 세워 MapRules.AltarCount개를 고르게 고르고,
        /// 방마다 가운데에 가까우면서 둘레가 모두 같은 높이의 빈 바닥인 칸에 놓는다 (회복 원이 벽·계단에 걸리지 않게).
        /// 둘레는 5×5칸을 먼저 찾고, 없으면 3×3칸으로 줄인다. 그 둘레는 통·상자·함정이 들어오지 않게 비워 둔다.
        /// </summary>
        private void PlaceAltars()
        {
            if (_kit.HealingAltar == null || _rules.AltarCount <= 0 || _plan.Halls.Count == 0)
            {
                return;
            }

            // 주 경로에 걸친 넓은 방만 후보로 둔다 (잔가지에만 있는 방은 길 순서를 잴 수 없어 간격을 보장할 수 없다)
            var halls = new List<List<Zone>>();
            foreach (List<Zone> candidate in _plan.Halls)
            {
                if (FirstMainIndex(candidate) != int.MaxValue)
                {
                    halls.Add(candidate);
                }
            }

            if (halls.Count == 0)
            {
                return;
            }

            halls.Sort((a, b) => FirstMainIndex(a).CompareTo(FirstMainIndex(b)));
            int count = Mathf.Min(_rules.AltarCount, halls.Count);
            var chosen = new List<List<Zone>>();
            for (int i = 0; i < count; i++)
            {
                // 길 앞뒤 끝에 몰리지 않게 (i + 1) / (count + 1) 지점의 방을 고른다.
                // 그 방이 이미 고른 제단과 주 경로로 AltarMinMainGap구역보다 가까우면 앞뒤로 가장 가까운 먼 방으로 옮기고, 없으면 놓지 않는다
                int target = Mathf.Clamp(Mathf.RoundToInt((i + 1f) * halls.Count / (count + 1f) - 0.5f), 0, halls.Count - 1);
                List<Zone> hall = PickSpacedHall(halls, target, chosen);
                if (hall == null)
                {
                    continue;
                }

                chosen.Add(hall);
                int reach = AltarClearReach;
                bool found = TryFindAltarTile(hall, reach, out Vector2Int tile);
                if (!found)
                {
                    reach = 1;
                    found = TryFindAltarTile(hall, reach, out tile);
                }

                if (found)
                {
                    Place(_kit.HealingAltar, "Altars", TileCenter(tile, _plan.Tiles[tile.x, tile.y].Level), 0f, collider: false);
                    _altarHalls.Add(hall);
                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        for (int dy = -reach; dy <= reach; dy++)
                        {
                            _propTiles.Add(tile + new Vector2Int(dx, dy));
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 습격 방을 넓은 방에 놓는다 (11/26). 회복 제단이 없고 시작·감옥·막힌 벽·탈출 구역이 섞이지 않은 넓은 방을
        /// 메인 길 순서로 줄 세워 MapRules.RaidRoomCount개를 고르게 고른다. 11/26: 마지막 감옥보다 뒤(동료를 다 구한 후반부)에서 시작하는 방만 고른다.
        /// 방마다 ① 들어섰다고 볼 칸(방 가장자리에서 RaidTriggerInset칸 안쪽) ② 적 등장 자리(빈 바닥 칸 중 서로 가장 멀리 떨어지게
        /// RaidSpawnPoints개, 방 구석부터)를 정해 RaidRoom에 넘긴다. 실제 습격은 RaidRoom이 플레이할 때 한다.
        /// </summary>
        private void PlaceRaidRooms()
        {
            if (_kit.RaidRoom == null || _rules.RaidRoomCount <= 0 || _plan.Halls.Count == 0)
            {
                return;
            }

            // 11/26: 동료를 다 구한 뒤인 후반부에만 둔다 = 주 경로에서 마지막 감옥보다 뒤에서 시작하는 넓은 방
            int lastJail = LastJailMainIndex();
            var halls = new List<List<Zone>>();
            foreach (List<Zone> hall in _plan.Halls)
            {
                int first = FirstMainIndex(hall);
                if (!_altarHalls.Contains(hall) && IsPlainHall(hall) && first != int.MaxValue && first > lastJail)
                {
                    halls.Add(hall);
                }
            }

            halls.Sort((a, b) => FirstMainIndex(a).CompareTo(FirstMainIndex(b)));
            int count = Mathf.Min(_rules.RaidRoomCount, halls.Count);
            var rng = new System.Random(_plan.Seed * 31 + 7);
            for (int i = 0; i < count; i++)
            {
                List<Zone> hall = halls[Mathf.Clamp(Mathf.RoundToInt((i + 1f) * halls.Count / (count + 1f) - 0.5f), 0, halls.Count - 1)];
                BuildRaidRoom(hall, rng);
            }
        }

        // 주 경로에서 가장 뒤에 있는 감옥 구역 순번. 감옥이 없으면 -1
        private int LastJailMainIndex()
        {
            int last = -1;
            foreach (Zone zone in _plan.MainPath)
            {
                if (zone.Role == ZoneRole.Jail)
                {
                    last = Mathf.Max(last, zone.MainIndex);
                }
            }

            return last;
        }

        private static bool IsPlainHall(List<Zone> hall)
        {
            foreach (Zone zone in hall)
            {
                if (zone.Role != ZoneRole.Normal && zone.Role != ZoneRole.Arena && zone.Role != ZoneRole.Branch)
                {
                    return false;
                }
            }

            return true;
        }

        private void BuildRaidRoom(List<Zone> hall, System.Random rng)
        {
            var inHall = new HashSet<Vector2Int>();
            var min = new Vector2Int(int.MaxValue, int.MaxValue);
            var max = new Vector2Int(int.MinValue, int.MinValue);
            foreach (Zone zone in hall)
            {
                min = Vector2Int.Min(min, zone.Cell);
                max = Vector2Int.Max(max, zone.Cell);
                inHall.Add(zone.Cell);
            }

            int n = _plan.ZoneTiles;
            Vector2Int tileMin = min * n;
            int width = (max.x - min.x + 1) * n;
            int height = (max.y - min.y + 1) * n;
            int inset = _rules.RaidTriggerInset;
            bool[] core = new bool[width * height];
            bool[] inside = new bool[width * height];
            var floors = new List<Vector2Int>();
            int levelSum = 0;
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    Vector2Int tile = tileMin + new Vector2Int(x, y);
                    if (!inHall.Contains(new Vector2Int(tile.x / n, tile.y / n)))
                    {
                        continue;
                    }

                    // 둘레 inset칸이 모두 이 방 안이면 들어선 것으로 본다 (방 모양이 ㄱ자여도 안쪽 경계는 따지지 않는다)
                    core[x + y * width] = IsInsideHall(tile, inset, inHall);
                    inside[x + y * width] = true;
                    Tile t = _plan.Tiles[tile.x, tile.y];
                    if (t.Kind == TileKind.Floor && t.Prop == Prop.None && !_propTiles.Contains(tile))
                    {
                        floors.Add(tile);
                        levelSum += t.Level;
                    }
                }
            }

            if (floors.Count < 2)
            {
                return;
            }

            // 방 가운데 (구역 가운데의 평균) 높이는 빈 바닥 칸 평균 높이로
            Vector2 center = Vector2.zero;
            foreach (Zone zone in hall)
            {
                center += (Vector2)zone.Cell * n + Vector2.one * (n * 0.5f);
            }

            center /= hall.Count;
            float level = Mathf.Round((float)levelSum / floors.Count);
            var centerLocal = new Vector3(center.x * T, level * H, center.y * T);

            List<Vector2Int> picks = PickSpreadTiles(floors, center, _rules.RaidSpawnPoints, rng);
            var points = new List<Vector3>(picks.Count);
            foreach (Vector2Int tile in picks)
            {
                points.Add(TileCenter(tile, _plan.Tiles[tile.x, tile.y].Level) - centerLocal);
            }

            GameObject instance = Place(_kit.RaidRoom, "RaidRooms", centerLocal, 0f, collider: false);
            if (instance != null && instance.TryGetComponent(out RaidRoom room))
            {
                Vector3 gridOrigin = new Vector3(tileMin.x * T, 0f, tileMin.y * T) - centerLocal;
                room.Init(gridOrigin, T, width, height, core, inside, points, PlaceRaidGates(inHall, tileMin, width, height));
            }
        }

        // 넓은 방 경계에서 방 밖으로 걸어 나갈 수 있는 칸 가장자리마다 철창 벽(RaidGate)을 하나씩 놓는다.
        // 벽과 같은 자리·방향에 놓고, 바닥 아래에 숨긴 채 시작한다 (RaidGate). 가리면 반투명해지게 FadeableWall을 단다
        private List<RaidGate> PlaceRaidGates(HashSet<Vector2Int> hallZones, Vector2Int tileMin, int width, int height)
        {
            var gates = new List<RaidGate>();
            if (_kit.RaidGate == null)
            {
                return gates;
            }

            int n = _plan.ZoneTiles;
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    Vector2Int tile = tileMin + new Vector2Int(x, y);
                    if (!hallZones.Contains(new Vector2Int(tile.x / n, tile.y / n)) || !_plan.Tiles[tile.x, tile.y].Walkable)
                    {
                        continue;
                    }

                    foreach (Dir dir in Dirs.All)
                    {
                        Vector2Int next = tile + dir.Offset();
                        if (!_plan.InTiles(next) || hallZones.Contains(new Vector2Int(next.x / n, next.y / n)))
                        {
                            continue;
                        }

                        // 걸어서 오갈 수 있는 면만 (난간·벽으로 이미 막힌 면은 건너뛴다)
                        if (!_plan.CanWalk(tile, dir) && !_plan.CanWalk(next, dir.Opposite()))
                        {
                            continue;
                        }

                        // 11/27: 맞닿은 가장자리의 실제 바닥 높이에 세운다. 두 칸 중 낮은 층으로 잡으면 계단 꼭대기 면에서
                        // 철창이 한 단(H) 바닥 아래에 묻혀 덜 막혀 보였다
                        int level = _plan.EdgeLevel(tile, dir);
                        if (level < 0)
                        {
                            level = _plan.EdgeLevel(next, dir.Opposite());
                        }

                        if (level < 0)
                        {
                            level = Mathf.Min(_plan.Tiles[tile.x, tile.y].Level, _plan.Tiles[next.x, next.y].Level);
                        }
                        GameObject gate = Place(_kit.RaidGate, "RaidGates", EdgePosition(tile, dir, level), (dir.Yaw() + 180f) % 360f, collider: false);
                        if (gate != null && gate.TryGetComponent(out RaidGate raidGate))
                        {
                            Fadeable(gate);
                            gates.Add(raidGate);
                        }
                    }
                }
            }

            return gates;
        }

        private bool IsInsideHall(Vector2Int tile, int inset, HashSet<Vector2Int> inHall)
        {
            int n = _plan.ZoneTiles;
            for (int dx = -inset; dx <= inset; dx++)
            {
                for (int dy = -inset; dy <= inset; dy++)
                {
                    Vector2Int next = tile + new Vector2Int(dx, dy);
                    if (!_plan.InTiles(next) || !inHall.Contains(new Vector2Int(next.x / n, next.y / n)))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        // 가장 먼 점 뽑기: 방 가운데에서 가장 먼 칸(구석)부터, 이미 고른 칸들과의 최소 거리가 가장 큰 칸을 차례로 고른다.
        // 거리가 같으면 무작위로 (같은 시드면 같은 결과)
        private static List<Vector2Int> PickSpreadTiles(List<Vector2Int> tiles, Vector2 center, int count, System.Random rng)
        {
            var picks = new List<Vector2Int>();
            float[] nearest = new float[tiles.Count];
            int first = 0;
            float far = -1f;
            for (int i = 0; i < tiles.Count; i++)
            {
                float d = (tiles[i] + Vector2.one * 0.5f - center).sqrMagnitude + (float)rng.NextDouble() * 0.01f;
                if (d > far)
                {
                    far = d;
                    first = i;
                }

                nearest[i] = float.MaxValue;
            }

            int pick = first;
            while (picks.Count < count && pick >= 0)
            {
                picks.Add(tiles[pick]);
                int next = -1;
                float best = 0f;
                for (int i = 0; i < tiles.Count; i++)
                {
                    nearest[i] = Mathf.Min(nearest[i], (tiles[i] - tiles[pick]).sqrMagnitude);
                    float score = nearest[i] + (float)rng.NextDouble() * 0.01f;
                    if (nearest[i] > 0f && score > best)
                    {
                        best = score;
                        next = i;
                    }
                }

                pick = next;
            }

            return picks;
        }

        // target에서 가까운 순서(target, +1, -1, +2, ...)로 보며, 이미 고른 방들과 주 경로 간격이 AltarMinMainGap 이상인 첫 방
        private List<Zone> PickSpacedHall(List<List<Zone>> halls, int target, List<List<Zone>> chosen)
        {
            for (int step = 0; step < halls.Count * 2; step++)
            {
                int index = target + (step % 2 == 0 ? step / 2 : -(step / 2 + 1));
                if (index < 0 || index >= halls.Count || chosen.Contains(halls[index]))
                {
                    continue;
                }

                bool spaced = true;
                foreach (List<Zone> other in chosen)
                {
                    if (MainGap(halls[index], other) < _rules.AltarMinMainGap)
                    {
                        spaced = false;
                        break;
                    }
                }

                if (spaced)
                {
                    return halls[index];
                }
            }

            return null;
        }

        // 두 방이 주 경로에서 떨어진 구역 수. 걸친 구간이 겹치면 0
        private static int MainGap(List<Zone> a, List<Zone> b)
        {
            int aFirst = FirstMainIndex(a), aLast = LastMainIndex(a);
            int bFirst = FirstMainIndex(b), bLast = LastMainIndex(b);
            return Mathf.Max(0, Mathf.Max(bFirst - aLast, aFirst - bLast));
        }

        private static int LastMainIndex(List<Zone> hall)
        {
            int last = -1;
            foreach (Zone zone in hall)
            {
                if (zone.IsMain)
                {
                    last = Mathf.Max(last, zone.MainIndex);
                }
            }

            return last;
        }

        private static int FirstMainIndex(List<Zone> hall)
        {
            int first = int.MaxValue;
            foreach (Zone zone in hall)
            {
                if (zone.IsMain)
                {
                    first = Mathf.Min(first, zone.MainIndex);
                }
            }

            return first;
        }

        /// <summary>
        /// 넓은 방에 가끔 기둥 하나를 세운다 (11/26). 방마다 MapRules.HallPillarChance 확률로, 둘레 5×5칸이 모두 같은 높이의
        /// 빈 바닥인 칸 중 하나를 무작위로 고른다. 둘레가 다 바닥이라 기둥 하나로 길이 끊기지 않는다. 제단 둘레는 이미 비워 둔 칸이라 피한다.
        /// </summary>
        private void PlaceHallPillars()
        {
            if (_kit.Pillar == null || _rules.HallPillarChance <= 0f)
            {
                return;
            }

            var rng = new System.Random(_plan.Seed * 53 + 11);
            var spots = new List<Vector2Int>();
            foreach (List<Zone> hall in _plan.Halls)
            {
                if (rng.NextDouble() >= _rules.HallPillarChance)
                {
                    continue;
                }

                spots.Clear();
                foreach (Zone zone in hall)
                {
                    Vector2Int origin = zone.Cell * _plan.ZoneTiles;
                    for (int x = 0; x < _plan.ZoneTiles; x++)
                    {
                        for (int y = 0; y < _plan.ZoneTiles; y++)
                        {
                            Vector2Int tile = origin + new Vector2Int(x, y);
                            if (IsOpenAltarSpot(tile, AltarClearReach))
                            {
                                spots.Add(tile);
                            }
                        }
                    }
                }

                if (spots.Count == 0)
                {
                    continue;
                }

                Vector2Int pick = spots[rng.Next(spots.Count)];
                _plan.Tiles[pick.x, pick.y].Prop = Prop.Pillar;
                _propTiles.Add(pick);
                Fadeable(PlacePillar(TileCenter(pick, _plan.Tiles[pick.x, pick.y].Level)));
            }
        }

        /// <summary>
        /// 보물 상자를 놓는다 (11/29). 주 경로가 아닌 곁가지 끝 구역(막다른 곳)에만 놓는다 (곁가지가 모자라면 덜 놓는다).
        /// 상자끼리는 MapRules.ChestSpacing 이상 떨어뜨린다. 구역 안에서는 들어온 쪽에서 가장 먼 안쪽 구석(벽에 붙은 칸)을 고르고,
        /// 상자를 벽 쪽으로 붙여 방 안을 보게 놓는다. 그 칸과 둘레는 통·상자·함정이 들어오지 않게 비워 둔다.
        /// </summary>
        private void PlaceChests()
        {
            if (_kit.TreasureChest == null || _rules.ChestCount.y <= 0)
            {
                return;
            }

            var rng = new System.Random(_plan.Seed ^ ChestSeedSalt);
            int want = rng.Next(Mathf.Max(0, _rules.ChestCount.x), _rules.ChestCount.y + 1);

            // 곁가지 끝 구역과, 그 구역으로 들어오는 앞 구역
            var deadEnds = new List<(Zone zone, Zone from)>();
            foreach (List<Zone> chain in _plan.Branches)
            {
                if (chain.Count > 1)
                {
                    deadEnds.Add((chain[^1], chain[^2]));
                }
            }

            Shuffle(deadEnds, rng);
            var placed = new List<Vector3>();
            float spacingSqr = _rules.ChestSpacing * _rules.ChestSpacing;
            foreach ((Zone zone, Zone from) in deadEnds)
            {
                if (placed.Count >= want)
                {
                    break;
                }

                Vector2Int away = zone.Cell - from.Cell;   // 들어온 쪽에서 안쪽으로
                if (!TryFindCornerTile(zone, away, out Vector2Int tile, out Vector3 wallSide))
                {
                    continue;
                }

                Vector3 center = TileCenter(tile, _plan.Tiles[tile.x, tile.y].Level);
                if (IsNear(placed, center, spacingSqr))
                {
                    continue;
                }

                // 벽 쪽으로 붙이고(구석이면 두 벽 모두), 앞면(+Z)이 방 안(벽 반대쪽)을 보게 돌린다
                Vector3 position = center + new Vector3(Mathf.Sign(wallSide.x) * (wallSide.x != 0f ? 1f : 0f), 0f,
                    Mathf.Sign(wallSide.z) * (wallSide.z != 0f ? 1f : 0f)) * (T * 0.5f - ChestWallGap);
                Vector3 facing = wallSide.sqrMagnitude > 0.01f ? -wallSide : new Vector3(-away.x, 0f, -away.y);
                float yaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
                GameObject chest = Place(_kit.TreasureChest, "Chests", position, yaw);
                if (chest == null)
                {
                    continue;
                }

                chest.AddComponent<TreasureChest>().Init(_kit.TreasureChestEmpty);
                placed.Add(center);
                for (int dx = -ChestClearReach; dx <= ChestClearReach; dx++)
                {
                    for (int dy = -ChestClearReach; dy <= ChestClearReach; dy++)
                    {
                        _propTiles.Add(tile + new Vector2Int(dx, dy));
                    }
                }
            }
        }

        private const int ChestSeedSalt = 0x5C4E57;   // 상자 배치 난수를 다른 배치와 따로 쓰기 위한 값
        private const int ChestClearReach = 1;
        private const float ChestWallGap = 1.1f;      // 상자 가운데와 벽 사이 (상자 반 깊이 0.6m + 여유, 판정 여유값)

        // 막다른 구역 안에서 들어온 쪽(away 반대)에서 가장 먼, 벽에 붙은 빈 바닥 칸. 벽이 많을수록(구석) 앞선다.
        // wallSide: 그 칸에서 벽들이 있는 쪽을 더한 방향 (월드, 길이 무관). 마주 보는 두 벽(좁은 통로)은 서로 지운다
        private bool TryFindCornerTile(Zone zone, Vector2Int away, out Vector2Int best, out Vector3 wallSide)
        {
            best = default;
            wallSide = Vector3.zero;
            Vector2Int origin = zone.Cell * _plan.ZoneTiles;
            float bestScore = float.MinValue;
            for (int x = 0; x < _plan.ZoneTiles; x++)
            {
                for (int y = 0; y < _plan.ZoneTiles; y++)
                {
                    Vector2Int tile = origin + new Vector2Int(x, y);
                    if (!IsChestSpot(tile, out int walls, out Vector3 side) || walls == 0)
                    {
                        continue;
                    }

                    float depth = Vector2.Dot(new Vector2(x, y), away);
                    float score = depth + walls * 2f;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = tile;
                        wallSide = side;
                    }
                }
            }

            return bestScore > float.MinValue;
        }

        // 빈 바닥이고(소품·화로·다른 배치 칸 아님) 적어도 한쪽으로는 걸어 나갈 수 있는 칸. 벽(못 걷는 면) 수와 그 방향도 돌려준다
        private bool IsChestSpot(Vector2Int tile, out int walls, out Vector3 side)
        {
            walls = 0;
            side = Vector3.zero;
            if (!_plan.InTiles(tile) || _propTiles.Contains(tile))
            {
                return false;
            }

            Tile t = _plan.Tiles[tile.x, tile.y];
            if (t.Kind != TileKind.Floor || t.Prop != Prop.None || IsNear(_braziers, TileCenter(tile, t.Level), T * T * 0.5625f))
            {
                return false;
            }

            int open = 0;
            foreach (Dir dir in Dirs.All)
            {
                if (_plan.CanWalk(tile, dir))
                {
                    open++;
                }
                else
                {
                    walls++;
                    side += dir.World();
                }
            }

            return open > 0;
        }

        private bool TryFindAltarTile(List<Zone> hall, int reach, out Vector2Int best)
        {
            best = default;
            Vector2 center = Vector2.zero;
            foreach (Zone zone in hall)
            {
                center += (Vector2)zone.Cell * _plan.ZoneTiles + Vector2.one * (_plan.ZoneTiles * 0.5f);
            }

            center /= hall.Count;
            float bestSqr = float.MaxValue;
            foreach (Zone zone in hall)
            {
                Vector2Int origin = zone.Cell * _plan.ZoneTiles;
                for (int x = 0; x < _plan.ZoneTiles; x++)
                {
                    for (int y = 0; y < _plan.ZoneTiles; y++)
                    {
                        Vector2Int tile = origin + new Vector2Int(x, y);
                        float sqr = (tile + Vector2.one * 0.5f - center).sqrMagnitude;
                        if (sqr < bestSqr && IsOpenAltarSpot(tile, reach))
                        {
                            bestSqr = sqr;
                            best = tile;
                        }
                    }
                }
            }

            return bestSqr < float.MaxValue;
        }

        // 칸과 둘레(reach칸)가 모두 같은 높이의 빈 바닥이고, 가운데가 사방으로 이어져 있고, 화로가 서 있지 않은가
        private bool IsOpenAltarSpot(Vector2Int tile, int reach)
        {
            if (!_plan.InTiles(tile))
            {
                return false;
            }

            int level = _plan.Tiles[tile.x, tile.y].Level;
            for (int dx = -reach; dx <= reach; dx++)
            {
                for (int dy = -reach; dy <= reach; dy++)
                {
                    Vector2Int next = tile + new Vector2Int(dx, dy);
                    if (!_plan.InTiles(next) || _propTiles.Contains(next))
                    {
                        return false;
                    }

                    Tile t = _plan.Tiles[next.x, next.y];
                    if (t.Kind != TileKind.Floor || t.Prop != Prop.None || t.Level != level
                        || IsNear(_braziers, TileCenter(next, level), T * T * 0.5625f))
                    {
                        return false;
                    }
                }
            }

            foreach (Dir dir in Dirs.All)
            {
                if (!_plan.CanWalk(tile, dir))
                {
                    return false;
                }
            }

            return true;
        }

        private void PlaceBraziers()
        {
            if (_kit.Brazier == null)
            {
                return;
            }

            var candidates = new List<(Vector2Int tile, Dir wall)>();
            for (int x = 0; x < _plan.TilesX; x++)
            {
                for (int y = 0; y < _plan.TilesY; y++)
                {
                    var tile = new Vector2Int(x, y);
                    Tile t = _plan.Tiles[x, y];
                    if (t.Kind == TileKind.Floor && t.Prop == Prop.None && !NearEscapeDoor(tile) && TryFindWall(tile, out Dir wall))
                    {
                        candidates.Add((tile, wall));
                    }
                }
            }

            // 시드 기반으로 섞어서 같은 시드면 같은 자리에 놓인다
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }

            float spacingSqr = _rules.LightSpacing * _rules.LightSpacing;
            foreach ((Vector2Int tile, Dir wall) in candidates)
            {
                int level = _plan.Tiles[tile.x, tile.y].Level;
                Vector3 position = TileCenter(tile, level) + wall.World() * (T * 0.5f - WallHalfThickness - BrazierWallGap);
                if (IsNearLight(position, spacingSqr))
                {
                    continue;
                }

                Place(_kit.Brazier, "Braziers", position, _rng.Next(4) * 90f);
                _lights.Add(position);
                _braziers.Add(position);
            }
        }

        // 칸을 둘러싼 벽 하나 (카메라를 향해 잘 보이는 북·동쪽 벽을 먼저 고른다)
        private bool TryFindWall(Vector2Int tile, out Dir wall)
        {
            foreach (Dir dir in new[] { Dir.N, Dir.E, Dir.S, Dir.W })
            {
                Vector2Int next = tile + dir.Offset();
                bool neighborWalkable = _plan.InTiles(next) && _plan.Tiles[next.x, next.y].Walkable;
                if (!neighborWalkable || !_plan.IsOpenEdge(tile, dir))
                {
                    wall = dir;
                    return true;
                }
            }

            wall = default;
            return false;
        }

        private bool IsNearLight(Vector3 position, float spacingSqr)
        {
            foreach (Vector3 light in _lights)
            {
                if ((light - position).sqrMagnitude < spacingSqr)
                {
                    return true;
                }
            }

            return false;
        }

        // 기둥은 메시 경계 대신 받침 크기(DungeonKit.PillarCollider)의 상자 하나로 막는다. 위쪽 장식이 NavMesh를 넓게 파지 않게 한다
        private GameObject PlacePillar(Vector3 center)
        {
            GameObject pillar = Place(_kit.Pillar, "Props", center, 0f, collider: false);
            if (pillar != null)
            {
                BoxCollider box = pillar.AddComponent<BoxCollider>();
                box.size = _kit.PillarCollider;
                box.center = new Vector3(0f, _kit.PillarCollider.y * 0.5f, 0f);
            }

            return pillar;
        }

        private GameObject Place(GameObject prefab, string group, Vector3 localPosition, float yaw, bool collider = true)
        {
            if (prefab == null)
            {
                return null;
            }

            GameObject instance = Object.Instantiate(prefab, Group(group));
            instance.transform.localPosition = localPosition;
            instance.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            if (collider)
            {
                // KayKit 메시는 Read/Write가 꺼져 있어 MeshCollider로 런타임 NavMesh를 구우면 메시마다 경고가 나고 빌드에서는 실패한다.
                // 메시 경계에 맞춘 BoxCollider를 쓴다 (팀 공용 에셋의 임포트 설정은 바꾸지 않는다).
                foreach (MeshFilter filter in instance.GetComponentsInChildren<MeshFilter>())
                {
                    if (filter.GetComponent<Collider>() == null)
                    {
                        filter.gameObject.AddComponent<BoxCollider>();
                    }
                }
            }

            return instance;
        }

        // NavMesh 기본 영역 "Not Walkable"의 번호 (Unity 내장 영역이라 이름 대신 번호로 고정되어 있다)
        private const int NotWalkableArea = 1;

        private Transform Group(string name)
        {
            if (!_groups.TryGetValue(name, out Transform group))
            {
                group = new GameObject(name).transform;
                group.SetParent(_root, false);
                _groups[name] = group;
                // 벽·기둥 꼭대기에 떨어진 NavMesh 조각이 구워져, 벽 속에 박힌 적이 가까운 NavMesh를 찾다 벽 위로 올라갔다 (11/30).
                // 굽기에서 빼면(ignoreFromBuild) 벽이 길을 막지 못하므로, 길은 막되 그 위는 걸을 수 없는 곳으로 둔다
                if (name == "Walls")
                {
                    Unity.AI.Navigation.NavMeshModifier modifier = group.gameObject.AddComponent<Unity.AI.Navigation.NavMeshModifier>();
                    modifier.overrideArea = true;
                    modifier.area = NotWalkableArea;
                }
            }

            return group;
        }
    }
}
