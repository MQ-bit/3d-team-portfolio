using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Generation
{
    /// <summary>
    /// 생성 6~8단계: 구역마다 템플릿을 고르고 덩어리를 채운 뒤, 열린 면·표시를 정리해 타일 격자를 만든다.
    /// </summary>
    public static class TilePlanner
    {
        // 템플릿 파일(ZoneTemplates.txt)의 덩어리 크기에 묶여 있어 코드에 둔다
        private const int ChunkSize = 3;

        public static bool Fill(MapPlan plan, MapRules rules, ZoneTemplateSet set, System.Random rng)
        {
            plan.Tiles = new Tile[plan.TilesX, plan.TilesY];
            foreach (Zone zone in plan.Zones)
            {
                if (zone.Used && !FillZone(plan, zone, rules, set, rng))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool FillZone(MapPlan plan, Zone zone, MapRules rules, ZoneTemplateSet set, System.Random rng)
        {
            int size = plan.ZoneTiles;
            for (int attempt = 0; attempt < rules.TemplateAttempts; attempt++)
            {
                TemplateEntry template = set.PickTemplate(zone.Role, size, rng);
                if (template == null)
                {
                    Debug.LogError($"[TilePlanner] {size}×{size} 템플릿이 없습니다");
                    return false;
                }

                CharGrid grid = template.Grid.Transformed(rng.Next(4), rng.Next(2) == 0);
                FillChunks(grid, zone.Role, set, rng);
                WriteTiles(plan, zone, grid, rules, rng);
                CutHallCorners(plan, zone, rules, rng);
                ClearOpenings(plan, zone, rules.OpeningClearDepth);
                PlaceMarker(plan, zone);
                if (zone.Corridor)
                {
                    NarrowToCorridor(plan, zone, rules, rng);
                }

                if (CheckZone(plan, zone, zone.Corridor ? 0f : rules.MinOpenRatio))
                {
                    return true;
                }
            }

            return false;
        }

        // 3×3 '?' 덩어리 자리를 무작위 덩어리로 바꾼다
        private static void FillChunks(CharGrid grid, ZoneRole role, ZoneTemplateSet set, System.Random rng)
        {
            for (int x = 0; x + ChunkSize <= grid.Width; x++)
            {
                for (int y = 0; y + ChunkSize <= grid.Height; y++)
                {
                    if (!IsChunkSlot(grid, x, y))
                    {
                        continue;
                    }

                    TemplateEntry chunk = set.PickChunk(role, ChunkSize, ChunkSize, rng);
                    CharGrid cells = chunk != null ? chunk.Grid.Transformed(rng.Next(4), rng.Next(2) == 0) : null;
                    for (int cx = 0; cx < ChunkSize; cx++)
                    {
                        for (int cy = 0; cy < ChunkSize; cy++)
                        {
                            grid[x + cx, y + cy] = cells != null ? cells[cx, cy] : '.';
                        }
                    }
                }
            }
        }

        private static bool IsChunkSlot(CharGrid grid, int x, int y)
        {
            for (int cx = 0; cx < ChunkSize; cx++)
            {
                for (int cy = 0; cy < ChunkSize; cy++)
                {
                    if (grid[x + cx, y + cy] != '?')
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static void WriteTiles(MapPlan plan, Zone zone, CharGrid grid, MapRules rules, System.Random rng)
        {
            Vector2Int origin = zone.Cell * plan.ZoneTiles;

            for (int x = 0; x < plan.ZoneTiles; x++)
            {
                for (int y = 0; y < plan.ZoneTiles; y++)
                {
                    var tile = new Tile { Kind = TileKind.Floor, Level = zone.Level };
                    switch (grid[x, y])
                    {
                        case '#':
                            tile.Kind = TileKind.Solid;
                            break;
                        case '1':
                            tile.Kind = rng.Next(2) == 0 ? TileKind.Solid : TileKind.Floor;
                            break;
                        case '^':
                            // 11/25: 구역 안 단상은 두지 않는다. 대부분 올라가 봐야 다른 데로 이어지지 않는 막다른 곳이었다.
                            // 높이는 메인 길의 구역 경계 계단에서만 바뀐다. 템플릿의 '^'는 바닥으로 읽는다
                            break;
                        case 'c':
                            tile.Prop = Prop.Pillar;
                            break;
                        case 'b':
                            tile.Prop = Prop.Barrier;
                            tile.PropDir = rng.Next(2) == 0 ? Dir.N : Dir.E;
                            break;
                        case 'r':
                            tile.Prop = Prop.Rubble;
                            tile.PropDir = Dirs.All[rng.Next(4)];
                            break;
                        case 'S':
                            tile.Prop = zone.Role == ZoneRole.Start ? Prop.Start : Prop.None;
                            break;
                        case 'J':
                            tile.Prop = zone.Role == ZoneRole.Jail ? Prop.Jail : Prop.None;
                            break;
                        case 'E':
                            tile.Prop = zone.Role == ZoneRole.Escape ? Prop.Escape : Prop.None;
                            break;
                    }

                    if (tile.Kind == TileKind.Floor && tile.Prop == Prop.None && Erodes(plan.ZoneTiles, x, y, rules.BorderErosion, rules.CornerErosionMultiplier, rng))
                    {
                        tile.Kind = TileKind.Solid;
                    }

                    plan.Tiles[origin.x + x, origin.y + y] = tile;
                }
            }
        }

        // 가장자리 깎기. 열린 면은 다음 단계(ClearOpenings)에서 다시 비우므로 길은 막히지 않는다.
        private static bool Erodes(int size, int x, int y, float chance, float cornerMultiplier, System.Random rng)
        {
            int last = size - 1;
            bool edgeX = x == 0 || x == last;
            bool edgeY = y == 0 || y == last;
            if (!edgeX && !edgeY)
            {
                return false;
            }

            float p = edgeX && edgeY ? Mathf.Min(1f, chance * cornerMultiplier) : chance;
            return rng.NextDouble() < p;
        }

        // 넓은 방의 바깥 모서리(양옆 모두 방 밖인 구역 모서리)를 비스듬히 깎는다. 열린 면은 다음 단계(ClearOpenings)에서 다시 비운다
        private static void CutHallCorners(MapPlan plan, Zone zone, MapRules rules, System.Random rng)
        {
            if (zone.HallId < 0)
            {
                return;
            }

            Vector2Int origin = zone.Cell * plan.ZoneTiles;
            int last = plan.ZoneTiles - 1;
            foreach (Dir vertical in new[] { Dir.S, Dir.N })
            {
                foreach (Dir horizontal in new[] { Dir.W, Dir.E })
                {
                    if (InSameHall(plan, zone, vertical) || InSameHall(plan, zone, horizontal))
                    {
                        continue;
                    }

                    int cut = rng.Next(rules.HallCornerCut.x, rules.HallCornerCut.y + 1);
                    for (int i = 0; i < cut; i++)
                    {
                        for (int j = 0; i + j < cut; j++)
                        {
                            int x = horizontal == Dir.W ? i : last - i;
                            int y = vertical == Dir.S ? j : last - j;
                            plan.Tiles[origin.x + x, origin.y + y] = new Tile { Kind = TileKind.Solid, Level = zone.Level };
                        }
                    }
                }
            }
        }

        private static bool InSameHall(MapPlan plan, Zone zone, Dir dir)
        {
            Zone next = plan.ZoneAt(zone.Cell + dir.Offset());
            return next != null && next.HallId >= 0 && next.HallId == zone.HallId;
        }

        // 통로: 열린 면 가운데끼리 잇는 최단 길(같은 길이면 무작위)을 CorridorRadius만큼 넓혀 남기고 나머지는 막는다.
        // 열린 면 안쪽(OpeningClearDepth)은 그대로 둔다. 넓힐 때는 같은 높이의 빈 바닥만 더한다 (단상·계단 조각이 남지 않게)
        private static void NarrowToCorridor(MapPlan plan, Zone zone, MapRules rules, System.Random rng)
        {
            var ends = new List<Vector2Int>();
            var keep = new HashSet<Vector2Int>();
            foreach (Dir dir in Dirs.All)
            {
                Opening opening = zone.Openings[(int)dir];
                if (opening == null)
                {
                    continue;
                }

                ends.Add(EdgeTile(plan, zone, dir, opening.Start + opening.Width / 2, 0));
                for (int along = opening.Start; along < opening.Start + opening.Width; along++)
                {
                    for (int depth = 0; depth < rules.OpeningClearDepth; depth++)
                    {
                        keep.Add(EdgeTile(plan, zone, dir, along, depth));
                    }
                }
            }

            if (ends.Count < 2)
            {
                return;
            }

            var path = new HashSet<Vector2Int>();
            for (int i = 1; i < ends.Count; i++)
            {
                List<Vector2Int> route = Route(plan, zone, ends[0], ends[i], rng);
                if (route == null)
                {
                    return;   // 이어지지 않으면 좁히지 않는다 (CheckZone이 다시 뽑게 한다)
                }

                path.UnionWith(route);
            }

            keep.UnionWith(path);
            var frontier = new List<Vector2Int>(path);
            for (int step = 0; step < rules.CorridorRadius; step++)
            {
                var next = new List<Vector2Int>();
                foreach (Vector2Int tile in frontier)
                {
                    foreach (Dir dir in Dirs.All)
                    {
                        Vector2Int n = tile + dir.Offset();
                        if (!keep.Contains(n) && IsWideningFloor(plan, zone, n))
                        {
                            keep.Add(n);
                            next.Add(n);
                        }
                    }
                }

                frontier = next;
            }

            Vector2Int origin = zone.Cell * plan.ZoneTiles;
            for (int x = 0; x < plan.ZoneTiles; x++)
            {
                for (int y = 0; y < plan.ZoneTiles; y++)
                {
                    Vector2Int tile = origin + new Vector2Int(x, y);
                    if (!keep.Contains(tile))
                    {
                        plan.Tiles[tile.x, tile.y] = new Tile { Kind = TileKind.Solid, Level = zone.Level };
                    }
                }
            }
        }

        private static bool IsWideningFloor(MapPlan plan, Zone zone, Vector2Int tile)
        {
            if (!plan.InTiles(tile) || plan.ZoneOfTile(tile) != zone)
            {
                return false;
            }

            Tile t = plan.Tiles[tile.x, tile.y];
            return t.Kind == TileKind.Floor && t.Level == zone.Level && !t.Blocked;
        }

        // 구역 안에서 걸어서 from → to 최단 길. 이웃을 무작위 순서로 넓혀 같은 길이 길 중 하나를 고른다
        private static List<Vector2Int> Route(MapPlan plan, Zone zone, Vector2Int from, Vector2Int to, System.Random rng)
        {
            var parent = new Dictionary<Vector2Int, Vector2Int> { [from] = from };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(from);
            var dirs = new List<Dir>(Dirs.All);
            while (queue.Count > 0)
            {
                Vector2Int tile = queue.Dequeue();
                if (tile == to)
                {
                    var route = new List<Vector2Int>();
                    for (Vector2Int t = to; t != from; t = parent[t])
                    {
                        route.Add(t);
                    }

                    route.Add(from);
                    return route;
                }

                Shuffle(dirs, rng);
                foreach (Dir dir in dirs)
                {
                    Vector2Int next = tile + dir.Offset();
                    if (plan.InTiles(next) && plan.ZoneOfTile(next) == zone && !parent.ContainsKey(next) && plan.CanWalk(tile, dir))
                    {
                        parent[next] = tile;
                        queue.Enqueue(next);
                    }
                }
            }

            return null;
        }

        private static void Shuffle<T>(IList<T> list, System.Random rng) => LayoutPlanner.Shuffle(list, rng);

        // 열린 면 안쪽 clearDepth줄(MapRules.OpeningClearDepth)은 구역 높이의 빈 바닥으로 만든다. 이웃이 한 단 높으면 경계 줄을 그쪽으로 오르는 계단으로 바꾼다.
        private static void ClearOpenings(MapPlan plan, Zone zone, int clearDepth)
        {
            foreach (Dir dir in Dirs.All)
            {
                Opening opening = zone.Openings[(int)dir];
                if (opening == null)
                {
                    continue;
                }

                Zone neighbor = plan.ZoneAt(zone.Cell + dir.Offset());
                bool climb = neighbor != null && neighbor.Level == zone.Level + 1;

                for (int along = opening.Start; along < opening.Start + opening.Width; along++)
                {
                    for (int depth = 0; depth < clearDepth; depth++)
                    {
                        Vector2Int tile = EdgeTile(plan, zone, dir, along, depth);
                        plan.Tiles[tile.x, tile.y] = new Tile
                        {
                            Kind = climb && depth == 0 ? TileKind.Stairs : TileKind.Floor,
                            Level = zone.Level,
                            StairsDir = dir,
                        };
                    }
                }
            }
        }

        /// <summary>구역의 dir쪽 가장자리에서 along번째, 안쪽으로 depth칸 들어간 타일.</summary>
        private static Vector2Int EdgeTile(MapPlan plan, Zone zone, Dir dir, int along, int depth)
        {
            int last = plan.ZoneTiles - 1;
            Vector2Int local;
            switch (dir)
            {
                case Dir.N: local = new Vector2Int(along, last - depth); break;
                case Dir.S: local = new Vector2Int(along, depth); break;
                case Dir.E: local = new Vector2Int(last - depth, along); break;
                default: local = new Vector2Int(depth, along); break;
            }

            return zone.Cell * plan.ZoneTiles + local;
        }

        // 템플릿에 표시가 없으면 구역 가운데에 둔다
        private static void PlaceMarker(MapPlan plan, Zone zone)
        {
            Prop marker = zone.Role == ZoneRole.Start ? Prop.Start
                : zone.Role == ZoneRole.Jail ? Prop.Jail
                : zone.Role == ZoneRole.Escape ? Prop.Escape
                : Prop.None;
            if (marker == Prop.None)
            {
                return;
            }

            Vector2Int origin = zone.Cell * plan.ZoneTiles;
            for (int x = 0; x < plan.ZoneTiles; x++)
            {
                for (int y = 0; y < plan.ZoneTiles; y++)
                {
                    Tile tile = plan.Tiles[origin.x + x, origin.y + y];
                    if (tile.Prop == marker && tile.Kind == TileKind.Floor)
                    {
                        return;
                    }
                }
            }

            int center = plan.ZoneTiles / 2;
            plan.Tiles[origin.x + center, origin.y + center] = new Tile { Kind = TileKind.Floor, Level = zone.Level, Prop = marker };
        }

        // 구역 안에서 열린 면·표시 칸이 모두 이어지는지, 걸을 수 있는 칸이 충분한지 본다. 못 가는 구석은 막힘으로 바꾼다.
        private static bool CheckZone(MapPlan plan, Zone zone, float minOpenRatio)
        {
            var targets = new List<Vector2Int>();
            foreach (Dir dir in Dirs.All)
            {
                Opening opening = zone.Openings[(int)dir];
                if (opening != null)
                {
                    targets.Add(EdgeTile(plan, zone, dir, opening.Start, 0));
                }
            }

            Vector2Int origin = zone.Cell * plan.ZoneTiles;
            for (int x = 0; x < plan.ZoneTiles; x++)
            {
                for (int y = 0; y < plan.ZoneTiles; y++)
                {
                    Prop prop = plan.Tiles[origin.x + x, origin.y + y].Prop;
                    if (prop == Prop.Start || prop == Prop.Jail || prop == Prop.Escape)
                    {
                        targets.Add(origin + new Vector2Int(x, y));
                    }
                }
            }

            if (targets.Count == 0)
            {
                return false;
            }

            HashSet<Vector2Int> reached = Reach(plan, zone, targets[0]);
            foreach (Vector2Int target in targets)
            {
                if (!reached.Contains(target))
                {
                    return false;
                }
            }

            int open = 0;
            for (int x = 0; x < plan.ZoneTiles; x++)
            {
                for (int y = 0; y < plan.ZoneTiles; y++)
                {
                    Vector2Int tile = origin + new Vector2Int(x, y);
                    if (plan.Tiles[tile.x, tile.y].Walkable && !reached.Contains(tile))
                    {
                        plan.Tiles[tile.x, tile.y] = new Tile { Kind = TileKind.Solid, Level = zone.Level };
                    }
                    else if (reached.Contains(tile))
                    {
                        open++;
                    }
                }
            }

            return open >= minOpenRatio * plan.ZoneTiles * plan.ZoneTiles;
        }

        private static HashSet<Vector2Int> Reach(MapPlan plan, Zone zone, Vector2Int start)
        {
            var reached = new HashSet<Vector2Int> { start };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                Vector2Int tile = queue.Dequeue();
                foreach (Dir dir in Dirs.All)
                {
                    Vector2Int next = tile + dir.Offset();
                    if (plan.InTiles(next) && plan.ZoneOfTile(next) == zone && !reached.Contains(next) && plan.CanWalk(tile, dir))
                    {
                        reached.Add(next);
                        queue.Enqueue(next);
                    }
                }
            }

            return reached;
        }
    }
}
