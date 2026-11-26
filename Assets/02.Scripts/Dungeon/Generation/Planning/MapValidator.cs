using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Generation
{
    /// <summary>
    /// 생성 12단계 중 타일 격자 검사: 시작에서 걸어서 감옥·탈출에 닿는지, 못 가는 칸이 없는지.
    /// 막힌 벽 기믹(JH27)은 아직 없어서 열린 길로 친다.
    /// </summary>
    public static class MapValidator
    {
        public struct Report
        {
            public bool Ok;
            public int Walkable;
            public int Reached;
            public int LevelChanges;
            public string Reason;
        }

        public static Report Check(MapPlan plan)
        {
            var report = new Report();
            Vector2Int start = plan.FindProp(Prop.Start);
            Vector2Int escape = plan.FindProp(Prop.Escape);
            if (start.x < 0 || escape.x < 0)
            {
                report.Reason = "시작 또는 탈출 표시 없음";
                return report;
            }

            HashSet<Vector2Int> reached = Reach(plan, start);
            report.Reached = reached.Count;

            for (int x = 0; x < plan.TilesX; x++)
            {
                for (int y = 0; y < plan.TilesY; y++)
                {
                    Tile tile = plan.Tiles[x, y];
                    if (tile.Walkable && !tile.Blocked)
                    {
                        report.Walkable++;
                    }

                    if (tile.Prop == Prop.Jail && !reached.Contains(new Vector2Int(x, y)))
                    {
                        report.Reason = $"감옥 ({x},{y})에 갈 수 없음";
                        return report;
                    }
                }
            }

            if (!reached.Contains(escape))
            {
                report.Reason = "탈출에 갈 수 없음";
                return report;
            }

            for (int i = 0; i + 1 < plan.MainPath.Count; i++)
            {
                if (plan.MainPath[i].Level != plan.MainPath[i + 1].Level)
                {
                    report.LevelChanges++;
                }
            }

            if (report.Reached < report.Walkable)
            {
                report.Reason = $"못 가는 칸 {report.Walkable - report.Reached}개";
                return report;
            }

            Vector2Int pocket = FindStairsPocket(plan, start, reached);
            if (pocket.x >= 0)
            {
                report.Reason = $"계단으로만 닿는 막다른 곳 ({pocket.x},{pocket.y})";
                return report;
            }

            report.Ok = true;
            return report;
        }

        /// <summary>
        /// 계단을 지나야만 닿는 막다른 곳을 찾는다 (11/25). 계단을 빼고 같은 높이로 이어진 칸끼리 영역으로 묶은 뒤,
        /// 시작·감옥·탈출이 없는 영역이 계단으로 한 영역하고만 이어지면 그 계단은 막다른 곳으로만 간다 (계단이 여럿이어도).
        /// 한쪽 끝이 막힌 계단도 막다른 곳으로 친다. 없으면 (-1, -1).
        /// </summary>
        public static Vector2Int FindStairsPocket(MapPlan plan, Vector2Int start, HashSet<Vector2Int> reached)
        {
            var region = new Dictionary<Vector2Int, int>();
            var important = new List<bool>();
            var firstTile = new List<Vector2Int>();
            foreach (Vector2Int seed in reached)
            {
                if (region.ContainsKey(seed) || plan.Tiles[seed.x, seed.y].Kind == TileKind.Stairs)
                {
                    continue;
                }

                int id = important.Count;
                important.Add(false);
                firstTile.Add(seed);
                var queue = new Queue<Vector2Int>();
                queue.Enqueue(seed);
                region[seed] = id;
                while (queue.Count > 0)
                {
                    Vector2Int tile = queue.Dequeue();
                    Prop prop = plan.Tiles[tile.x, tile.y].Prop;
                    if (prop == Prop.Start || prop == Prop.Jail || prop == Prop.Escape)
                    {
                        important[id] = true;
                    }

                    foreach (Dir dir in Dirs.All)
                    {
                        Vector2Int next = tile + dir.Offset();
                        if (reached.Contains(next) && !region.ContainsKey(next)
                            && plan.Tiles[next.x, next.y].Kind != TileKind.Stairs && plan.CanWalk(tile, dir))
                        {
                            region[next] = id;
                            queue.Enqueue(next);
                        }
                    }
                }
            }

            var neighbors = new List<HashSet<int>>();
            for (int i = 0; i < important.Count; i++)
            {
                neighbors.Add(new HashSet<int>());
            }

            foreach (Vector2Int stairs in reached)
            {
                Tile tile = plan.Tiles[stairs.x, stairs.y];
                if (tile.Kind != TileKind.Stairs)
                {
                    continue;
                }

                int top = -1;
                int bottom = -1;
                foreach (Dir dir in new[] { tile.StairsDir, tile.StairsDir.Opposite() })
                {
                    if (!plan.CanWalk(stairs, dir))
                    {
                        return stairs;   // 한쪽 끝이 막힌 계단
                    }

                    if (region.TryGetValue(stairs + dir.Offset(), out int id))
                    {
                        if (dir == tile.StairsDir) top = id; else bottom = id;
                    }
                }

                if (top >= 0 && bottom >= 0 && top != bottom)
                {
                    neighbors[top].Add(bottom);
                    neighbors[bottom].Add(top);
                }
            }

            for (int i = 0; i < important.Count; i++)
            {
                if (!important[i] && neighbors[i].Count == 1)
                {
                    return firstTile[i];
                }
            }

            return new Vector2Int(-1, -1);
        }

        public static HashSet<Vector2Int> Reach(MapPlan plan, Vector2Int start)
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
                    if (!reached.Contains(next) && plan.CanWalk(tile, dir))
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
