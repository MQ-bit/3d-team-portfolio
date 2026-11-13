using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Generation
{
    /// <summary>
    /// 문자 격자. [x, y]이고 y는 북쪽(+Z)으로 커진다. 텍스트의 첫 줄이 북쪽 끝이다.
    /// </summary>
    public sealed class CharGrid
    {
        private readonly char[,] _cells;

        public CharGrid(int width, int height)
        {
            _cells = new char[width, height];
        }

        public int Width => _cells.GetLength(0);
        public int Height => _cells.GetLength(1);

        public char this[int x, int y]
        {
            get => _cells[x, y];
            set => _cells[x, y] = value;
        }

        public static CharGrid FromLines(IReadOnlyList<string> lines)
        {
            var grid = new CharGrid(lines[0].Length, lines.Count);
            for (int row = 0; row < lines.Count; row++)
            {
                for (int x = 0; x < lines[row].Length; x++)
                {
                    grid[x, lines.Count - 1 - row] = lines[row][x];
                }
            }

            return grid;
        }

        /// <summary>위에서 봤을 때 시계 방향으로 90°씩 quarterTurns번 돌리고, mirror면 좌우를 뒤집는다.</summary>
        public CharGrid Transformed(int quarterTurns, bool mirror)
        {
            CharGrid result = this;
            for (int i = 0; i < ((quarterTurns % 4) + 4) % 4; i++)
            {
                result = result.RotatedClockwise();
            }

            return mirror ? result.Mirrored() : result.Copy();
        }

        private CharGrid RotatedClockwise()
        {
            var rotated = new CharGrid(Height, Width);
            for (int x = 0; x < Width; x++)
            {
                for (int y = 0; y < Height; y++)
                {
                    rotated[y, Width - 1 - x] = _cells[x, y];
                }
            }

            return rotated;
        }

        private CharGrid Mirrored()
        {
            var mirrored = new CharGrid(Width, Height);
            for (int x = 0; x < Width; x++)
            {
                for (int y = 0; y < Height; y++)
                {
                    mirrored[Width - 1 - x, y] = _cells[x, y];
                }
            }

            return mirrored;
        }

        private CharGrid Copy()
        {
            var copy = new CharGrid(Width, Height);
            for (int x = 0; x < Width; x++)
            {
                for (int y = 0; y < Height; y++)
                {
                    copy[x, y] = _cells[x, y];
                }
            }

            return copy;
        }
    }

    public sealed class TemplateEntry
    {
        public string Name;
        public float Weight = 1f;
        /// <summary>전투장에서 쓸 비중 (덩어리). 적지 않으면 Weight와 같다.</summary>
        public float ArenaWeight = -1f;
        public readonly List<ZoneRole> Roles = new List<ZoneRole>();
        public CharGrid Grid;

        public float WeightFor(ZoneRole role) => role == ZoneRole.Arena && ArenaWeight >= 0f ? ArenaWeight : Weight;
    }

    /// <summary>
    /// 구역 템플릿과 덩어리를 텍스트에서 읽는다. 형식:
    /// <code>
    /// @template 이름        (또는 @chunk 이름)
    /// roles: Normal, Arena  (템플릿만. 없으면 Normal)
    /// weight: 2
    /// arena: 4              (덩어리만, 전투장 비중)
    /// .....                 (격자. 첫 줄이 북쪽)
    /// </code>
    /// 기호: . 바닥, # 막힘, 1 반반, ^ 단상, c 기둥, b 낮은 벽, r 잔해, ? 덩어리 자리(3×3), S 시작, J 감옥, E 탈출.
    /// </summary>
    public sealed class ZoneTemplateSet
    {
        public readonly List<TemplateEntry> Templates = new List<TemplateEntry>();
        public readonly List<TemplateEntry> Chunks = new List<TemplateEntry>();

        public static ZoneTemplateSet Parse(string text)
        {
            var set = new ZoneTemplateSet();
            TemplateEntry current = null;
            var gridLines = new List<string>();

            void Flush()
            {
                if (current != null && gridLines.Count > 0)
                {
                    current.Grid = CharGrid.FromLines(gridLines);
                    if (current.Roles.Count == 0)
                    {
                        current.Roles.Add(ZoneRole.Normal);
                    }
                }

                gridLines.Clear();
                current = null;
            }

            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("//"))
                {
                    continue;
                }

                if (line.StartsWith("@"))
                {
                    Flush();
                    string[] head = line.Substring(1).Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
                    current = new TemplateEntry { Name = head.Length > 1 ? head[1] : "?" };
                    (head[0] == "chunk" ? set.Chunks : set.Templates).Add(current);
                    continue;
                }

                if (current == null)
                {
                    continue;
                }

                int colon = line.IndexOf(':');
                if (colon > 0)
                {
                    string key = line.Substring(0, colon).Trim();
                    string value = line.Substring(colon + 1).Trim();
                    switch (key)
                    {
                        case "weight":
                            current.Weight = float.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                            break;
                        case "arena":
                            current.ArenaWeight = float.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                            break;
                        case "roles":
                            foreach (string role in value.Split(','))
                            {
                                if (Enum.TryParse(role.Trim(), out ZoneRole parsed))
                                {
                                    current.Roles.Add(parsed);
                                }
                            }

                            break;
                    }

                    continue;
                }

                gridLines.Add(line);
            }

            Flush();
            set.Templates.RemoveAll(t => t.Grid == null);
            set.Chunks.RemoveAll(t => t.Grid == null);
            return set;
        }

        /// <summary>역할에 맞는 템플릿. 잔가지·막힌 벽 구역은 보통 템플릿을 쓰고, 맞는 게 없으면 보통 템플릿으로 대신한다.</summary>
        public TemplateEntry PickTemplate(ZoneRole role, int size, System.Random rng)
        {
            ZoneRole lookup = role == ZoneRole.Branch || role == ZoneRole.BlockedWall ? ZoneRole.Normal : role;
            TemplateEntry picked = Pick(Templates, t => t.Roles.Contains(lookup) && t.Grid.Width == size && t.Grid.Height == size, lookup, rng);
            return picked ?? Pick(Templates, t => t.Roles.Contains(ZoneRole.Normal) && t.Grid.Width == size, ZoneRole.Normal, rng);
        }

        public TemplateEntry PickChunk(ZoneRole role, int width, int height, System.Random rng)
        {
            return Pick(Chunks, c => (c.Grid.Width == width && c.Grid.Height == height) || (c.Grid.Width == height && c.Grid.Height == width), role, rng);
        }

        private static TemplateEntry Pick(List<TemplateEntry> entries, Predicate<TemplateEntry> match, ZoneRole role, System.Random rng)
        {
            var pool = new List<TemplateEntry>();
            var weights = new List<float>();
            foreach (TemplateEntry entry in entries)
            {
                if (match(entry) && entry.WeightFor(role) > 0f)
                {
                    pool.Add(entry);
                    weights.Add(entry.WeightFor(role));
                }
            }

            return pool.Count == 0 ? null : pool[LayoutPlanner.PickWeighted(weights, rng)];
        }
    }
}
