using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BoneBreaker.Enemy.EditorTools
{
    /// <summary>
    /// Minion 꾸밈 부품(등 깃발, 뼈 어깨갑옷) 메시를 코드로 만들어 에셋으로 저장한다.
    /// 해골 팔레트 텍스처(skeleton_texture)의 색 칸을 UV로 찍어 쓰므로 Minion과 같은 재질 하나로 그린다.
    /// 좌표는 모델 기준(x 오른쪽, y 위, z 앞)이고, 원점은 붙일 뼈 위치(Idle 자세)다.
    /// </summary>
    public static class MinionGearMeshBuilder
    {
        private const string Folder = "Assets/04.Art/Enemy/Models/MinionGear";

        // 팔레트 칸 (u 고정, v 위→아래로 밝음→어두움)
        private static readonly Vector2 BoneTop = new Vector2(0.17f, 0.71f);
        private static readonly Vector2 BoneBottom = new Vector2(0.17f, 0.58f);
        private static readonly Vector2 ClothTop = new Vector2(0.94f, 0.735f);
        private static readonly Vector2 ClothBottom = new Vector2(0.94f, 0.56f);
        private static readonly Vector2 LeatherTop = new Vector2(0.69f, 0.95f);
        private static readonly Vector2 LeatherBottom = new Vector2(0.69f, 0.80f);
        private static readonly Vector2 WoodTop = new Vector2(0.94f, 0.93f);
        private static readonly Vector2 WoodBottom = new Vector2(0.94f, 0.80f);
        private static readonly Vector2 Metal = new Vector2(0.40f, 0.70f);

        [MenuItem("Tools/Enemy/Build Minion Gear Meshes")]
        public static void BuildAll()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder("Assets/04.Art/Enemy/Models", "MinionGear");

            Save(BuildBanner(), "Mesh_MinionBanner");
            Save(BuildPauldron(), "Mesh_MinionPauldron");
            AssetDatabase.SaveAssets();
        }

        private static void Save(Mesh mesh, string name)
        {
            string path = $"{Folder}/{name}.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                // 같은 에셋을 덮어써 프리팹 참조(GUID)를 유지한다
                existing.Clear();
                EditorUtility.CopySerialized(mesh, existing);
                Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                return;
            }

            mesh.name = name;
            AssetDatabase.CreateAsset(mesh, path);
        }

        // ── 등 깃발 (원점 = chest 뼈) ─────────────────────────────

        private static Mesh BuildBanner()
        {
            var b = new MeshBuilder();

            // 깃대: 등 뒤에서 시작해 머리 뒤로 비스듬히 올라간다 (머리를 뚫지 않게)
            var poleBottom = new Vector3(-0.17f, -0.17f, -0.30f);
            var poleTop = new Vector3(-0.17f, 1.80f, -0.82f);
            b.Prism(poleBottom, poleTop, 0.032f, 6, WoodBottom, WoodTop);

            Vector3 poleDir = (poleTop - poleBottom).normalized;

            // 꼭대기 창끝
            b.Cone(poleTop, poleTop + poleDir * 0.16f, 0.05f, 6, Metal, Metal);

            // 가로대 (깃대 꼭대기 조금 아래에서 오른쪽으로)
            Vector3 barStart = poleTop - poleDir * 0.06f;
            Vector3 barEnd = barStart + new Vector3(0.48f, 0f, 0f);
            b.Prism(barStart, barEnd, 0.022f, 6, WoodTop, WoodTop);
            b.Cone(barEnd, barEnd + new Vector3(0.06f, 0f, 0f), 0.03f, 6, BoneTop, BoneTop);

            // 천: 깃대와 가로대에 매달린 너덜너덜한 천 (양면)
            const int cols = 5;
            const int rows = 6;
            const float width = 0.46f;
            const float height = 0.88f;
            Vector3 down = -poleDir;
            var grid = new Vector3[cols + 1, rows + 1];
            var uvs = new Vector2[cols + 1, rows + 1];
            for (int r = 0; r <= rows; r++)
            {
                for (int c = 0; c <= cols; c++)
                {
                    float x = c / (float)cols;
                    float y = r / (float)rows;
                    float drop = height * y;
                    if (r == rows)
                        drop += (c % 2 == 0 ? 0.07f : -0.03f);  // 아래 끝 찢어진 자국
                    float wave = Mathf.Sin(x * 7f + y * 4f) * 0.035f * y;
                    grid[c, r] = barStart + new Vector3(0.03f + width * x, 0f, 0f) + down * drop + new Vector3(0f, 0f, wave);
                    uvs[c, r] = Vector2.Lerp(ClothTop, ClothBottom, y);
                }
            }

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    b.Quad(grid[c, r], grid[c + 1, r], grid[c + 1, r + 1], grid[c, r + 1],
                        uvs[c, r], uvs[c + 1, r], uvs[c + 1, r + 1], uvs[c, r + 1]);
                }
            }

            // 천 가운데 뼈 두 개 엇갈린 문양 (앞뒤 모두)
            Vector3 mid = barStart + new Vector3(0.03f + width * 0.5f, 0f, 0f) + down * (height * 0.45f);
            foreach (float side in new[] { 1f, -1f })
            {
                var offset = new Vector3(0f, 0f, 0.035f * side);
                CrossBone(b, mid + offset, down, 0.15f);
            }

            // 깃대를 등에 매는 가죽 끈
            b.Box(new Vector3(-0.05f, -0.10f, -0.24f), new Vector3(0.40f, 0.07f, 0.06f), Quaternion.Euler(0f, 0f, -18f), LeatherTop, LeatherBottom);

            return b.ToMesh();
        }

        private static void CrossBone(MeshBuilder b, Vector3 center, Vector3 down, float halfLength)
        {
            Vector3 up = -down;
            Vector3 right = Vector3.right;
            for (int i = 0; i < 2; i++)
            {
                float sign = i == 0 ? 1f : -1f;
                Vector3 dir = (up + right * sign).normalized;
                Vector3 a = center - dir * halfLength;
                Vector3 e = center + dir * halfLength;
                b.Prism(a, e, 0.018f, 5, BoneTop, BoneTop);
                b.Knob(a, 0.032f, BoneTop);
                b.Knob(e, 0.032f, BoneTop);
            }
        }

        // ── 뼈 어깨갑옷 (원점 = upperarm.l 뼈) ───────────────────

        private static Mesh BuildPauldron()
        {
            var b = new MeshBuilder();

            // 어깨 위를 덮는 원호의 중심 (원점 기준, 바깥 = -x)
            // 머리가 커서 어깨 위가 가려지므로 바깥쪽으로 크게 뺀다
            var center = new Vector3(-0.13f, -0.05f, 0f);

            // 맨 아래 가죽 받침 (뼈 판 가장자리 아래로 살짝 보인다)
            b.ArcPlate(center + new Vector3(-0.01f, -0.02f, 0f), 0.21f, -20f, 125f, 0.42f, 0.03f, LeatherTop, LeatherBottom);

            // 뼈 판 3겹: 위에서 아래로, 바깥쪽으로 조금씩 내려가며 겹친다
            for (int i = 0; i < 3; i++)
            {
                Vector3 c = center + new Vector3(-0.055f * i, -0.065f * i, 0f);
                float radius = 0.24f - 0.015f * i;
                float depth = 0.38f - 0.05f * i;
                float from = -15f + 25f * i;
                float to = 75f + 18f * i;
                b.ArcPlate(c, radius, from, to, depth, 0.045f, BoneTop, BoneBottom);
            }

            // 위·바깥으로 뻗은 뼈 가시 3개 (위에서 봐도 머리 옆으로 삐져나오게 길게)
            Vector3 spikeBase = center + Arc(0.22f, 40f);
            Vector3 spikeDir = new Vector3(-0.8f, 0.6f, 0f).normalized;
            b.Cone(spikeBase, spikeBase + spikeDir * 0.34f, 0.055f, 5, BoneBottom, BoneTop);
            b.Cone(spikeBase + new Vector3(0.02f, -0.02f, 0.11f), spikeBase + new Vector3(0.02f, -0.02f, 0.15f) + spikeDir * 0.24f, 0.045f, 5, BoneBottom, BoneTop);
            b.Cone(spikeBase + new Vector3(0.02f, -0.02f, -0.11f), spikeBase + new Vector3(0.02f, -0.02f, -0.15f) + spikeDir * 0.24f, 0.045f, 5, BoneBottom, BoneTop);

            return b.ToMesh();
        }

        // 각도 0 = 위(+y), 90 = 바깥(-x)
        private static Vector3 Arc(float radius, float degrees)
        {
            float rad = degrees * Mathf.Deg2Rad;
            return new Vector3(-Mathf.Sin(rad) * radius, Mathf.Cos(rad) * radius, 0f);
        }

        /// <summary>
        /// 면마다 꼭짓점을 따로 두어 각진(flat) 음영을 낸다.
        /// 모든 면을 양면으로 넣어 감는 방향(앞·뒷면)을 신경 쓰지 않아도 되게 한다 (부품이 작아 삼각형 수 부담 없음).
        /// </summary>
        private sealed class MeshBuilder
        {
            private readonly List<Vector3> _vertices = new List<Vector3>();
            private readonly List<Vector2> _uvs = new List<Vector2>();
            private readonly List<int> _triangles = new List<int>();

            public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
            {
                OneSided(a, b, c, ua, ub, uc);
                OneSided(a, c, b, ua, uc, ub);
            }

            private void OneSided(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
            {
                int start = _vertices.Count;
                _vertices.Add(a);
                _vertices.Add(b);
                _vertices.Add(c);
                _uvs.Add(ua);
                _uvs.Add(ub);
                _uvs.Add(uc);
                _triangles.Add(start);
                _triangles.Add(start + 1);
                _triangles.Add(start + 2);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                Tri(a, b, c, ua, ub, uc);
                Tri(a, c, d, ua, uc, ud);
            }

            public void Prism(Vector3 from, Vector3 to, float radius, int sides, Vector2 uvFrom, Vector2 uvTo)
            {
                Vector3 axis = (to - from).normalized;
                Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                var side2 = Vector3.Cross(axis, side);
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i / (float)sides * Mathf.PI * 2f;
                    float a1 = (i + 1) / (float)sides * Mathf.PI * 2f;
                    Vector3 o0 = (side * Mathf.Cos(a0) + side2 * Mathf.Sin(a0)) * radius;
                    Vector3 o1 = (side * Mathf.Cos(a1) + side2 * Mathf.Sin(a1)) * radius;
                    Quad(from + o0, to + o0, to + o1, from + o1, uvFrom, uvTo, uvTo, uvFrom);
                    Tri(from, from + o0, from + o1, uvFrom, uvFrom, uvFrom);
                    Tri(to, to + o1, to + o0, uvTo, uvTo, uvTo);
                }
            }

            public void Cone(Vector3 baseCenter, Vector3 tip, float radius, int sides, Vector2 uvBase, Vector2 uvTip)
            {
                Vector3 axis = (tip - baseCenter).normalized;
                Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                var side2 = Vector3.Cross(axis, side);
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i / (float)sides * Mathf.PI * 2f;
                    float a1 = (i + 1) / (float)sides * Mathf.PI * 2f;
                    Vector3 p0 = baseCenter + (side * Mathf.Cos(a0) + side2 * Mathf.Sin(a0)) * radius;
                    Vector3 p1 = baseCenter + (side * Mathf.Cos(a1) + side2 * Mathf.Sin(a1)) * radius;
                    Tri(p0, tip, p1, uvBase, uvTip, uvBase);
                    Tri(baseCenter, p0, p1, uvBase, uvBase, uvBase);
                }
            }

            /// <summary>작은 각진 공(팔면체). 뼈 끝 마디.</summary>
            public void Knob(Vector3 c, float r, Vector2 uv)
            {
                Vector3[] dirs = { Vector3.right, Vector3.forward, Vector3.left, Vector3.back };
                for (int i = 0; i < 4; i++)
                {
                    Vector3 a = c + dirs[i] * r;
                    Vector3 b = c + dirs[(i + 1) % 4] * r;
                    Tri(c + Vector3.up * r, b, a, uv, uv, uv);
                    Tri(c + Vector3.down * r, a, b, uv, uv, uv);
                }
            }

            public void Box(Vector3 center, Vector3 size, Quaternion rotation, Vector2 uvTop, Vector2 uvBottom)
            {
                Vector3 h = size * 0.5f;
                Vector3 P(float x, float y, float z) => center + rotation * new Vector3(x * h.x, y * h.y, z * h.z);
                Vector3[] v =
                {
                    P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1),
                    P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1),
                };
                Quad(v[0], v[3], v[2], v[1], uvBottom, uvTop, uvTop, uvBottom);  // 뒤
                Quad(v[4], v[5], v[6], v[7], uvBottom, uvBottom, uvTop, uvTop);  // 앞
                Quad(v[3], v[7], v[6], v[2], uvTop, uvTop, uvTop, uvTop);        // 위
                Quad(v[0], v[1], v[5], v[4], uvBottom, uvBottom, uvBottom, uvBottom);
                Quad(v[0], v[4], v[7], v[3], uvBottom, uvBottom, uvTop, uvTop);
                Quad(v[1], v[2], v[6], v[5], uvBottom, uvTop, uvTop, uvBottom);
            }

            /// <summary>
            /// 어깨를 덮는 휜 판. center에서 radius 거리의 원호(fromDeg→toDeg, 0 = 위, 90 = 바깥)를 z 방향으로 depth만큼 늘리고 두께를 준다.
            /// 앞뒤 끝은 조금 좁혀 둥근 판처럼 보이게 한다.
            /// </summary>
            public void ArcPlate(Vector3 center, float radius, float fromDeg, float toDeg, float depth, float thickness, Vector2 uvTop, Vector2 uvBottom)
            {
                const int segments = 6;
                for (int i = 0; i < segments; i++)
                {
                    float t0 = i / (float)segments;
                    float t1 = (i + 1) / (float)segments;
                    float d0 = Mathf.Lerp(fromDeg, toDeg, t0);
                    float d1 = Mathf.Lerp(fromDeg, toDeg, t1);
                    // 가운데가 가장 넓고 끝으로 갈수록 좁다
                    float w0 = depth * 0.5f * Mathf.Lerp(0.75f, 1f, Mathf.Sin(t0 * Mathf.PI));
                    float w1 = depth * 0.5f * Mathf.Lerp(0.75f, 1f, Mathf.Sin(t1 * Mathf.PI));
                    var u0 = Vector2.Lerp(uvTop, uvBottom, t0);
                    var u1 = Vector2.Lerp(uvTop, uvBottom, t1);

                    Vector3 o0 = center + Arc(radius, d0);
                    Vector3 o1 = center + Arc(radius, d1);
                    Vector3 i0 = center + Arc(radius - thickness, d0);
                    Vector3 i1 = center + Arc(radius - thickness, d1);
                    var f0 = new Vector3(0f, 0f, w0);
                    var f1 = new Vector3(0f, 0f, w1);

                    Quad(o0 - f0, o0 + f0, o1 + f1, o1 - f1, u0, u0, u1, u1);  // 바깥 면
                    Quad(i0 - f0, i1 - f1, i1 + f1, i0 + f0, u0, u1, u1, u0);  // 안쪽 면
                    Quad(o0 + f0, i0 + f0, i1 + f1, o1 + f1, u0, u0, u1, u1);  // 앞 테두리
                    Quad(o0 - f0, o1 - f1, i1 - f1, i0 - f0, u0, u1, u1, u0);  // 뒤 테두리

                    if (i == 0)
                        Quad(o0 - f0, i0 - f0, i0 + f0, o0 + f0, u0, u0, u0, u0);
                    if (i == segments - 1)
                        Quad(o1 - f1, o1 + f1, i1 + f1, i1 - f1, u1, u1, u1, u1);
                }
            }

            public Mesh ToMesh()
            {
                var mesh = new Mesh();
                mesh.SetVertices(_vertices);
                mesh.SetUVs(0, _uvs);
                mesh.SetTriangles(_triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                return mesh;
            }
        }
    }
}
