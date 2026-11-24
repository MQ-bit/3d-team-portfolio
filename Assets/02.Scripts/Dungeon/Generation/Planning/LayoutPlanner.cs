using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Generation
{
    /// <summary>
    /// 생성 1~5단계: 큰 격자 위에 메인 길을 깔고, 역할·잔가지·높이·열린 면을 정한다. 메시는 만들지 않는다.
    /// </summary>
    public static class LayoutPlanner
    {
        /// <summary>규칙에 맞는 배치를 못 만들면 null (생성기가 다른 시드로 다시 부른다).</summary>
        public static MapPlan Plan(MapRules rules, int seed, System.Random rng)
        {
            var plan = new MapPlan(seed, rules.Zones.x, rules.Zones.y, rules.ZoneTiles);
            if (!LayMainPath(plan, rules, rng))
            {
                return null;
            }

            AssignRoles(plan, rules);
            AddBranches(plan, rules, rng);
            AssignLevels(plan, rules, rng);
            CreateOpenings(plan, rules, rng);
            return plan;
        }

        // 아랫줄 무작위 칸에서 시작해, 한 줄마다 옆으로 0~2칸 간 뒤 앞(+Y)으로 한 칸. 지나간 칸으로는 돌아가지 않는다.
        private static bool LayMainPath(MapPlan plan, MapRules rules, System.Random rng)
        {
            var cells = new List<Vector2Int>();
            int x = rng.Next(plan.ZonesX);
            int straightRows = 0;

            for (int y = 0; y < plan.ZonesY; y++)
            {
                cells.Add(new Vector2Int(x, y));

                int side = PickWeighted(rules.SideStepWeights, rng);
                int sign = rng.Next(2) == 0 ? -1 : 1;
                if (!Fits(x + sign * side, plan.ZonesX))
                {
                    sign = -sign;
                }

                while (side > 0 && !Fits(x + sign * side, plan.ZonesX))
                {
                    side--;
                }

                straightRows = side == 0 ? straightRows + 1 : 0;
                if (straightRows > rules.MaxStraightRows)
                {
                    return false;
                }

                for (int i = 0; i < side; i++)
                {
                    x += sign;
                    cells.Add(new Vector2Int(x, y));
                }
            }

            if (cells.Count < rules.MainPathLength.x || cells.Count > rules.MainPathLength.y)
            {
                return false;
            }

            for (int i = 0; i < cells.Count; i++)
            {
                Zone zone = plan.Zones[cells[i].x, cells[i].y];
                zone.MainIndex = i;
                zone.Role = ZoneRole.Normal;
                plan.MainPath.Add(zone);
            }

            return true;
        }

        // 메인 길 순서 비율로 감옥·막힌 벽을 놓고, 막힌 벽 바로 뒤와 탈출 앞을 전투장으로 둔다.
        private static void AssignRoles(MapPlan plan, MapRules rules)
        {
            List<Zone> path = plan.MainPath;
            int last = path.Count - 1;
            path[0].Role = ZoneRole.Start;
            path[last].Role = ZoneRole.Escape;

            int firstJail = Mathf.Clamp(Mathf.RoundToInt(rules.FirstJailRatio * last), 1, last - 1);
            int blocked = Mathf.Clamp(Mathf.RoundToInt(rules.BlockedWallRatio * last), firstJail + 1, last - 2);
            int secondJail = Mathf.Clamp(Mathf.RoundToInt(rules.SecondJailRatio * last), blocked + 1, last - 1);

            path[firstJail].Role = ZoneRole.Jail;
            path[blocked].Role = ZoneRole.BlockedWall;
            if (path[secondJail].Role == ZoneRole.Normal)
            {
                path[secondJail].Role = ZoneRole.Jail;
            }

            SetArena(path, blocked + 1);

            // 두 번째 막힌 벽: 두 번째 감옥 뒤, 탈출 앞 전투장보다 앞에 둔다
            if (rules.SecondBlockedWallRatio > 0f)
            {
                int blocked2 = Mathf.Clamp(Mathf.RoundToInt(rules.SecondBlockedWallRatio * last), secondJail + 1, last - 2);
                if (path[blocked2].Role == ZoneRole.Normal)
                {
                    path[blocked2].Role = ZoneRole.BlockedWall;
                    SetArena(path, blocked2 + 1);
                }
            }

            SetArena(path, last - 1);
        }

        private static void SetArena(List<Zone> path, int index)
        {
            if (index > 0 && index < path.Count && path[index].Role == ZoneRole.Normal)
            {
                path[index].Role = ZoneRole.Arena;
            }
        }

        // 잔가지: 보통·전투장 구역에서만, 연달아 붙은 두 메인 구역에서는 한 번만, 1~2칸짜리 막다른 길.
        // plan.Branches의 각 목록은 [갈라진 메인 구역, 잔가지 1, (잔가지 2)] 순서다.
        private static void AddBranches(MapPlan plan, MapRules rules, System.Random rng)
        {
            int want = rng.Next(rules.BranchCount.x, rules.BranchCount.y + 1);
            var candidates = new List<Zone>();
            foreach (Zone zone in plan.MainPath)
            {
                if (zone.Role == ZoneRole.Normal || zone.Role == ZoneRole.Arena)
                {
                    candidates.Add(zone);
                }
            }

            Shuffle(candidates, rng);
            var branchedIndices = new HashSet<int>();

            foreach (Zone parent in candidates)
            {
                if (plan.Branches.Count >= want)
                {
                    break;
                }

                if (branchedIndices.Contains(parent.MainIndex - 1) || branchedIndices.Contains(parent.MainIndex + 1))
                {
                    continue;
                }

                Zone first = PickFreeNeighbor(plan, parent.Cell, rng);
                if (first == null)
                {
                    continue;
                }

                int branchId = plan.Branches.Count;
                var chain = new List<Zone> { parent, first };
                MarkBranch(first, branchId);

                int length = rng.Next(rules.BranchLength.x, rules.BranchLength.y + 1);
                if (length >= 2)
                {
                    Zone second = PickFreeNeighbor(plan, first.Cell, rng);
                    if (second != null)
                    {
                        MarkBranch(second, branchId);
                        chain.Add(second);
                    }
                }

                plan.Branches.Add(chain);
                branchedIndices.Add(parent.MainIndex);
            }
        }

        private static void MarkBranch(Zone zone, int branchId)
        {
            zone.Role = ZoneRole.Branch;
            zone.BranchId = branchId;
        }

        private static Zone PickFreeNeighbor(MapPlan plan, Vector2Int cell, System.Random rng)
        {
            var free = new List<Zone>();
            foreach (Dir dir in Dirs.All)
            {
                Zone next = plan.ZoneAt(cell + dir.Offset());
                if (next != null && !next.Used)
                {
                    free.Add(next);
                }
            }

            return free.Count == 0 ? null : free[rng.Next(free.Count)];
        }

        // 메인 길에서 정해진 횟수만큼 한 단씩 오르내린다. 입구 바로 다음과 막힌 벽 경계에서는 바꾸지 않는다.
        private static void AssignLevels(MapPlan plan, MapRules rules, System.Random rng)
        {
            List<Zone> path = plan.MainPath;
            var edges = new List<int>();
            for (int i = 1; i < path.Count - 1; i++)
            {
                if (path[i].Role != ZoneRole.BlockedWall)
                {
                    edges.Add(i);   // i번 구역 → i+1번 구역 경계
                }
            }

            Shuffle(edges, rng);
            int changes = Mathf.Min(edges.Count, rng.Next(rules.LevelChanges.x, rules.LevelChanges.y + 1));
            var changeEdges = new HashSet<int>(edges.GetRange(0, changes));

            int level = 0;
            for (int i = 0; i < path.Count; i++)
            {
                path[i].Level = level;
                if (!changeEdges.Contains(i) || rules.MaxLevel == 0)
                {
                    continue;
                }

                int step = level == 0 ? 1 : level == rules.MaxLevel ? -1 : (rng.Next(2) == 0 ? -1 : 1);
                level += step;
            }

            foreach (List<Zone> chain in plan.Branches)
            {
                for (int i = 1; i < chain.Count; i++)
                {
                    int previous = chain[i - 1].Level;
                    int next = previous;
                    if (rng.NextDouble() < rules.BranchLevelChangeChance)
                    {
                        next = previous + (rng.Next(2) == 0 ? -1 : 1);
                        next = Mathf.Clamp(next, 0, rules.MaxLevel);
                    }

                    chain[i].Level = next;
                }
            }
        }

        private static void CreateOpenings(MapPlan plan, MapRules rules, System.Random rng)
        {
            for (int i = 0; i + 1 < plan.MainPath.Count; i++)
            {
                bool gimmick = plan.MainPath[i].Role == ZoneRole.BlockedWall;
                Connect(plan.MainPath[i], plan.MainPath[i + 1], rules, rng, gimmick);
            }

            foreach (List<Zone> chain in plan.Branches)
            {
                for (int i = 0; i + 1 < chain.Count; i++)
                {
                    Connect(chain[i], chain[i + 1], rules, rng, false);
                }
            }
        }

        private static void Connect(Zone a, Zone b, MapRules rules, System.Random rng, bool gimmick)
        {
            Dir dir = DirBetween(a.Cell, b.Cell);
            int maxWidth = Mathf.Min(rules.OpeningWidth.y, rules.ZoneTiles);
            int width = gimmick
                ? Mathf.Min(rules.GimmickOpeningWidth, rules.ZoneTiles)
                : rng.Next(Mathf.Min(rules.OpeningWidth.x, maxWidth), maxWidth + 1);
            var opening = new Opening
            {
                Width = width,
                Start = rng.Next(0, rules.ZoneTiles - width + 1),
                Gimmick = gimmick,
            };
            a.Openings[(int)dir] = opening;
            b.Openings[(int)dir.Opposite()] = opening;
        }

        public static Dir DirBetween(Vector2Int from, Vector2Int to)
        {
            Vector2Int d = to - from;
            if (d.y > 0) return Dir.N;
            if (d.x > 0) return Dir.E;
            if (d.y < 0) return Dir.S;
            return Dir.W;
        }

        private static bool Fits(int x, int width) => x >= 0 && x < width;

        public static int PickWeighted(IReadOnlyList<float> weights, System.Random rng)
        {
            float total = 0f;
            foreach (float w in weights)
            {
                total += Mathf.Max(0f, w);
            }

            float roll = (float)rng.NextDouble() * total;
            for (int i = 0; i < weights.Count; i++)
            {
                roll -= Mathf.Max(0f, weights[i]);
                if (roll < 0f)
                {
                    return i;
                }
            }

            return weights.Count - 1;
        }

        public static void Shuffle<T>(IList<T> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
