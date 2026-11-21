using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 통·상자가 부서지거나 맞을 때 흩어지는 나무 조각 (BreakableProp).
    /// 모델 메시를 쪼개지 않는다: 같은 재질(KayKit dungeon_texture 아틀라스)에서 나무·쇠 부분을 잘라 붙인 상자 메시로
    /// 널빤지·판자·쇠테·나뭇조각을 만들어 소품이 서 있던 모양대로 놓고 바깥으로 터뜨린다.
    /// Rigidbody 없이 포물선·바닥 튕김을 직접 계산한다 (적 BoneScatter와 같은 방식, 물리 비용 없음). 벽(Environment)에는 레이로 한 번 튕긴다.
    /// 바닥에 멈추면 가장 가까운 면으로 눕고, 잠시 뒤 작아지며 가라앉은 다음 스스로 지운다.
    /// shortcut: 부서질 때마다 조각 오브젝트를 만들고 지운다 (한 번에 15개 안팎이고 소품은 한 번만 부서진다). 소품이 많이 늘면 풀링한다.
    /// 수치는 모두 연출 값이다.
    /// </summary>
    public sealed class PropDebris : MonoBehaviour
    {
        // 아틀라스 안 영역 (Unity UV). glTF 모델(barrel·box)에서 면적이 큰 색 영역을 재서 안쪽으로 조금 줄인 값
        private static readonly Rect WoodLightUv = new Rect(0.52f, 0.91f, 0.06f, 0.035f);
        private static readonly Rect WoodDarkUv = new Rect(0.525f, 0.85f, 0.05f, 0.03f);
        private static readonly Rect MetalUv = new Rect(0.15f, 0.925f, 0.055f, 0.045f);
        private static readonly Mesh[] Meshes = new Mesh[3];

        private const float Gravity = 22f;
        private const float Bounce = 0.3f;
        private const float GroundFriction = 0.55f;
        private const float RestSpeed = 0.9f;
        private const float WallBounce = 0.35f;
        private const float SettleSpeed = 12f;
        // 이 시간이 지나면 아직 튀는 조각도 멈춘다 (튕김이 오래 남지 않게)
        private const float ForceRestSeconds = 1.6f;
        private const float BreakLingerSeconds = 2.2f;
        private const float ChipLingerSeconds = 0.7f;
        private const float FadeSeconds = 0.5f;
        private const float FadeSink = 0.15f;

        private enum Part
        {
            WoodLight = 0,
            WoodDark = 1,
            Metal = 2
        }

        private sealed class Piece
        {
            public Transform Transform;
            public Vector3 Size;
            public Vector3 Velocity;
            public Vector3 SpinAxis;
            public float SpinSpeed;
            public bool Resting;
            public Quaternion RestRotation;
        }

        private readonly List<Piece> _pieces = new List<Piece>();
        private Material _material;
        private float _groundY;
        private float _linger;
        private float _elapsed;
        private int _wallMask;

        /// <summary>
        /// 소품 하나가 부서진다. bounds = 모델의 월드 크기, groundY = 소품 바닥 높이, hitDirection = 맞은 쪽에서 소품으로 향하는 수평 방향.
        /// </summary>
        public static void SpawnBreak(PropShape shape, Material material, Bounds bounds, float groundY, Vector3 hitDirection)
        {
            PropDebris debris = Create("PropDebris", material, groundY, BreakLingerSeconds);
            if (shape == PropShape.Barrel)
            {
                debris.BuildBarrel(bounds, groundY, hitDirection);
            }
            else
            {
                debris.BuildCrate(bounds, groundY, hitDirection);
            }

            debris.AddChips(new Vector3(bounds.center.x, groundY + bounds.size.y * 0.5f, bounds.center.z), hitDirection, 6, bounds.size.y);
        }

        /// <summary>맞았지만 부서지지 않을 때 튀는 작은 나뭇조각.</summary>
        public static void SpawnChips(Material material, Vector3 from, float groundY, Vector3 hitDirection, int count, float propHeight)
        {
            if (count <= 0)
            {
                return;
            }

            PropDebris debris = Create("PropChips", material, groundY, ChipLingerSeconds);
            debris.AddChips(from, hitDirection, count, propHeight);
        }

        private static PropDebris Create(string objectName, Material material, float groundY, float linger)
        {
            var root = new GameObject(objectName);
            root.layer = GameLayers.Debris;
            PropDebris debris = root.AddComponent<PropDebris>();
            debris._material = material;
            debris._groundY = groundY;
            debris._linger = linger;
            debris._wallMask = 1 << GameLayers.Environment;
            return debris;
        }

        // ---------------------------------------------------------------- 조각 만들기

        // 통: 둘레의 널빤지가 꽃잎처럼 바깥으로 넘어가고, 쇠테 둘과 뚜껑이 위로 튄다
        private void BuildBarrel(Bounds bounds, float groundY, Vector3 hitDirection)
        {
            const int staves = 8;
            float radius = (bounds.size.x + bounds.size.z) * 0.25f;
            float height = bounds.size.y;
            var center = new Vector3(bounds.center.x, groundY, bounds.center.z);
            float thickness = Mathf.Max(0.04f, radius * 0.12f);
            float width = 2f * Mathf.PI * radius / staves * 0.9f;
            float offset = Random.Range(0f, 360f);

            for (int i = 0; i < staves; i++)
            {
                float angle = (offset + i * 360f / staves + Random.Range(-8f, 8f)) * Mathf.Deg2Rad;
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 position = center + outward * (radius * 0.85f) + Vector3.up * (height * 0.5f);
                var size = new Vector3(width, height * Random.Range(0.75f, 0.92f), thickness);
                Vector3 velocity = Launch(outward, hitDirection, Random.Range(1f, 2.4f), Random.Range(1.8f, 3.4f));
                // 윗부분이 바깥으로 넘어가게 돈다
                Vector3 axis = Vector3.Cross(Vector3.up, outward) + Random.insideUnitSphere * 0.3f;
                AddPiece(i % 2 == 0 ? Part.WoodLight : Part.WoodDark, position, Quaternion.LookRotation(outward), size, velocity,
                         axis, Random.Range(240f, 520f));
            }

            for (int i = 0; i < 2; i++)
            {
                Vector3 position = center + Vector3.up * (height * (i == 0 ? 0.25f : 0.75f));
                var size = new Vector3(radius * 1.8f, Mathf.Max(0.03f, height * 0.04f), Mathf.Max(0.04f, radius * 0.1f));
                Vector3 velocity = Launch(Random.insideUnitSphere, hitDirection, Random.Range(0.5f, 1.5f), Random.Range(3f, 4.5f));
                AddPiece(Part.Metal, position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), size, velocity,
                         Random.onUnitSphere, Random.Range(360f, 720f));
            }

            Vector3 lidPosition = center + Vector3.up * height;
            var lidSize = new Vector3(radius * 1.5f, Mathf.Max(0.04f, height * 0.05f), radius * 1.5f);
            Vector3 lidVelocity = Launch(Vector3.zero, hitDirection, 0f, Random.Range(4f, 5.5f));
            AddPiece(Part.WoodDark, lidPosition, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), lidSize, lidVelocity,
                     Random.onUnitSphere, Random.Range(300f, 600f));
        }

        // 상자: 네 옆면이 위·아래 판자 둘씩 바깥으로 쓰러지고, 윗판 둘과 모서리 쇠가 위로 튄다
        private void BuildCrate(Bounds bounds, float groundY, Vector3 hitDirection)
        {
            float height = bounds.size.y;
            var center = new Vector3(bounds.center.x, groundY, bounds.center.z);
            Vector3 half = bounds.extents;
            float thickness = Mathf.Max(0.04f, height * 0.06f);
            Vector3[] sides = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };

            foreach (Vector3 outward in sides)
            {
                float depth = Mathf.Abs(outward.x) > 0f ? half.x : half.z;
                float width = (Mathf.Abs(outward.x) > 0f ? bounds.size.z : bounds.size.x) * 0.95f;
                for (int row = 0; row < 2; row++)
                {
                    Vector3 position = center + outward * (depth * 0.95f) + Vector3.up * (height * (row == 0 ? 0.25f : 0.75f));
                    var size = new Vector3(width, height * 0.46f, thickness);
                    Vector3 velocity = Launch(outward, hitDirection, Random.Range(0.8f, 2.2f), Random.Range(1.5f + row, 3f + row));
                    Vector3 axis = Vector3.Cross(Vector3.up, outward) + Random.insideUnitSphere * 0.35f;
                    AddPiece(row == 0 ? Part.WoodDark : Part.WoodLight, position, Quaternion.LookRotation(outward), size, velocity,
                             axis, Random.Range(200f, 480f));
                }
            }

            for (int i = 0; i < 2; i++)
            {
                Vector3 position = center + Vector3.up * height + Vector3.forward * (half.z * (i == 0 ? 0.5f : -0.5f));
                var size = new Vector3(bounds.size.x * 0.95f, thickness, bounds.size.z * 0.46f);
                Vector3 velocity = Launch(Random.insideUnitSphere, hitDirection, Random.Range(0.5f, 1.5f), Random.Range(3.5f, 5f));
                AddPiece(Part.WoodLight, position, Quaternion.identity, size, velocity, Random.onUnitSphere, Random.Range(300f, 600f));
            }

            for (int i = 0; i < 2; i++)
            {
                var corner = new Vector3(i == 0 ? half.x : -half.x, height * 0.5f, i == 0 ? half.z : -half.z);
                var size = new Vector3(thickness, height * 0.6f, thickness);
                Vector3 velocity = Launch(corner.normalized, hitDirection, Random.Range(1f, 2f), Random.Range(2.5f, 3.5f));
                AddPiece(Part.Metal, center + corner, Quaternion.identity, size, velocity, Random.onUnitSphere, Random.Range(400f, 800f));
            }
        }

        // 작은 나뭇조각: 맞은 방향으로 더 멀리 튄다
        private void AddChips(Vector3 from, Vector3 hitDirection, int count, float propHeight)
        {
            float scale = Mathf.Clamp(propHeight, 0.6f, 2f);
            for (int i = 0; i < count; i++)
            {
                float size = Random.Range(0.05f, 0.1f) * scale;
                var chipSize = new Vector3(size, size * Random.Range(0.4f, 0.8f), size * Random.Range(1.2f, 2f));
                Vector3 velocity = Launch(Random.insideUnitSphere, hitDirection, Random.Range(1.5f, 3f), Random.Range(2f, 4f));
                AddPiece(i % 3 == 0 ? Part.WoodDark : Part.WoodLight, from + Random.insideUnitSphere * 0.1f * scale,
                         Random.rotation, chipSize, velocity, Random.onUnitSphere, Random.Range(500f, 1000f));
            }
        }

        // 바깥으로 퍼지는 속도 + 맞은 방향으로 밀리는 속도 + 위로 튀는 속도
        private static Vector3 Launch(Vector3 outward, Vector3 hitDirection, float burst, float up)
        {
            outward.y = 0f;
            Vector3 velocity = outward.normalized * burst + hitDirection * Random.Range(0.8f, 1.8f);
            velocity.y = up;
            return velocity;
        }

        private void AddPiece(Part part, Vector3 position, Quaternion rotation, Vector3 size, Vector3 velocity, Vector3 spinAxis, float spinSpeed)
        {
            var go = new GameObject("Piece");
            go.layer = GameLayers.Debris;
            Transform piece = go.transform;
            piece.SetParent(transform, false);
            piece.SetPositionAndRotation(position, rotation);
            piece.localScale = size;
            go.AddComponent<MeshFilter>().sharedMesh = GetMesh(part);
            MeshRenderer view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = _material;

            _pieces.Add(new Piece
            {
                Transform = piece,
                Size = size,
                Velocity = velocity,
                SpinAxis = spinAxis.sqrMagnitude > 0.0001f ? spinAxis.normalized : Vector3.right,
                SpinSpeed = spinSpeed,
            });
        }

        // ---------------------------------------------------------------- 움직임

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            _elapsed += deltaTime;
            bool forceRest = _elapsed >= ForceRestSeconds;
            float fade = Mathf.Clamp01((_elapsed - _linger) / FadeSeconds);

            foreach (Piece piece in _pieces)
            {
                if (!piece.Resting)
                {
                    Fly(piece, deltaTime);
                    if (forceRest)
                    {
                        Rest(piece);
                    }
                }
                else
                {
                    piece.Transform.rotation = Quaternion.Slerp(piece.Transform.rotation, piece.RestRotation,
                                                                1f - Mathf.Exp(-SettleSpeed * deltaTime));
                    StandOnGround(piece);
                }

                if (fade > 0f)
                {
                    // 끝에는 작아지며 바닥으로 가라앉는다
                    piece.Transform.localScale = piece.Size * (1f - fade);
                    piece.Transform.position += Vector3.down * (FadeSink * fade * deltaTime / FadeSeconds);
                }
            }

            if (fade >= 1f)
            {
                Destroy(gameObject);
            }
        }

        private void Fly(Piece piece, float deltaTime)
        {
            piece.Velocity.y -= Gravity * deltaTime;
            Vector3 position = piece.Transform.position;
            Vector3 step = piece.Velocity * deltaTime;

            // 벽에 닿으면 수평 속도를 벽 반대쪽으로 꺾는다 (벽을 뚫고 나가지 않게)
            var flat = new Vector3(step.x, 0f, step.z);
            float distance = flat.magnitude;
            if (distance > 0.0001f
                && Physics.Raycast(position, flat / distance, out RaycastHit wall, distance + 0.05f, _wallMask, QueryTriggerInteraction.Ignore))
            {
                Vector3 reflected = Vector3.Reflect(new Vector3(piece.Velocity.x, 0f, piece.Velocity.z), wall.normal) * WallBounce;
                piece.Velocity = new Vector3(reflected.x, piece.Velocity.y, reflected.z);
                step = new Vector3(0f, step.y, 0f);
            }

            piece.Transform.position = position + step;
            piece.Transform.rotation = Quaternion.AngleAxis(piece.SpinSpeed * deltaTime, piece.SpinAxis) * piece.Transform.rotation;

            float bottom = piece.Transform.position.y - DownExtent(piece);
            if (bottom > _groundY)
            {
                return;
            }

            piece.Transform.position += Vector3.up * (_groundY - bottom);
            if (piece.Velocity.y >= 0f)
            {
                return;
            }

            if (-piece.Velocity.y < RestSpeed)
            {
                Rest(piece);
                return;
            }

            piece.Velocity = new Vector3(piece.Velocity.x * GroundFriction, -piece.Velocity.y * Bounce, piece.Velocity.z * GroundFriction);
            piece.SpinSpeed *= 0.5f;
        }

        // 멈춘다: 지금 가장 세워진 축을 위·아래로 맞춰 가장 가까운 면으로 눕는다
        private static void Rest(Piece piece)
        {
            piece.Resting = true;
            piece.Velocity = Vector3.zero;
            Quaternion rotation = piece.Transform.rotation;
            Vector3[] axes = { rotation * Vector3.right, rotation * Vector3.up, rotation * Vector3.forward };
            Vector3 best = axes[0];
            foreach (Vector3 axis in axes)
            {
                if (Mathf.Abs(axis.y) > Mathf.Abs(best.y))
                {
                    best = axis;
                }
            }

            Vector3 target = best.y >= 0f ? Vector3.up : Vector3.down;
            piece.RestRotation = Quaternion.FromToRotation(best, target) * rotation;
        }

        private void StandOnGround(Piece piece)
        {
            Vector3 position = piece.Transform.position;
            position.y = _groundY + DownExtent(piece);
            piece.Transform.position = position;
        }

        // 지금 자세에서 조각 가운데부터 가장 낮은 꼭짓점까지의 높이
        private static float DownExtent(Piece piece)
        {
            Transform t = piece.Transform;
            Vector3 half = t.localScale * 0.5f;
            return Mathf.Abs(t.right.y) * half.x + Mathf.Abs(t.up.y) * half.y + Mathf.Abs(t.forward.y) * half.z;
        }

        // ---------------------------------------------------------------- 메시 (1m 상자, 모든 면에 아틀라스의 한 영역)

        private static Mesh GetMesh(Part part)
        {
            int index = (int)part;
            // 씬이 바뀌거나 플레이를 다시 시작하면 지워질 수 있다 (도메인 리로드 꺼짐)
            if (Meshes[index] == null)
            {
                Rect uv = part == Part.Metal ? MetalUv : part == Part.WoodDark ? WoodDarkUv : WoodLightUv;
                Meshes[index] = BuildCube(uv, part.ToString());
            }

            return Meshes[index];
        }

        private static Mesh BuildCube(Rect uv, string partName)
        {
            Vector3[] normals = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left, Vector3.up, Vector3.down };
            var vertices = new List<Vector3>(24);
            var meshNormals = new List<Vector3>(24);
            var uvs = new List<Vector2>(24);
            var triangles = new List<int>(36);

            foreach (Vector3 normal in normals)
            {
                // 면의 두 축: 나뭇결(uv 가로)이 조각의 긴 축(y)을 따르도록 위아래 면이 아니면 v = y
                Vector3 tangent = Mathf.Abs(normal.y) > 0.5f ? Vector3.right : Vector3.Cross(Vector3.up, normal);
                Vector3 bitangent = Vector3.Cross(normal, tangent);
                int start = vertices.Count;
                for (int i = 0; i < 4; i++)
                {
                    float a = i == 1 || i == 2 ? 0.5f : -0.5f;
                    float b = i >= 2 ? 0.5f : -0.5f;
                    vertices.Add(normal * 0.5f + tangent * a + bitangent * b);
                    meshNormals.Add(normal);
                    uvs.Add(new Vector2(uv.xMin + (a + 0.5f) * uv.width, uv.yMin + (b + 0.5f) * uv.height));
                }

                // cross(1-0, 2-0) = normal 쪽이 앞면
                triangles.Add(start);
                triangles.Add(start + 1);
                triangles.Add(start + 2);
                triangles.Add(start);
                triangles.Add(start + 2);
                triangles.Add(start + 3);
            }

            var mesh = new Mesh { name = "PropDebris_" + partName };
            mesh.SetVertices(vertices);
            mesh.SetNormals(meshNormals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
