using UnityEngine;

namespace BoneBreaker.Generation
{
    /// <summary>
    /// 생성 결과를 위에서 본 칸 색칠 그림으로 만든다. 메시 없이 규칙만 빠르게 확인할 때 쓴다.
    /// 어두울수록 낮고 밝을수록 높다. 노랑 = 계단, 초록 = 시작, 파랑 = 감옥, 빨강 = 탈출, 보라 테두리 = 잔가지, 주황 테두리 = 전투장.
    /// </summary>
    public static class MapPreview
    {
        private const int Pixels = 12;

        private static readonly Color Background = new Color(0.08f, 0.08f, 0.1f);
        private static readonly Color[] LevelColors =
        {
            new Color(0.35f, 0.35f, 0.38f),
            new Color(0.55f, 0.55f, 0.58f),
            new Color(0.78f, 0.78f, 0.8f),
            new Color(0.95f, 0.95f, 0.97f),
        };

        public static Texture2D Render(MapPlan plan)
        {
            int width = plan.TilesX * Pixels;
            int height = plan.TilesY * Pixels;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            var pixels = new Color[width * height];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = Background;
            }

            for (int x = 0; x < plan.TilesX; x++)
            {
                for (int y = 0; y < plan.TilesY; y++)
                {
                    Tile tile = plan.Tiles[x, y];
                    if (!tile.Walkable)
                    {
                        continue;
                    }

                    Color color = LevelColors[Mathf.Clamp(tile.Level, 0, LevelColors.Length - 1)];
                    if (tile.Kind == TileKind.Stairs)
                    {
                        color = new Color(0.95f, 0.8f, 0.2f);
                    }

                    Fill(pixels, width, x * Pixels + 1, y * Pixels + 1, Pixels - 2, Pixels - 2, color);
                    DrawProp(pixels, width, x, y, tile);
                    if (tile.Kind == TileKind.Stairs)
                    {
                        DrawStairsArrow(pixels, width, x, y, tile.StairsDir);
                    }

                    // 이어지지 않은 면은 검은 선 (벽·난간)
                    foreach (Dir dir in Dirs.All)
                    {
                        if (!plan.CanWalk(new Vector2Int(x, y), dir) && !tile.Blocked)
                        {
                            DrawEdge(pixels, width, x, y, dir, Color.black);
                        }
                    }
                }
            }

            foreach (Zone zone in plan.Zones)
            {
                if (zone.Role == ZoneRole.Branch || zone.Role == ZoneRole.Arena)
                {
                    DrawZoneFrame(pixels, width, plan, zone, zone.Role == ZoneRole.Branch ? new Color(0.7f, 0.3f, 0.9f) : new Color(1f, 0.5f, 0.1f));
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        public static void Save(MapPlan plan, string path)
        {
            Texture2D texture = Render(plan);
            System.IO.File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }

        private static void DrawProp(Color[] pixels, int width, int x, int y, Tile tile)
        {
            Color? color = null;
            int size = 4;
            switch (tile.Prop)
            {
                case Prop.Pillar: color = new Color(0.15f, 0.15f, 0.15f); break;
                case Prop.Barrier: color = new Color(0.45f, 0.3f, 0.15f); size = 6; break;
                case Prop.Rubble: color = new Color(0.4f, 0.32f, 0.25f); size = 8; break;
                case Prop.Start: color = new Color(0.2f, 0.85f, 0.3f); size = 8; break;
                case Prop.Jail: color = new Color(0.25f, 0.45f, 1f); size = 8; break;
                case Prop.Escape: color = new Color(0.95f, 0.2f, 0.2f); size = 8; break;
            }

            if (color.HasValue)
            {
                int offset = (Pixels - size) / 2;
                Fill(pixels, width, x * Pixels + offset, y * Pixels + offset, size, size, color.Value);
            }
        }

        private static void DrawStairsArrow(Color[] pixels, int width, int x, int y, Dir dir)
        {
            Vector2Int o = dir.Offset();
            int cx = x * Pixels + Pixels / 2;
            int cy = y * Pixels + Pixels / 2;
            for (int i = -3; i <= 4; i++)
            {
                Set(pixels, width, cx + o.x * i, cy + o.y * i, Color.black);
            }
        }

        private static void DrawEdge(Color[] pixels, int width, int x, int y, Dir dir, Color color)
        {
            int px = x * Pixels;
            int py = y * Pixels;
            switch (dir)
            {
                case Dir.N: Fill(pixels, width, px, py + Pixels - 2, Pixels, 2, color); break;
                case Dir.S: Fill(pixels, width, px, py, Pixels, 2, color); break;
                case Dir.E: Fill(pixels, width, px + Pixels - 2, py, 2, Pixels, color); break;
                default: Fill(pixels, width, px, py, 2, Pixels, color); break;
            }
        }

        private static void DrawZoneFrame(Color[] pixels, int width, MapPlan plan, Zone zone, Color color)
        {
            int size = plan.ZoneTiles * Pixels;
            int px = zone.Cell.x * size;
            int py = zone.Cell.y * size;
            Fill(pixels, width, px, py, size, 1, color);
            Fill(pixels, width, px, py + size - 1, size, 1, color);
            Fill(pixels, width, px, py, 1, size, color);
            Fill(pixels, width, px + size - 1, py, 1, size, color);
        }

        private static void Fill(Color[] pixels, int width, int x, int y, int w, int h, Color color)
        {
            for (int i = x; i < x + w; i++)
            {
                for (int j = y; j < y + h; j++)
                {
                    Set(pixels, width, i, j, color);
                }
            }
        }

        private static void Set(Color[] pixels, int width, int x, int y, Color color)
        {
            int index = y * width + x;
            if (x >= 0 && x < width && index >= 0 && index < pixels.Length)
            {
                pixels[index] = color;
            }
        }
    }
}
