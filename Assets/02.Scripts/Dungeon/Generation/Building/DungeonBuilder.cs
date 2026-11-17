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
        // 탈출문 자리를 고를 때 북쪽 벽(카메라를 마주 봄)에 더하고 남쪽 벽에서 빼는 점수 (m 단위)
        private const float EscapeNorthBonus = 8f;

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
            // 화로 다음에 놓는다: 화로가 놓인 칸은 피하고, 기존 시드의 화로 배치도 그대로 둔다
            PlaceTraps();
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
                    Fadeable(Place(_kit.Pillar, "Props", center, 0f));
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
            AddBox("Floors", "FloorCollider", outside + Vector3.down * 0.1f, Quaternion.identity, new Vector3(T, 0.2f, T));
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
                    if (t.Kind != TileKind.Floor || t.Prop != Prop.None ||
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
        private void Shuffle<TItem>(List<TItem> items)
        {
            for (int i = items.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (items[i], items[j]) = (items[j], items[i]);
            }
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

        private Transform Group(string name)
        {
            if (!_groups.TryGetValue(name, out Transform group))
            {
                group = new GameObject(name).transform;
                group.SetParent(_root, false);
                _groups[name] = group;
            }

            return group;
        }
    }
}
