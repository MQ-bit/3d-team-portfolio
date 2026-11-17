using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Generation
{
    /// <summary>
    /// 생성 6~8단계: 구역마다 템플릿을 고르고 덩어리를 채운 뒤, 열린 면·표시·단상 계단을 정리해 타일 격자를 만든다.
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
                ClearOpenings(plan, zone, rules.OpeningClearDepth);
                PlaceMarker(plan, zone);
                BuildPlatformStairs(plan, zone, rules, rng);

                if (CheckZone(plan, zone, rules))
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
            int platformLevel = Mathf.Min(zone.Level + 1, rules.MaxLevel);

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
                            tile.Level = platformLevel;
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

        // 단상(구역 높이 +1인 칸 덩어리)마다 아래 바닥에서 오르는 계단을 서로 멀리 떨어지게 놓는다. 모자라면 단상을 낮춘다.
        private static void BuildPlatformStairs(MapPlan plan, Zone zone, MapRules rules, System.Random rng)
        {
            Vector2Int origin = zone.Cell * plan.ZoneTiles;
            var visited = new HashSet<Vector2Int>();

            for (int x = 0; x < plan.ZoneTiles; x++)
            {
                for (int y = 0; y < plan.ZoneTiles; y++)
                {
                    var start = new Vector2Int(origin.x + x, origin.y + y);
                    if (visited.Contains(start) || !IsPlatform(plan, zone, start))
                    {
                        continue;
                    }

                    List<Vector2Int> platform = Flood(plan, zone, start, visited);
                    List<(Vector2Int tile, Dir dir)> candidates = StairsCandidates(plan, zone, platform);
                    List<(Vector2Int tile, Dir dir)> chosen = PickSpread(candidates, rules.PlatformStairs, rng);

                    if (chosen.Count < rules.PlatformStairs)
                    {
                        foreach (Vector2Int tile in platform)
                        {
                            plan.Tiles[tile.x, tile.y].Level = zone.Level;
                        }

                        continue;
                    }

                    foreach ((Vector2Int tile, Dir dir) in chosen)
                    {
                        plan.Tiles[tile.x, tile.y] = new Tile { Kind = TileKind.Stairs, Level = zone.Level, StairsDir = dir };
                    }
                }
            }
        }

        private static bool IsPlatform(MapPlan plan, Zone zone, Vector2Int tile)
        {
            Tile t = plan.Tiles[tile.x, tile.y];
            return t.Kind == TileKind.Floor && t.Level > zone.Level;
        }

        private static List<Vector2Int> Flood(MapPlan plan, Zone zone, Vector2Int start, HashSet<Vector2Int> visited)
        {
            var result = new List<Vector2Int>();
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(start);
            visited.Add(start);
            while (queue.Count > 0)
            {
                Vector2Int tile = queue.Dequeue();
                result.Add(tile);
                foreach (Dir dir in Dirs.All)
                {
                    Vector2Int next = tile + dir.Offset();
                    if (plan.InTiles(next) && plan.ZoneOfTile(next) == zone && !visited.Contains(next) && IsPlatform(plan, zone, next))
                    {
                        visited.Add(next);
                        queue.Enqueue(next);
                    }
                }
            }

            return result;
        }

        // 계단 자리: 단상 바로 옆의 빈 바닥이고, 그 뒤(올라오기 시작하는 쪽)에도 빈 바닥이 있으며 구역 가장자리가 아닌 칸
        private static List<(Vector2Int, Dir)> StairsCandidates(MapPlan plan, Zone zone, List<Vector2Int> platform)
        {
            var result = new List<(Vector2Int, Dir)>();
            foreach (Vector2Int top in platform)
            {
                foreach (Dir dir in Dirs.All)
                {
                    Vector2Int foot = top - dir.Offset();
                    Vector2Int approach = foot - dir.Offset();
                    if (IsPlainFloor(plan, zone, foot) && IsPlainFloor(plan, zone, approach) && !IsZoneBorder(plan, foot))
                    {
                        result.Add((foot, dir));
                    }
                }
            }

            return result;
        }

        private static bool IsPlainFloor(MapPlan plan, Zone zone, Vector2Int tile)
        {
            if (!plan.InTiles(tile) || plan.ZoneOfTile(tile) != zone)
            {
                return false;
            }

            Tile t = plan.Tiles[tile.x, tile.y];
            return t.Kind == TileKind.Floor && t.Level == zone.Level && t.Prop == Prop.None;
        }

        private static bool IsZoneBorder(MapPlan plan, Vector2Int tile)
        {
            int lx = tile.x % plan.ZoneTiles;
            int ly = tile.y % plan.ZoneTiles;
            int last = plan.ZoneTiles - 1;
            return lx == 0 || ly == 0 || lx == last || ly == last;
        }

        private static List<(Vector2Int tile, Dir dir)> PickSpread(List<(Vector2Int tile, Dir dir)> candidates, int count, System.Random rng)
        {
            var chosen = new List<(Vector2Int tile, Dir dir)>();
            if (candidates.Count == 0)
            {
                return chosen;
            }

            chosen.Add(candidates[rng.Next(candidates.Count)]);
            while (chosen.Count < count)
            {
                (Vector2Int, Dir) best = default;
                float bestDistance = 0f;
                foreach ((Vector2Int tile, Dir dir) candidate in candidates)
                {
                    float nearest = float.MaxValue;
                    foreach ((Vector2Int tile, Dir dir) picked in chosen)
                    {
                        nearest = Mathf.Min(nearest, Vector2Int.Distance(candidate.tile, picked.tile));
                    }

                    if (nearest > bestDistance)
                    {
                        bestDistance = nearest;
                        best = candidate;
                    }
                }

                // 이미 고른 칸과 겹치는 후보뿐이면 더 못 놓는다
                if (bestDistance < 1f)
                {
                    break;
                }

                chosen.Add(best);
            }

            return chosen;
        }

        // 구역 안에서 열린 면·표시 칸이 모두 이어지는지, 걸을 수 있는 칸이 충분한지 본다. 못 가는 구석은 막힘으로 바꾼다.
        private static bool CheckZone(MapPlan plan, Zone zone, MapRules rules)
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

            return open >= rules.MinOpenRatio * plan.ZoneTiles * plan.ZoneTiles;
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
