using System.Collections.Generic;
using BoneBreaker.Enemy;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 연계 가능 표시 (11/23). 동료가 방금 때려서 "지금 내가 때리면 연계 배율이 붙는" 적 발밑 바닥에 은은한 빛 고리를 깐다.
    /// 화면 UI가 아니라 바닥에 눕힌 판(월드 공간)이라 적과 같이 움직이고 원근도 맞는다.
    /// - 동료 1명과 연계(2명 연계): 금빛 고리 하나.
    /// - 동료 2명과 연계(3명 연계): 주황 이중 고리, 조금 더 크고 밝으며 천천히 돈다.
    /// 숨 쉬듯 밝아졌다 어두워지고, 연계 인정 시간이 끝나기 직전에 스르륵 작아지며 사라진다.
    /// 판정은 ComboTracker.CountOthers(조종 캐릭터 제외). 활성 적 목록(EnemyPool.Active)을 직접 돈다 (물리 쿼리 없음).
    /// 씬을 고치지 않도록 처음 시작할 때 스스로 하나 만든다. 색은 UIKit.Theme, 크기·밝기는 연출 값이다.
    /// </summary>
    public class ComboMarkers : MonoBehaviour
    {
        private const float FootLift = 0.04f;          // 바닥에서 살짝 위 (m)
        private const float SingleSize = 1.7f;         // 고리 지름 (m)
        private const float DoubleSize = 2.1f;
        private const float PulseSpeed = 3f;
        private const float SingleAlpha = 0.45f;
        private const float DoubleAlpha = 0.7f;
        private const float SpinSpeed = 40f;           // 이중 고리가 도는 빠르기 (도/초)
        private const float PoolSearchInterval = 1f;
        private const int TextureSize = 128;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private readonly List<Decal> _decals = new List<Decal>();
        private readonly Dictionary<EnemyController, ComboTracker> _cache = new Dictionary<EnemyController, ComboTracker>();
        private readonly List<Object> _owned = new List<Object>();

        private EnemyPool _pool;
        private float _poolSearchTimer;
        private Mesh _quad;
        private Material _single;
        private Material _double;
        private MaterialPropertyBlock _block;

        private sealed class Decal
        {
            public Transform Transform;
            public MeshRenderer Renderer;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (FindFirstObjectByType<ComboMarkers>() != null)
            {
                return;
            }

            var go = new GameObject(nameof(ComboMarkers));
            DontDestroyOnLoad(go);
            go.AddComponent<ComboMarkers>();
        }

        private void Awake()
        {
            _block = new MaterialPropertyBlock();
            _quad = BuildQuad();
            _single = CutsceneUtility.ParticleMaterial(BuildRingTexture(new[] { 0.78f }), true, _owned);
            _double = CutsceneUtility.ParticleMaterial(BuildRingTexture(new[] { 0.84f, 0.6f }), true, _owned);
        }

        private void OnDestroy()
        {
            foreach (Object owned in _owned)
            {
                Destroy(owned);
            }

            Destroy(_quad);
        }

        private void LateUpdate()
        {
            int used = 0;
            if (FindPool() && Party.HasPlayer && !TimeControl.IsPaused)
            {
                GameObject me = PartyControl.Controlled;
                IReadOnlyList<EnemyController> enemies = _pool.Active;
                for (int i = 0; i < enemies.Count; i++)
                {
                    EnemyController enemy = enemies[i];
                    if (enemy == null || !enemy.Health.IsAlive)
                    {
                        continue;
                    }

                    ComboTracker tracker = GetTracker(enemy);
                    if (tracker == null)
                    {
                        continue;
                    }

                    int others = tracker.CountOthers(me, out float remaining01);
                    if (others <= 0)
                    {
                        continue;
                    }

                    Show(GetDecal(used++), enemy.transform.position, others, remaining01);
                }
            }

            for (int i = used; i < _decals.Count; i++)
            {
                if (_decals[i].Renderer.enabled)
                {
                    _decals[i].Renderer.enabled = false;
                }
            }
        }

        // 적 풀은 던전 씬에만 있으므로 없으면 1초마다 다시 본다
        private bool FindPool()
        {
            if (_pool != null)
            {
                return true;
            }

            _poolSearchTimer -= Time.unscaledDeltaTime;
            if (_poolSearchTimer > 0f)
            {
                return false;
            }

            _poolSearchTimer = PoolSearchInterval;
            _pool = FindFirstObjectByType<EnemyPool>();
            _cache.Clear();
            return _pool != null;
        }

        private ComboTracker GetTracker(EnemyController enemy)
        {
            if (!_cache.TryGetValue(enemy, out ComboTracker tracker))
            {
                enemy.TryGetComponent(out tracker);
                _cache[enemy] = tracker;
            }

            return tracker;
        }

        private void Show(Decal decal, Vector3 foot, int others, float remaining01)
        {
            UIThemeData theme = UIKit.Theme;
            bool strong = others >= 2;
            Color color = strong ? theme.Combo3 : theme.Combo2;
            float breathe = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * PulseSpeed);
            float fade = Mathf.Clamp01(remaining01 * 3f);   // 끝나기 직전에 스르륵 사라진다
            float size = (strong ? DoubleSize : SingleSize) * Mathf.Lerp(0.8f, 1f, fade);

            decal.Renderer.enabled = true;
            decal.Renderer.sharedMaterial = strong ? _double : _single;
            decal.Transform.position = foot + Vector3.up * FootLift;
            decal.Transform.rotation = Quaternion.Euler(0f, strong ? Time.unscaledTime * SpinSpeed : 0f, 0f);
            decal.Transform.localScale = new Vector3(size, 1f, size);

            color.a = (strong ? DoubleAlpha : SingleAlpha) * breathe * fade;
            _block.SetColor(BaseColorId, color);
            decal.Renderer.SetPropertyBlock(_block);
        }

        private Decal GetDecal(int index)
        {
            if (index < _decals.Count)
            {
                return _decals[index];
            }

            var go = new GameObject("ComboRing");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = _quad;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var decal = new Decal { Transform = go.transform, Renderer = renderer };
            _decals.Add(decal);
            return decal;
        }

        // 바닥에 눕힌 1×1 판 (위를 본다)
        private static Mesh BuildQuad()
        {
            var mesh = new Mesh { name = "ComboRingQuad", hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // 부드러운 고리(들) + 안쪽 아주 옅은 빛. radii는 0~1 (판 가장자리 = 1)
        private Texture2D BuildRingTexture(float[] radii)
        {
            var texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var pixels = new Color32[TextureSize * TextureSize];
            float half = (TextureSize - 1) * 0.5f;
            const float width = 0.055f;
            for (int y = 0; y < TextureSize; y++)
            {
                for (int x = 0; x < TextureSize; x++)
                {
                    float r = new Vector2(x - half, y - half).magnitude / half;
                    float a = r < 1f ? 0.12f * (1f - r) : 0f;
                    foreach (float ring in radii)
                    {
                        float d = (r - ring) / width;
                        a += Mathf.Exp(-d * d);
                    }

                    pixels[y * TextureSize + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            _owned.Add(texture);
            return texture;
        }
    }
}
