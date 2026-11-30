using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Generation
{
    /// <summary>격자 방향. 숫자 순서가 시계 방향이라 회전 계산에 쓴다. N = +Z(앞), E = +X.</summary>
    public enum Dir { N = 0, E = 1, S = 2, W = 3 }

    public static class Dirs
    {
        public static readonly Dir[] All = { Dir.N, Dir.E, Dir.S, Dir.W };

        public static Vector2Int Offset(this Dir dir)
        {
            switch (dir)
            {
                case Dir.N: return new Vector2Int(0, 1);
                case Dir.E: return new Vector2Int(1, 0);
                case Dir.S: return new Vector2Int(0, -1);
                default: return new Vector2Int(-1, 0);
            }
        }

        public static Vector3 World(this Dir dir)
        {
            Vector2Int o = dir.Offset();
            return new Vector3(o.x, 0f, o.y);
        }

        public static Dir Opposite(this Dir dir) => (Dir)(((int)dir + 2) % 4);

        /// <summary>+Z가 이 방향을 보게 하는 Y 회전.</summary>
        public static float Yaw(this Dir dir) => (int)dir * 90f;

        public static bool IsVertical(this Dir dir) => dir == Dir.N || dir == Dir.S;
    }

    public enum ZoneRole { None, Normal, Start, Jail, BlockedWall, Arena, Escape, Branch }

    /// <summary>두 구역 사이의 열린 면. 경계를 따라 Start칸부터 Width칸이 열린다. 양쪽 구역이 같은 객체를 공유한다.</summary>
    public sealed class Opening
    {
        public int Start;
        public int Width;
        /// <summary>막힌 벽 기믹 자리 (JH27). 지금은 길로 치고 부서진 벽 모양만 둔다.</summary>
        public bool Gimmick;
    }

    /// <summary>큰 격자의 한 칸 (20m 구역).</summary>
    public sealed class Zone
    {
        public Vector2Int Cell;
        public ZoneRole Role = ZoneRole.None;
        /// <summary>메인 길 순서 (0 = 입구). 잔가지는 -1.</summary>
        public int MainIndex = -1;
        public int BranchId = -1;
        /// <summary>넓은 방(MapPlan.Halls) 번호. 같은 번호 구역끼리는 경계 전체가 열려 한 방처럼 보인다. 아니면 -1.</summary>
        public int HallId = -1;
        /// <summary>열린 면끼리 잇는 길만 남긴 좁은 통로 구역 (MapRules.CorridorChance).</summary>
        public bool Corridor;
        public int Level;
        public readonly Opening[] Openings = new Opening[4];

        public bool Used => Role != ZoneRole.None;
        public bool IsMain => MainIndex >= 0;
    }

    public enum TileKind { Solid, Floor, Stairs }

    public enum Prop { None, Pillar, Rubble, Barrier, Start, Jail, Escape }

    /// <summary>4m 타일 하나. 계단은 Level 높이에서 StairsDir 쪽으로 한 단 올라간다.</summary>
    public struct Tile
    {
        public TileKind Kind;
        public int Level;
        public Dir StairsDir;
        public Prop Prop;
        public Dir PropDir;

        public bool Walkable => Kind != TileKind.Solid;
        /// <summary>지나갈 수 없는 소품이 있는 칸. 기둥은 칸 가운데만 막아서 돌아갈 수 있다.</summary>
        public bool Blocked => Kind == TileKind.Solid || Prop == Prop.Rubble || Prop == Prop.Barrier;
    }

    /// <summary>생성 결과 데이터. 메시를 만들기 전 단계까지는 이것만 다룬다.</summary>
    public sealed class MapPlan
    {
        public readonly int Seed;
        public readonly int ZonesX;
        public readonly int ZonesY;
        public readonly int ZoneTiles;
        public readonly Zone[,] Zones;
        public readonly List<Zone> MainPath = new List<Zone>();
        public readonly List<List<Zone>> Branches = new List<List<Zone>>();
        /// <summary>넓은 방마다 묶인 구역들 (직사각형). 메인 길 구역과 메인 길 밖에서 끌어온 구역(Role Branch, BranchId -1)이 섞인다.</summary>
        public readonly List<List<Zone>> Halls = new List<List<Zone>>();
        public Tile[,] Tiles;

        public MapPlan(int seed, int zonesX, int zonesY, int zoneTiles)
        {
            Seed = seed;
            ZonesX = zonesX;
            ZonesY = zonesY;
            ZoneTiles = zoneTiles;
            Zones = new Zone[zonesX, zonesY];
            for (int x = 0; x < zonesX; x++)
            {
                for (int y = 0; y < zonesY; y++)
                {
                    Zones[x, y] = new Zone { Cell = new Vector2Int(x, y) };
                }
            }
        }

        public int TilesX => ZonesX * ZoneTiles;
        public int TilesY => ZonesY * ZoneTiles;

        public bool InZones(Vector2Int cell) => cell.x >= 0 && cell.y >= 0 && cell.x < ZonesX && cell.y < ZonesY;
        public bool InTiles(Vector2Int tile) => tile.x >= 0 && tile.y >= 0 && tile.x < TilesX && tile.y < TilesY;

        public Zone ZoneAt(Vector2Int cell) => InZones(cell) ? Zones[cell.x, cell.y] : null;
        public Zone ZoneOfTile(Vector2Int tile) => Zones[tile.x / ZoneTiles, tile.y / ZoneTiles];

        public ref Tile TileAt(Vector2Int tile) => ref Tiles[tile.x, tile.y];

        /// <summary>
        /// 두 이웃 타일 사이가 경계 벽 없이 이어져 있는지 (높이는 따지지 않는다).
        /// 같은 구역이면 항상 열려 있고, 다른 구역이면 둘 사이 열린 면의 범위 안일 때만 열려 있다.
        /// </summary>
        public bool IsOpenEdge(Vector2Int tile, Dir dir)
        {
            Vector2Int next = tile + dir.Offset();
            if (!InTiles(next))
            {
                return false;
            }

            Zone a = ZoneOfTile(tile);
            Zone b = ZoneOfTile(next);
            if (a == b)
            {
                return true;
            }

            Opening opening = a.Openings[(int)dir];
            if (opening == null)
            {
                return false;
            }

            int along = dir.IsVertical() ? tile.x % ZoneTiles : tile.y % ZoneTiles;
            return along >= opening.Start && along < opening.Start + opening.Width;
        }

        /// <summary>두 이웃 타일 사이를 걸어서 오갈 수 있는지 (높이·계단·소품 포함).</summary>
        public bool CanWalk(Vector2Int from, Dir dir)
        {
            Vector2Int to = from + dir.Offset();
            if (!InTiles(to) || !IsOpenEdge(from, dir))
            {
                return false;
            }

            Tile a = Tiles[from.x, from.y];
            Tile b = Tiles[to.x, to.y];
            if (a.Blocked || b.Blocked)
            {
                return false;
            }

            return ExitLevel(a, dir) == EntryLevel(b, dir.Opposite());
        }

        /// <summary>타일의 dir 쪽 가장자리 바닥 높이(층). 계단은 올라가는 쪽이 한 단 높다. 계단 옆면(난간)은 -1.</summary>
        public int EdgeLevel(Vector2Int tile, Dir dir) => ExitLevel(Tiles[tile.x, tile.y], dir);

        // 타일의 dir 쪽 가장자리 높이. 계단은 올라가는 쪽이 한 단 높고, 옆면은 난간이라 막힌다(-1).
        private static int ExitLevel(Tile tile, Dir dir)
        {
            if (tile.Kind != TileKind.Stairs)
            {
                return tile.Level;
            }

            if (dir == tile.StairsDir)
            {
                return tile.Level + 1;
            }

            return dir == tile.StairsDir.Opposite() ? tile.Level : -1;
        }

        private static int EntryLevel(Tile tile, Dir side)
        {
            int level = ExitLevel(tile, side);
            return level < 0 ? -2 : level;
        }

        public Vector2Int FindProp(Prop prop)
        {
            for (int x = 0; x < TilesX; x++)
            {
                for (int y = 0; y < TilesY; y++)
                {
                    if (Tiles[x, y].Prop == prop)
                    {
                        return new Vector2Int(x, y);
                    }
                }
            }

            return new Vector2Int(-1, -1);
        }
    }
}
