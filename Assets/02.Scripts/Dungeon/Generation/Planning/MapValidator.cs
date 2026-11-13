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

            report.Ok = true;
            return report;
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
