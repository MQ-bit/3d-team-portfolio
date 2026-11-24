using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BoneBreaker.EditorTools
{
    /// <summary>
    /// 철창 벽 모델(wall_gated)을 벽틀과 창살 두 메시로 나눠 04.Art/Meshes에 저장한다 (11/24).
    /// 원본 모델은 벽틀·창살이 한 메시라서 창살만 움직일 수 없고, 게임 중에는 메시를 읽을 수 없게 들여와 있어 에디터에서 미리 나눈다.
    /// 막힌 벽(GimmickWall)과 감옥 문(Jail) 프리팹이 나눈 메시를 쓰고, 창살만 바닥으로 내려간다 (GateBars).
    /// 창살 판정: 이어진 조각마다 크기를 재서, 가늘고(가장 짧은 변이 긴 변의 ThinRatio 미만) 긴(모델 크기의 LongRatio 이상) 조각을 창살로 본다.
    /// </summary>
    public static class GateMeshSplitter
    {
        private const string SourcePath = "Assets/08.Assets/Dungeon_Pack/Assets/fbx(unity)/wall_gated.fbx";
        private const string FramePath = "Assets/04.Art/Meshes/Gate_Frame.asset";
        private const string BarsPath = "Assets/04.Art/Meshes/Gate_Bars.asset";
        private const float ThinRatio = 0.1f;
        private const float LongRatio = 0.25f;

        [MenuItem("BoneBreaker/Dungeon/철창 벽 메시 나누기")]
        public static void Split()
        {
            Mesh source = LoadMesh(SourcePath);
            if (source == null)
            {
                Debug.LogError($"[GateMeshSplitter] 원본 모델을 찾지 못했습니다: {SourcePath}");
                return;
            }

            Vector3[] vertices = source.vertices;
            int[] triangles = source.triangles;
            int[] island = FindIslands(vertices, triangles, out int islandCount);

            var bounds = new Bounds[islandCount];
            bool[] started = new bool[islandCount];
            for (int i = 0; i < vertices.Length; i++)
            {
                int id = island[i];
                if (id < 0)
                {
                    continue;
                }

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

            float modelSize = MaxComponent(source.bounds.size);
            bool[] isBar = new bool[islandCount];
            int barCount = 0;
            for (int i = 0; i < islandCount; i++)
            {
                Vector3 size = bounds[i].size;
                float longest = MaxComponent(size);
                float shortest = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
                isBar[i] = longest >= modelSize * LongRatio && shortest < longest * ThinRatio;
                if (isBar[i])
                {
                    barCount++;
                }
            }

            var frameTris = new List<int>();
            var barTris = new List<int>();
            for (int t = 0; t < triangles.Length; t += 3)
            {
                List<int> target = isBar[island[triangles[t]]] ? barTris : frameTris;
                target.Add(triangles[t]);
                target.Add(triangles[t + 1]);
                target.Add(triangles[t + 2]);
            }

            Save(Build(source, frameTris, "Gate_Frame"), FramePath);
            Save(Build(source, barTris, "Gate_Bars"), BarsPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[GateMeshSplitter] 창살 {barCount}개 / 나머지 {islandCount - barCount}개 조각으로 나눴습니다.");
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
                var rounded = Vector3Int.RoundToInt(vertices[i] * 1e6f);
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

        // 쓰는 꼭짓점만 남겨 새 메시를 만든다 (안 쓰는 꼭짓점이 남으면 크기가 원본 전체로 잡힌다)
        private static Mesh Build(Mesh source, List<int> triangles, string name)
        {
            Vector3[] vertices = source.vertices;
            Vector3[] normals = source.normals;
            Vector4[] tangents = source.tangents;
            Vector2[] uv = source.uv;
            Color[] colors = source.colors;

            var remap = new Dictionary<int, int>();
            var used = new List<int>();
            int[] newTriangles = new int[triangles.Count];
            for (int i = 0; i < triangles.Count; i++)
            {
                if (!remap.TryGetValue(triangles[i], out int index))
                {
                    index = used.Count;
                    remap[triangles[i]] = index;
                    used.Add(triangles[i]);
                }

                newTriangles[i] = index;
            }

            var mesh = new Mesh { name = name };
            mesh.vertices = Pick(vertices, used);
            mesh.normals = Pick(normals, used);
            mesh.tangents = Pick(tangents, used);
            mesh.uv = Pick(uv, used);
            mesh.colors = Pick(colors, used);
            mesh.triangles = newTriangles;
            mesh.RecalculateBounds();
            mesh.Optimize();
            mesh.UploadMeshData(false);
            return mesh;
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

        private static T[] Pick<T>(T[] source, List<int> used)
        {
            if (source == null || source.Length == 0)
            {
                return System.Array.Empty<T>();
            }

            var result = new T[used.Count];
            for (int i = 0; i < used.Count; i++)
            {
                result[i] = source[used[i]];
            }

            return result;
        }

        private static float MaxComponent(Vector3 v) => Mathf.Max(v.x, Mathf.Max(v.y, v.z));
    }
}
