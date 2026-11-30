using UnityEngine;
using UnityEngine.Rendering;

namespace BoneBreaker
{
    /// <summary>작은 응축광 → 섬광과 팽창하는 마력막. 판정과 분리되어 발동 후 스스로 소멸한다.</summary>
    public sealed class MageShockwaveEffect : MonoBehaviour
    {
        private const float Lifetime = 0.34f;
        private static readonly int TintId = Shader.PropertyToID("_Tint");
        private MaterialPropertyBlock _properties;
        private MeshRenderer _core;
        private MeshRenderer _wave;
        private MeshRenderer _shell;
        private MeshRenderer _rays;
        private Mesh _discMesh;
        private Mesh _waveMesh;
        private Mesh _shellMesh;
        private Mesh _rayMesh;
        private float _radius;
        private float _windup;
        private float _age;
        private bool _burst;

        /// <summary>point는 지면 위의 점이고 normal은 그 지면의 법선이다 (경사면에 붙여 기울인다). 비우면 수평이다.</summary>
        public static MageShockwaveEffect Create(Vector3 point, float radius, float windup, Material material, Vector3 normal = default)
        {
            if (material == null) return null;
            if (normal.sqrMagnitude < 0.0001f) normal = Vector3.up;
            var root = new GameObject("Mage force wave");
            root.hideFlags = HideFlags.DontSave;
            root.transform.SetPositionAndRotation(point + normal * 0.09f, Quaternion.FromToRotation(Vector3.up, normal));
            MageShockwaveEffect effect = root.AddComponent<MageShockwaveEffect>();
            effect._properties = new MaterialPropertyBlock();
            effect._radius = radius;
            effect._windup = windup;
            effect._discMesh = Disc();
            effect._waveMesh = Wave();
            effect._shellMesh = Shell();
            effect._rayMesh = Rays();
            effect._core = effect.Part("Flash", effect._discMesh, material);
            effect._wave = effect.Part("Pressure wave", effect._waveMesh, material);
            effect._shell = effect.Part("Arcane shell", effect._shellMesh, material);
            effect._rays = effect.Part("Radial streaks", effect._rayMesh, material);
            effect.RenderCharge(0f);
            return effect;
        }

        public void Burst()
        {
            _burst = true;
            _age = 0f;
            RenderBurst(0f);
        }

        private void Update()
        {
            // 에디터 스크립트 재컴파일로 일시 효과의 런타임 참조가 사라졌으면 정리한다.
            if (_core == null || _wave == null || _shell == null || _rays == null)
            {
                Destroy(gameObject);
                return;
            }
            _age += Time.deltaTime;
            if (!_burst)
            {
                RenderCharge(_windup > 0f ? Mathf.Clamp01(_age / _windup) : 1f);
                // 시전자 자체가 제거된 경우에도 응축광을 남기지 않는다.
                if (_age > _windup + 1f) Destroy(gameObject);
                return;
            }
            RenderBurst(_age);
            if (_age >= Lifetime) Destroy(gameObject);
        }

        private void RenderCharge(float t)
        {
            Paint(_core, new Vector3(0.18f - 0.1f * t, 1f, 0.18f - 0.1f * t),
                new Color(1.2f, 0.5f, 1.7f, 0.2f + 0.6f * t));
            Paint(_rays, Vector3.one * Mathf.Lerp(0.45f, 0.08f, t),
                new Color(0.7f, 0.2f, 1.4f, 0.12f + 0.35f * t));
            _wave.enabled = false;
            _shell.enabled = false;
        }

        private void RenderBurst(float seconds)
        {
            float t = Mathf.Clamp01(seconds / Lifetime);
            // 테두리뿐인 원 대신 두꺼운 압력파와 반구 형태의 빛을 빠르게 펼친다.
            float spread = 1f - Mathf.Pow(1f - Mathf.Clamp01(seconds / 0.17f), 3f);
            float radius = _radius * Mathf.Lerp(0.08f, 1f, spread);
            float fade = Mathf.Pow(1f - t, 1.7f);
            Paint(_wave, new Vector3(radius, 1f, radius), new Color(1.8f, 0.38f, 2.5f, fade * 0.8f));
            Paint(_shell, new Vector3(radius, radius * 0.6f, radius),
                new Color(1.1f, 0.22f, 2f, fade * 0.45f));
            float flash = Mathf.Clamp01(1f - seconds / 0.12f);
            float coreRadius = Mathf.Lerp(0.12f, _radius * 0.65f, Mathf.Clamp01(seconds / 0.09f));
            Paint(_core, new Vector3(coreRadius, 1f, coreRadius),
                new Color(2.8f, 1.8f, 3.5f, flash * flash));
            Paint(_rays, new Vector3(radius * 1.08f, 1f, radius * 1.08f),
                new Color(1.5f, 0.65f, 2.8f, fade * Mathf.Clamp01(1f - seconds / 0.26f)));
        }

        private MeshRenderer Part(string label, Mesh mesh, Material material)
        {
            var part = new GameObject(label);
            part.transform.SetParent(transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        private void Paint(MeshRenderer renderer, Vector3 scale, Color color)
        {
            renderer.enabled = color.a > 0.001f;
            renderer.transform.localScale = scale;
            _properties.SetColor(TintId, color);
            renderer.SetPropertyBlock(_properties);
        }

        private static Mesh Disc()
        {
            const int count = 64;
            var vertices = new Vector3[count + 1];
            var colors = new Color[count + 1];
            int[] triangles = new int[count * 3];
            colors[0] = Color.white;
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count;
                vertices[i + 1] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                colors[i + 1] = new Color(1f, 1f, 1f, 0f);
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = i + 1;
                triangles[i * 3 + 2] = (i + 1) % count + 1;
            }
            return MakeMesh(vertices, colors, triangles);
        }

        private static Mesh Wave()
        {
            const int count = 64;
            var vertices = new Vector3[count * 3];
            var colors = new Color[vertices.Length];
            int[] triangles = new int[count * 12];
            for (int row = 0; row < 3; row++)
            {
                for (int i = 0; i < count; i++)
                {
                    float angle = i * Mathf.PI * 2f / count;
                    float radius = row == 0 ? 0.55f : row == 1 ? 0.86f : 1f;
                    radius *= 1f + 0.018f * Mathf.Sin(angle * 7f);
                    vertices[row * count + i] = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                    colors[row * count + i] = new Color(1f, 1f, 1f, row == 1 ? 1f : 0f);
                }
            }

            int index = 0;
            for (int row = 0; row < 2; row++)
            {
                for (int i = 0; i < count; i++)
                {
                    Quad(triangles, ref index, row * count + i, row * count + (i + 1) % count,
                        (row + 1) * count + i, (row + 1) * count + (i + 1) % count);
                }
            }

            return MakeMesh(vertices, colors, triangles);
        }

        private static Mesh Shell()
        {
            const int count = 64;
            const int rows = 9;
            var vertices = new Vector3[count * rows];
            var colors = new Color[vertices.Length];
            int[] triangles = new int[count * (rows - 1) * 6];
            for (int row = 0; row < rows; row++)
            {
                float pitch = row * Mathf.PI * 0.5f / (rows - 1);
                for (int i = 0; i < count; i++)
                {
                    float angle = i * Mathf.PI * 2f / count;
                    vertices[row * count + i] = new Vector3(Mathf.Cos(angle) * Mathf.Sin(pitch),
                        Mathf.Cos(pitch), Mathf.Sin(angle) * Mathf.Sin(pitch));
                    float alpha = Mathf.Sin(pitch * 2f) * Mathf.Sin(pitch);
                    colors[row * count + i] = new Color(1f, 1f, 1f, Mathf.Max(0f, alpha));
                }
            }
            int index = 0;
            for (int row = 0; row < rows - 1; row++)
            {
                for (int i = 0; i < count; i++)
                {
                    Quad(triangles, ref index, row * count + i, row * count + (i + 1) % count,
                        (row + 1) * count + i, (row + 1) * count + (i + 1) % count);
                }
            }

            return MakeMesh(vertices, colors, triangles);
        }

        private static Mesh Rays()
        {
            const int count = 16;
            var vertices = new Vector3[count * 3];
            var colors = new Color[vertices.Length];
            int[] triangles = new int[vertices.Length];
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count + Mathf.Sin(i * 2.7f) * 0.08f;
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 side = new Vector3(-direction.z, 0f, direction.x) * 0.018f;
                float length = 0.75f + 0.2f * Mathf.Sin(i * 1.8f);
                vertices[i * 3] = direction * 0.28f - side + Vector3.up * 0.035f;
                vertices[i * 3 + 1] = direction * 0.28f + side + Vector3.up * 0.035f;
                vertices[i * 3 + 2] = direction * length + Vector3.up * 0.1f;
                colors[i * 3] = colors[i * 3 + 1] = Color.white;
                colors[i * 3 + 2] = new Color(1f, 1f, 1f, 0f);
                for (int j = 0; j < 3; j++) triangles[i * 3 + j] = i * 3 + j;
            }
            return MakeMesh(vertices, colors, triangles);
        }

        private static void Quad(int[] indices, ref int offset, int a, int b, int c, int d)
        {
            indices[offset++] = a; indices[offset++] = c; indices[offset++] = b;
            indices[offset++] = b; indices[offset++] = c; indices[offset++] = d;
        }

        private static Mesh MakeMesh(Vector3[] vertices, Color[] colors, int[] triangles)
        {
            var mesh = new Mesh { name = "Mage force wave mesh", vertices = vertices, colors = colors, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        private void OnDestroy()
        {
            if (_discMesh != null) Destroy(_discMesh);
            if (_waveMesh != null) Destroy(_waveMesh);
            if (_shellMesh != null) Destroy(_shellMesh);
            if (_rayMesh != null) Destroy(_rayMesh);
        }
    }
}
