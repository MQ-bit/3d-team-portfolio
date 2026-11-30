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

            if (!AssignRoles(plan, rules))
            {
                return null;
            }

            AddHalls(plan, rules, rng);
            MarkCorridors(plan, rules, rng);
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
        // 메인 길은 줄마다 좌우로 꺾여서 순서상 몇 구역 뒤라도 격자에서는 시작 바로 옆일 수 있다.
        // 감옥은 시작에서 격자 거리 MinJailStartZones 이상인 구역까지 뒤로 민다. 막힌 벽 자리까지 밀리면 false (다른 시드).
        private static bool AssignRoles(MapPlan plan, MapRules rules)
        {
            List<Zone> path = plan.MainPath;
            int last = path.Count - 1;
            path[0].Role = ZoneRole.Start;
            path[last].Role = ZoneRole.Escape;

            int firstJail = Mathf.Clamp(Mathf.RoundToInt(rules.FirstJailRatio * last), 1, last - 1);
            firstJail = PushAwayFromStart(path, firstJail, rules.MinJailStartZones);
            int blockedWant = Mathf.RoundToInt(rules.BlockedWallRatio * last);
            if (firstJail >= blockedWant || firstJail > last - 3)
            {
                return false;
            }

            int blocked = Mathf.Clamp(blockedWant, firstJail + 1, last - 2);
            int secondJail = Mathf.Clamp(Mathf.RoundToInt(rules.SecondJailRatio * last), blocked + 1, last - 1);
            secondJail = PushAwayFromStart(path, secondJail, rules.MinJailStartZones);
            if (secondJail >= last)
            {
                return false;
            }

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
            return true;
        }

        // index부터 메인 길을 따라가며 시작 구역과 격자 거리(가로+세로 구역 수)가 minZones 이상인 첫 순번
        private static int PushAwayFromStart(List<Zone> path, int index, int minZones)
        {
            Vector2Int start = path[0].Cell;
            while (index < path.Count - 1)
            {
                Vector2Int cell = path[index].Cell;
                if (Mathf.Abs(cell.x - start.x) + Mathf.Abs(cell.y - start.y) >= minZones)
                {
                    break;
                }

                index++;
            }

            return index;
        }

        private static void SetArena(List<Zone> path, int index)
        {
            if (index > 0 && index < path.Count && path[index].Role == ZoneRole.Normal)
            {
                path[index].Role = ZoneRole.Arena;
            }
        }

        // 넓은 방: 보통·전투장 메인 구역 하나를 기준으로, 그 구역을 품는 직사각형(한 변 2~HallMaxSide구역)을 큰 것부터 찾는다.
        // 직사각형 안 메인 구역은 순서가 끊기지 않고 이어져야 한다 (안 그러면 방이 길을 질러가는 지름길이 된다).
        // 빈 칸은 메인 길 밖 구역(Role Branch, BranchId -1)으로 끌어온다. 다른 넓은 방과는 붙이지 않는다.
        private static void AddHalls(MapPlan plan, MapRules rules, System.Random rng)
        {
            if (rules.HallCount.y <= 0)
            {
                return;
            }

            int want = rng.Next(rules.HallCount.x, rules.HallCount.y + 1);
            var anchors = new List<Zone>();
            foreach (Zone zone in plan.MainPath)
            {
                if (IsHallMain(zone))
                {
                    anchors.Add(zone);
                }
            }

            Shuffle(anchors, rng);
            // 전투장을 먼저 방으로 만든다 (싸움이 넓은 곳에서 나도록)
            anchors.Sort((a, b) => (b.Role == ZoneRole.Arena).CompareTo(a.Role == ZoneRole.Arena));
            var sizes = new List<Vector2Int>();
            for (int w = 2; w <= rules.HallMaxSide; w++)
            {
                for (int h = 2; h <= rules.HallMaxSide; h++)
                {
                    if (w * h <= rules.HallMaxZones)
                    {
                        sizes.Add(new Vector2Int(w, h));
                    }
                }
            }

            foreach (Zone anchor in anchors)
            {
                if (plan.Halls.Count >= want)
                {
                    break;
                }

                if (anchor.HallId >= 0 || NearOtherHall(plan, anchor.MainIndex, rules.HallMinGap))
                {
                    continue;
                }

                // 큰 크기부터, 같은 크기 안에서는 무작위 위치
                Shuffle(sizes, rng);
                sizes.Sort((a, b) => (b.x * b.y).CompareTo(a.x * a.y));
                List<Zone> hall = null;
                foreach (Vector2Int size in sizes)
                {
                    hall = FindHallRect(plan, anchor.Cell, size, rng);
                    if (hall != null)
                    {
                        break;
                    }
                }

                if (hall == null || NearOtherHall(plan, hall, rules.HallMinGap))
                {
                    continue;
                }

                DropCorner(hall, rules, rng);
                int hallId = plan.Halls.Count;
                foreach (Zone zone in hall)
                {
                    zone.HallId = hallId;
                    if (!zone.Used)
                    {
                        zone.Role = ZoneRole.Branch;
                    }
                }

                plan.Halls.Add(hall);
            }
        }

        // 방 안 메인 구역이 이미 있는 방의 메인 구역과 순서로 gap 안쪽이면 붙어 있는 것으로 본다
        private static bool NearOtherHall(MapPlan plan, List<Zone> hall, int gap)
        {
            foreach (Zone zone in hall)
            {
                if (zone.IsMain && NearOtherHall(plan, zone.MainIndex, gap))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool NearOtherHall(MapPlan plan, int mainIndex, int gap)
        {
            foreach (List<Zone> other in plan.Halls)
            {
                foreach (Zone zone in other)
                {
                    if (zone.IsMain && Mathf.Abs(zone.MainIndex - mainIndex) <= gap)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // 직사각형의 모서리 구역 하나(메인 길 밖 구역만)를 빼서 L자 등으로 만든다. 모서리 하나를 빼도 나머지는 이어진다
        private static void DropCorner(List<Zone> hall, MapRules rules, System.Random rng)
        {
            if (hall.Count < 4 || rng.NextDouble() >= rules.HallCornerDropChance)
            {
                return;
            }

            Vector2Int min = hall[0].Cell;
            Vector2Int max = hall[0].Cell;
            foreach (Zone zone in hall)
            {
                min = Vector2Int.Min(min, zone.Cell);
                max = Vector2Int.Max(max, zone.Cell);
            }

            List<Zone> corners = hall.FindAll(z => !z.IsMain && (z.Cell.x == min.x || z.Cell.x == max.x) && (z.Cell.y == min.y || z.Cell.y == max.y));
            if (corners.Count > 0)
            {
                hall.Remove(corners[rng.Next(corners.Count)]);
            }
        }

        // 넓은 방이 아닌 보통 메인 구역 일부를 좁은 통로로 둔다. 방과 통로가 번갈아 나오게 한다
        private static void MarkCorridors(MapPlan plan, MapRules rules, System.Random rng)
        {
            foreach (Zone zone in plan.MainPath)
            {
                zone.Corridor = zone.Role == ZoneRole.Normal && zone.HallId < 0 && rng.NextDouble() < rules.CorridorChance;
            }
        }

        private static bool IsHallMain(Zone zone) => zone.IsMain && (zone.Role == ZoneRole.Normal || zone.Role == ZoneRole.Arena);

        private static List<Zone> FindHallRect(MapPlan plan, Vector2Int anchor, Vector2Int size, System.Random rng)
        {
            var origins = new List<Vector2Int>();
            for (int dx = 0; dx < size.x; dx++)
            {
                for (int dy = 0; dy < size.y; dy++)
                {
                    origins.Add(anchor - new Vector2Int(dx, dy));
                }
            }

            Shuffle(origins, rng);
            foreach (Vector2Int origin in origins)
            {
                List<Zone> zones = HallRect(plan, origin, size);
                if (zones != null)
                {
                    return zones;
                }
            }

            return null;
        }

        private static List<Zone> HallRect(MapPlan plan, Vector2Int origin, Vector2Int size)
        {
            var zones = new List<Zone>();
            int minIndex = int.MaxValue;
            int maxIndex = int.MinValue;
            int mainCount = 0;

            for (int x = origin.x; x < origin.x + size.x; x++)
            {
                for (int y = origin.y; y < origin.y + size.y; y++)
                {
                    Zone zone = plan.ZoneAt(new Vector2Int(x, y));
                    if (zone == null || zone.HallId >= 0 || (zone.Used && !IsHallMain(zone)))
                    {
                        return null;
                    }

                    foreach (Dir dir in Dirs.All)
                    {
                        Zone next = plan.ZoneAt(zone.Cell + dir.Offset());
                        if (next != null && next.HallId >= 0)
                        {
                            return null;
                        }
                    }

                    if (zone.IsMain)
                    {
                        mainCount++;
                        minIndex = Mathf.Min(minIndex, zone.MainIndex);
                        maxIndex = Mathf.Max(maxIndex, zone.MainIndex);
                    }

                    zones.Add(zone);
                }
            }

            return mainCount > 0 && maxIndex - minIndex + 1 == mainCount ? zones : null;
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
                bool insideHall = path[i].HallId >= 0 && path[i].HallId == path[i + 1].HallId;
                if (path[i].Role != ZoneRole.BlockedWall && !insideHall)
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

            // 넓은 방은 한 높이. 메인 길 밖에서 끌어온 구역은 방 안 메인 구역 높이를 따른다
            foreach (List<Zone> hall in plan.Halls)
            {
                int hallLevel = hall.Find(z => z.IsMain).Level;
                foreach (Zone zone in hall)
                {
                    zone.Level = hallLevel;
                }
            }

            // 잔가지는 갈라진 구역과 같은 높이 (11/25: 계단을 올랐는데 막다른 길이면 안 된다)
            foreach (List<Zone> chain in plan.Branches)
            {
                for (int i = 1; i < chain.Count; i++)
                {
                    chain[i].Level = chain[i - 1].Level;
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

            // 넓은 방 안 이웃 구역끼리는 경계 전체를 연다 (벽이 없어 한 방이 된다)
            foreach (List<Zone> hall in plan.Halls)
            {
                foreach (Zone zone in hall)
                {
                    foreach (Dir dir in new[] { Dir.N, Dir.E })
                    {
                        Zone next = plan.ZoneAt(zone.Cell + dir.Offset());
                        if (next == null || next.HallId != zone.HallId)
                        {
                            continue;
                        }

                        var opening = new Opening { Start = 0, Width = rules.ZoneTiles };
                        zone.Openings[(int)dir] = opening;
                        next.Openings[(int)dir.Opposite()] = opening;
                    }
                }
            }
        }

        private static void Connect(Zone a, Zone b, MapRules rules, System.Random rng, bool gimmick)
        {
            Dir dir = DirBetween(a.Cell, b.Cell);
            int maxWidth = Mathf.Min(rules.OpeningWidth.y, rules.ZoneTiles);
            int width = gimmick
                ? rng.Next(Mathf.Clamp(rules.GimmickOpeningWidth.x, 1, rules.ZoneTiles), Mathf.Clamp(rules.GimmickOpeningWidth.y, rules.GimmickOpeningWidth.x, rules.ZoneTiles) + 1)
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
