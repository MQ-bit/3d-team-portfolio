using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BoneBreaker.EditorTools
{
    /// <summary>
    /// 출입문 모델(wall_doorway)의 문 구멍에 꼭 맞는 창살 메시를 만들어 04.Art/Meshes/Gate_DoorBars.asset에 저장한다 (11/25).
    /// 11/24에는 철창 벽 모델(wall_gated)을 벽틀·창살로 나눠 썼는데, 그 모델은 창문형이라 창살 밑에 턱(약 0.6m)이 남아
    /// 창살을 치워도 문 아래가 막혀 보였다. 그래서 문틀은 바닥까지 뚫린 wall_doorway를 그대로 쓰고,
    /// 창살만 wall_gated의 창살 모양·간격을 본떠 문 구멍 크기에 맞춰 새로 만든다.
    /// - 세로 창살: wall_gated 창살 중 문 구멍 안에 들어가는 것만 남겨 바닥부터 문 구멍 위쪽(아치)까지 늘린다.
    /// - 가로 창살: wall_gated 가로 창살 높이·간격을 그대로 쓰되 바닥 쪽으로 같은 간격만큼 더 채우고, 그 높이의 문 폭에 맞춰 자른다.
    /// 문 구멍은 모델을 앞에서 본 모양(삼각형을 앞쪽으로 눌러 본 것)에서 재므로, 문 모델이 바뀌어도 이 메뉴만 다시 누르면 된다.
    ///
    /// 창살 판 (11/26, Gate_PanelBars.asset): 문틀 없이 벽 한 칸(wall_gated 폭·높이) 전체를 바닥부터 벽 꼭대기까지 막는 창살.
    /// 습격 방 출구(RaidGate)와 막힌 벽(GimmickWall)이 칸마다 이어 붙여 쓴다. wall_gated 그대로는 창살 밑에 턱이 남아 어색해서 새로 만든다.
    /// 이어 붙였을 때 이음새가 보이지 않게: 세로 창살은 양 끝에서 반 간격 떨어뜨려 고르게 놓고(칸 사이도 같은 간격),
    /// 가로 창살은 칸 폭 끝까지 정확히 채운다 (옆 칸 가로 창살과 맞닿아 한 줄로 보인다).
    /// </summary>
    public static class GateBarsBuilder
    {
        private const string GatedPath = "Assets/08.Assets/Dungeon_Pack/Assets/fbx(unity)/wall_gated.fbx";
        private const string DoorwayPath = "Assets/08.Assets/Dungeon_Pack/Assets/fbx(unity)/wall_doorway.fbx";
        private const string OutputPath = "Assets/04.Art/Meshes/Gate_DoorBars.asset";
        private const string PanelPath = "Assets/04.Art/Meshes/Gate_PanelBars.asset";

        // 창살 판정: 가늘고(가장 짧은 변이 긴 변의 ThinRatio 미만) 긴(모델 크기의 LongRatio 이상) 조각
        private const float ThinRatio = 0.1f;
        private const float LongRatio = 0.25f;

        // 문 구멍을 잴 때의 간격과, 창살 끝을 문틀 속에 묻을 깊이 (m)
        private const float ScanStep = 0.01f;
        private const float Embed = 0.05f;

        [MenuItem("BoneBreaker/Dungeon/출입문 창살 메시 만들기")]
        public static void Build()
        {
            Mesh gated = LoadMesh(GatedPath);
            Mesh doorway = LoadMesh(DoorwayPath);
            if (gated == null || doorway == null)
            {
                Debug.LogError($"[GateBarsBuilder] 모델을 찾지 못했습니다: {GatedPath} / {DoorwayPath}");
                return;
            }

            var opening = new Opening(doorway);
            if (!opening.IsValid)
            {
                Debug.LogError("[GateBarsBuilder] wall_doorway에서 바닥까지 뚫린 문 구멍을 찾지 못했습니다.");
                return;
            }

            var verticals = new List<Bounds>();
            var horizontals = new List<Bounds>();
            FindBars(gated, verticals, horizontals);
            if (verticals.Count == 0 || horizontals.Count == 0)
            {
                Debug.LogError("[GateBarsBuilder] wall_gated에서 세로·가로 창살을 찾지 못했습니다.");
                return;
            }

            var builder = new BarMeshBuilder(gated);
            int verticalCount = 0;
            foreach (Bounds bar in verticals)
            {
                float x = bar.center.x;
                if (!opening.Contains(x, bar.extents.x))
                {
                    continue;
                }

                float top = opening.TopAt(x) + Embed;
                builder.Add(bar, new Vector3(bar.min.x, 0f, bar.min.z), new Vector3(bar.max.x, top, bar.max.z));
                verticalCount++;
            }

            int horizontalCount = 0;
            foreach (float y in HorizontalHeights(horizontals, opening))
            {
                Bounds bar = horizontals[0];
                float half = bar.extents.y;
                if (!opening.SpanAt(y + half, out float left, out float right) || right - left < bar.size.y * 4f)
                {
                    continue;
                }

                builder.Add(bar, new Vector3(left - Embed, y - half, bar.min.z), new Vector3(right + Embed, y + half, bar.max.z));
                horizontalCount++;
            }

            Save(builder.ToMesh("Gate_DoorBars"), OutputPath);
            BuildPanel(gated, verticals, horizontals);
            AssetDatabase.SaveAssets();
            Debug.Log($"[GateBarsBuilder] 문 구멍 폭 {opening.Right - opening.Left:F2}m, 세로 창살 {verticalCount}개·가로 창살 {horizontalCount}개로 만들었습니다: {OutputPath}");
        }

        // 벽 한 칸 전체를 막는 창살 판. 세로 창살 간격·굵기와 가로 창살 높이 간격은 wall_gated를 따른다
        private static void BuildPanel(Mesh gated, List<Bounds> verticals, List<Bounds> horizontals)
        {
            Bounds model = gated.bounds;
            float left = model.min.x;
            float width = model.size.x;
            float top = model.max.y;

            verticals.Sort((a, b) => a.center.x.CompareTo(b.center.x));
            float spacing = verticals.Count > 1
                ? (verticals[verticals.Count - 1].center.x - verticals[0].center.x) / (verticals.Count - 1)
                : width / 8f;
            int count = Mathf.Max(1, Mathf.RoundToInt(width / spacing));
            float step = width / count;

            var builder = new BarMeshBuilder(gated);
            Bounds vertical = verticals[verticals.Count / 2];
            float half = vertical.extents.x;
            for (int i = 0; i < count; i++)
            {
                float x = left + step * (i + 0.5f);
                builder.Add(vertical, new Vector3(x - half, 0f, vertical.min.z), new Vector3(x + half, top, vertical.max.z));
            }

            var heights = new List<float>();
            foreach (Bounds bar in horizontals)
            {
                heights.Add(bar.center.y);
            }

            heights.Sort();
            float gap = heights.Count > 1 ? (heights[heights.Count - 1] - heights[0]) / (heights.Count - 1) : 0.5f;
            Bounds horizontal = horizontals[0];
            float thick = horizontal.extents.y;
            // 바닥 위 한 간격부터 꼭대기 아래까지 같은 간격으로, 맨 위에는 꼭대기에 붙인 가로 창살 하나
            float start = heights[0] - Mathf.Floor((heights[0] - gap * 0.75f) / gap) * gap;
            for (float y = start; y < top - gap * 0.5f; y += gap)
            {
                builder.Add(horizontal, new Vector3(left, y - thick, horizontal.min.z), new Vector3(left + width, y + thick, horizontal.max.z));
            }

            builder.Add(horizontal, new Vector3(left, top - thick * 2f, horizontal.min.z), new Vector3(left + width, top, horizontal.max.z));
            Save(builder.ToMesh("Gate_PanelBars"), PanelPath);
            Debug.Log($"[GateBarsBuilder] 창살 판 폭 {width:F2}m·높이 {top:F2}m, 세로 창살 {count}개로 만들었습니다: {PanelPath}");
        }

        // wall_gated 가로 창살 높이들 + 같은 간격으로 바닥 쪽을 더 채운 높이 (바닥에서 한 칸 이상 떨어진 것만)
        private static List<float> HorizontalHeights(List<Bounds> horizontals, Opening opening)
        {
            var heights = new List<float>();
            foreach (Bounds bar in horizontals)
            {
                heights.Add(bar.center.y);
            }

            heights.Sort();
            float spacing = heights.Count > 1 ? (heights[heights.Count - 1] - heights[0]) / (heights.Count - 1) : 0.5f;
            for (float y = heights[0] - spacing; y >= spacing; y -= spacing)
            {
                heights.Insert(0, y);
            }

            heights.RemoveAll(y => y >= opening.Top);
            return heights;
        }

        private static void FindBars(Mesh mesh, List<Bounds> verticals, List<Bounds> horizontals)
        {
            Vector3[] vertices = mesh.vertices;
            int[] island = FindIslands(vertices, mesh.triangles, out int count);
            var bounds = new Bounds[count];
            bool[] started = new bool[count];
            for (int i = 0; i < vertices.Length; i++)
            {
                int id = island[i];
                if (!started[id])
                {
                    bounds[id] = new Bounds(vertices[i], Vector3.zero);
                    started[id] = true;
                }
                else
                {
                    bounds[id].Encapsulate(vertices[i]);
                }
            }

            float modelSize = MaxComponent(mesh.bounds.size);
            foreach (Bounds b in bounds)
            {
                Vector3 size = b.size;
                float longest = MaxComponent(size);
                float shortest = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
                if (longest < modelSize * LongRatio || shortest >= longest * ThinRatio)
                {
                    continue;
                }

                (size.y >= size.x ? verticals : horizontals).Add(b);
            }
        }

        private static Mesh LoadMesh(string path)
        {
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset is Mesh mesh)
                {
                    return mesh;
                }
            }

            return null;
        }

        // 같은 위치의 꼭짓점을 하나로 보고 삼각형으로 이어진 조각마다 번호를 붙인다
        private static int[] FindIslands(Vector3[] vertices, int[] triangles, out int count)
        {
            var key = new Dictionary<Vector3Int, int>();
            int[] positionId = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var rounded = Vector3Int.RoundToInt(vertices[i] * 1e5f);
                if (!key.TryGetValue(rounded, out int id))
                {
                    id = key.Count;
                    key[rounded] = id;
                }

                positionId[i] = id;
            }

            int[] parent = new int[key.Count];
            for (int i = 0; i < parent.Length; i++)
            {
                parent[i] = i;
            }

            int Find(int x)
            {
                while (parent[x] != x)
                {
                    parent[x] = parent[parent[x]];
                    x = parent[x];
                }

                return x;
            }

            for (int t = 0; t < triangles.Length; t += 3)
            {
                int a = Find(positionId[triangles[t]]);
                parent[Find(positionId[triangles[t + 1]])] = a;
                parent[Find(positionId[triangles[t + 2]])] = a;
            }

            var rootToIsland = new Dictionary<int, int>();
            int[] island = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                int root = Find(positionId[i]);
                if (!rootToIsland.TryGetValue(root, out int id))
                {
                    id = rootToIsland.Count;
                    rootToIsland[root] = id;
                }

                island[i] = id;
            }

            count = rootToIsland.Count;
            return island;
        }

        private static void Save(Mesh mesh, string path)
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                existing.name = mesh.name;
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(mesh);
                return;
            }

            AssetDatabase.CreateAsset(mesh, path);
        }

        private static float MaxComponent(Vector3 v) => Mathf.Max(v.x, Mathf.Max(v.y, v.z));

        /// <summary>문 모델을 앞에서 본 모양으로 문 구멍(가운데에서 바닥까지 이어진 빈 곳)을 잰다.</summary>
        private sealed class Opening
        {
            private readonly Vector2[] _points;
            private readonly int[] _triangles;
            private readonly Bounds _model;

            public float Left { get; }
            public float Right { get; }
            /// <summary>문 구멍에서 가장 높은 곳 (가운데 기준)</summary>
            public float Top { get; }
            public bool IsValid => Right > Left && Top > 0f;

            public Opening(Mesh mesh)
            {
                _model = mesh.bounds;
                Vector3[] vertices = mesh.vertices;
                _points = new Vector2[vertices.Length];
                for (int i = 0; i < vertices.Length; i++)
                {
                    _points[i] = new Vector2(vertices[i].x, vertices[i].y);
                }

                _triangles = mesh.triangles;
                float floorY = _model.min.y + ScanStep * 5f;
                if (Covered(_model.center.x, floorY))
                {
                    return;
                }

                Left = Edge(_model.center.x, floorY, -1f);
                Right = Edge(_model.center.x, floorY, 1f);
                Top = TopAt(_model.center.x);
            }

            /// <summary>x를 가운데로 하는 반폭 halfWidth짜리 창살이 문 구멍 안에 들어가는지 (바닥 높이 기준)</summary>
            public bool Contains(float x, float halfWidth) => x - halfWidth > Left && x + halfWidth < Right;

            /// <summary>x에서 바닥부터 위로 이어진 빈 곳의 꼭대기 높이</summary>
            public float TopAt(float x)
            {
                float y = _model.min.y + ScanStep * 5f;
                while (y < _model.max.y && !Covered(x, y))
                {
                    y += ScanStep;
                }

                return y - ScanStep;
            }

            /// <summary>높이 y에서 가운데를 포함한 빈 곳의 좌우 끝. 가운데가 막혀 있으면 false</summary>
            public bool SpanAt(float y, out float left, out float right)
            {
                left = right = 0f;
                if (Covered(_model.center.x, y))
                {
                    return false;
                }

                left = Edge(_model.center.x, y, -1f);
                right = Edge(_model.center.x, y, 1f);
                return true;
            }

            private float Edge(float x, float y, float direction)
            {
                while (x > _model.min.x && x < _model.max.x && !Covered(x, y))
                {
                    x += ScanStep * direction;
                }

                return x - ScanStep * direction;
            }

            private bool Covered(float x, float y)
            {
                var p = new Vector2(x, y);
                for (int t = 0; t < _triangles.Length; t += 3)
                {
                    Vector2 a = _points[_triangles[t]];
                    Vector2 b = _points[_triangles[t + 1]];
                    Vector2 c = _points[_triangles[t + 2]];
                    float d = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y);
                    if (Mathf.Abs(d) < 1e-9f)
                    {
                        continue;   // 앞에서 보면 선으로만 보이는 면 (문 안쪽 옆면 등)
                    }

                    float l1 = ((b.y - c.y) * (p.x - c.x) + (c.x - b.x) * (p.y - c.y)) / d;
                    float l2 = ((c.y - a.y) * (p.x - c.x) + (a.x - c.x) * (p.y - c.y)) / d;
                    if (l1 >= 0f && l2 >= 0f && l1 + l2 <= 1f)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>wall_gated 창살 조각(상자)을 새 크기로 늘려 붙여 한 메시로 만든다. 재질·UV는 원본 창살 그대로.</summary>
        private sealed class BarMeshBuilder
        {
            private readonly Vector3[] _vertices;
            private readonly Vector3[] _normals;
            private readonly Vector2[] _uv;
            private readonly int[] _triangles;
            private readonly int[] _island;

            private readonly List<Vector3> _outVertices = new List<Vector3>();
            private readonly List<Vector3> _outNormals = new List<Vector3>();
            private readonly List<Vector2> _outUv = new List<Vector2>();
            private readonly List<int> _outTriangles = new List<int>();

            public BarMeshBuilder(Mesh source)
            {
                _vertices = source.vertices;
                _normals = source.normals;
                _uv = source.uv;
                _triangles = source.triangles;
                _island = FindIslands(_vertices, _triangles, out _);
            }

            /// <summary>source 크기의 창살 조각을 min~max 상자로 늘려 붙인다</summary>
            public void Add(Bounds source, Vector3 min, Vector3 max)
            {
                int island = IslandAt(source);
                var remap = new Dictionary<int, int>();
                for (int t = 0; t < _triangles.Length; t++)
                {
                    int index = _triangles[t];
                    if (_island[index] != island)
                    {
                        continue;
                    }

                    if (!remap.TryGetValue(index, out int mapped))
                    {
                        mapped = _outVertices.Count;
                        remap[index] = mapped;
                        Vector3 v = _vertices[index];
                        _outVertices.Add(new Vector3(
                            Remap(v.x, source.min.x, source.max.x, min.x, max.x),
                            Remap(v.y, source.min.y, source.max.y, min.y, max.y),
                            Remap(v.z, source.min.z, source.max.z, min.z, max.z)));
                        _outNormals.Add(_normals.Length > index ? _normals[index] : Vector3.up);
                        _outUv.Add(_uv.Length > index ? _uv[index] : Vector2.zero);
                    }

                    _outTriangles.Add(mapped);
                }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_outVertices);
                mesh.SetNormals(_outNormals);
                mesh.SetUVs(0, _outUv);
                mesh.SetTriangles(_outTriangles, 0);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                mesh.Optimize();
                mesh.UploadMeshData(false);
                return mesh;
            }

            // 조각 자체의 크기가 bounds와 가장 잘 맞는 조각.
            // 11/25: 예전엔 "bounds 안에서 가운데에 가장 가까운 꼭짓점"으로 골랐더니, 창살 상자 안에 걸친 작은 돌 조각이 대신 뽑혀
            // 세로 창살 두 개 자리에 돌 조각이 들어갔다. 그래서 조각마다 크기를 재서 모서리가 가장 가까운 것을 고른다
            private int IslandAt(Bounds bounds)
            {
                var islandBounds = new Dictionary<int, Bounds>();
                for (int i = 0; i < _vertices.Length; i++)
                {
                    int id = _island[i];
                    if (islandBounds.TryGetValue(id, out Bounds b))
                    {
                        b.Encapsulate(_vertices[i]);
                        islandBounds[id] = b;
                    }
                    else
                    {
                        islandBounds[id] = new Bounds(_vertices[i], Vector3.zero);
                    }
                }

                int best = 0;
                float bestError = float.MaxValue;
                foreach (KeyValuePair<int, Bounds> pair in islandBounds)
                {
                    float error = (pair.Value.min - bounds.min).sqrMagnitude + (pair.Value.max - bounds.max).sqrMagnitude;
                    if (error < bestError)
                    {
                        bestError = error;
                        best = pair.Key;
                    }
                }

                return best;
            }

            private static float Remap(float value, float fromMin, float fromMax, float toMin, float toMax)
            {
                float range = fromMax - fromMin;
                return range < 1e-6f ? (toMin + toMax) * 0.5f : Mathf.Lerp(toMin, toMax, (value - fromMin) / range);
            }
        }
    }
}
