using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 감옥 봉인 (11/27 송재현: 자물쇠 → 봉인진 → 감옥 앞 봉인석과 결계로 다시 만듦). 컨셉 기획서 2장: 악당들은 봉인되어 있다.
    /// - 감옥 문 앞 한쪽 바닥에 봉인석(받침 + 위로 좁아지는 돌기둥 + 보라색 문양)이 서 있고, 그 위에 수정이 떠서 천천히 돈다.
    /// - 창살 바로 바깥에 보라빛 결계(가장자리가 밝고 가운데는 옅은 막)가 문을 덮는다.
    ///   결계는 숨 쉬듯 밝아졌다 어두워진다. 가운데가 옅어서 갇힌 캐릭터가 보인다.
    /// - 감옥을 열면(Jail.Unlocking) 봉인석이 떨리고 수정·결계가 깜빡이며 달아오르다가 Jail.UnlockSeconds 직전에 풀린다:
    ///   수정이 깨져 조각이 흩어지고, 결계가 위아래로 접히며 사라지고, 빛이 번쩍인다. 돌기둥은 빛이 꺼진 채 남는다. 그 순간 창살이 올라간다.
    /// - 직업 선택 무대도 같은 감옥을 써서 같은 연출이 나온다. 경비병이 봉인석을 닦다가 실수로 푼다 (ClassSelectStory).
    /// 소리는 일단 내지 않는다 (11/27 송재현: 자물쇠 소리 빼기). 창살이 올라가는 소리는 GateBars가 낸다.
    /// 모양은 기본 도형으로 코드에서 만든다 (에셋 없음, 충돌체 없음). 실제 시간으로 움직인다. 수치는 모두 연출 값이다.
    /// </summary>
    public sealed class JailSeal : MonoBehaviour
    {
        /// <summary>봉인석 자리 (감옥 기준: 앞 = +X, 옆 = ±Z. 문은 +X 2, 폭 ±1.05). 카메라에서 보면 문 왼쪽 앞.</summary>
        public static readonly Vector3 StoneLocal = new(3.35f, 0f, -1.6f);

        // ── 모양 (m) ──
        private const float CrystalHeight = 1.45f;
        private const float BarrierOutward = 0.1f;     // 결계가 창살 앞면에서 바깥으로 떨어진 거리
        private const float JailScale = 1.1f;

        // ── 빛 ──
        private static readonly Color RuneIdle = new Color(0.55f, 0.3f, 1f) * 1.8f;
        private static readonly Color RuneHot = new Color(0.85f, 0.6f, 1f) * 6f;
        private static readonly Color BarrierIdle = new Color(0.55f, 0.35f, 1f, 0.4f);
        private static readonly Color LightColor = new Color(0.6f, 0.4f, 1f);
        private const float IdleLight = 1.3f;

        // ── 시간 (초) ──
        private const float JailBreakDelay = Jail.UnlockSeconds - 0.06f;
        private const float CollapseSeconds = 0.45f;
        private const float ShardSeconds = 1.1f;
        private const float StrikeSeconds = 0.3f;      // 맞은 뒤 흔들림·번쩍임이 가라앉는 시간
        private const float StrikeShake = 0.05f;       // 세게(1) 맞았을 때 돌이 흔들리는 폭 (m)
        private const float StreakSeconds = 0.12f;     // 빛줄기가 보이는 시간

        private static Material _stone;
        private static Material _rune;
        private static Material _barrierMaterial;
        private static Material _mote;

        private Jail _jail;
        private Transform _stoneBody;
        private Transform _crystal;
        private Transform _barrier;
        private Renderer[] _runes;
        private Renderer _barrierRenderer;
        private Light _glow;
        private ParticleSystem _burst;
        private readonly List<Transform> _shards = new List<Transform>();
        private readonly List<Vector3> _shardVelocity = new List<Vector3>();
        private MaterialPropertyBlock _block;
        private Vector3 _barrierScale;
        private Vector3 _stoneRest;
        private float _startAt = -1f;
        private float _breakDelay;
        private bool _released;
        private float _releasedAt;
        private float _seed;
        private float _strikeAt = -10f;
        private float _strikeStrength;
        private LineRenderer _streak;
        private float _streakAt = -10f;

        /// <summary>감옥 문 앞에 봉인석과 결계를 단다 (Jail.Awake가 부른다). 이미 있으면 그대로 둔다.</summary>
        public static void Attach(Jail jail, Transform bars)
        {
            if (jail == null || jail.GetComponentInChildren<JailSeal>(true) != null)
            {
                return;
            }

            JailSeal seal = Create(jail.transform, StoneLocal, JailScale, bars);
            seal._jail = jail;
        }

        /// <summary>감옥에 붙은 봉인 (없으면 null).</summary>
        public static JailSeal Of(Jail jail)
        {
            return jail != null ? jail.GetComponentInChildren<JailSeal>(true) : null;
        }

        /// <summary>창살 문 앞에 봉인석과 결계를 단다 (옛 오프닝 감방용, 문틀 기준 +Z가 바깥). 창살이 없으면 null.</summary>
        public static JailSeal Attach(Transform bars, float scale)
        {
            if (bars == null || bars.parent == null)
            {
                return null;
            }

            return Create(bars.parent, new Vector3(-1.6f, 0f, 1.3f), scale, bars);
        }

        /// <summary>Attach(창살, 크기)가 수정을 띄울 자리 (월드). 옛 오프닝 빌더가 쓴다.</summary>
        public static bool TryGetLockPoint(Transform bars, float scale, out Vector3 world)
        {
            world = default;
            if (bars == null || bars.parent == null)
            {
                return false;
            }

            world = bars.parent.TransformPoint(new Vector3(-1.6f, CrystalHeight * scale, 1.3f));
            return true;
        }

        private static JailSeal Create(Transform parent, Vector3 localPosition, float scale, Transform bars)
        {
            var go = new GameObject("Seal");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            JailSeal seal = go.AddComponent<JailSeal>();
            seal.Build(scale, bars);
            return seal;
        }

        /// <summary>수정 자리 (월드). 부수는 동작이 이곳을 겨눈다.</summary>
        public Vector3 CrystalPosition => _crystal != null ? _crystal.position : transform.position;

        /// <summary>
        /// 봉인석을 한 번 때렸다 (11/30, 플레이어가 부수는 동작 중에 부른다). 돌이 흔들리고 수정·문양이 번쩍인다.
        /// from이 있으면 그 자리에서 수정까지 빛줄기를 잠깐 긋는다 (화살·마법). 아직 깨지지 않았을 때만.
        /// </summary>
        public void Strike(float strength, Vector3? from = null)
        {
            if (_released)
            {
                return;
            }

            _strikeAt = Time.unscaledTime;
            _strikeStrength = Mathf.Clamp01(strength);
            if (from.HasValue)
            {
                ShowStreak(from.Value);
            }
        }

        /// <summary>달아오르기 시작해 delay초 뒤에 풀린다 (이미 시작했으면 무시).</summary>
        public void Break(float delay)
        {
            if (_startAt >= 0f)
            {
                return;
            }

            _startAt = Time.unscaledTime;
            _breakDelay = Mathf.Max(0f, delay);
        }

        private void OnEnable()
        {
            Jail.Unlocking += OnUnlocking;
        }

        private void OnDisable()
        {
            Jail.Unlocking -= OnUnlocking;
        }

        private void OnUnlocking(Jail jail)
        {
            if (jail != null && jail == _jail)
            {
                Break(JailBreakDelay);
            }
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;
            if (_released)
            {
                Release(now - _releasedAt, dt);
                return;
            }

            float heat = 0f;
            if (_startAt >= 0f)
            {
                heat = _breakDelay > 0f ? Mathf.Clamp01((now - _startAt) / _breakDelay) : 1f;
                if (heat >= 1f)
                {
                    Burst();
                    return;
                }
            }

            // 평소: 수정이 천천히 돌며 오르내리고, 문양·결계가 숨 쉬듯 빛난다. 풀리기 직전: 봉인석이 떨리고 깜빡이며 달아오른다
            float pulse = 0.75f + 0.25f * Mathf.Sin(now * 1.5f + _seed);
            float flicker = heat > 0f ? 0.65f + 0.35f * Mathf.Sin(now * 48f) : 1f;
            float strike = _strikeStrength * StrikeFadeAt(now);   // 맞은 직후 흔들림·번쩍임 (Strike)
            float hot = Mathf.Max(heat * heat, strike * 0.8f);
            _crystal.localPosition = new Vector3(0f, CrystalHeight + Mathf.Sin(now * 1.2f + _seed) * 0.05f, 0f);
            _crystal.localRotation = Quaternion.Euler(0f, now * (40f + heat * 400f), 0f) * Quaternion.Euler(45f, 0f, 45f);
            _stoneBody.localPosition = _stoneRest + new Vector3(Mathf.Sin(now * 87f), 0f, Mathf.Sin(now * 113f)) * (0.015f * heat + StrikeShake * strike);
            Paint(_runes, Color.Lerp(RuneIdle * pulse, RuneHot, hot) * flicker);
            Paint(_barrierRenderer, Color.Lerp(BarrierIdle * (0.8f + 0.2f * pulse), new Color(0.9f, 0.7f, 1f, 0.9f), Mathf.Max(heat, strike * 0.6f)) * flicker);
            _glow.intensity = Mathf.Lerp(IdleLight * pulse, 5f, Mathf.Max(heat, strike)) * flicker;
            UpdateStreak(now);
        }

        private float StrikeFadeAt(float now)
        {
            return Mathf.Clamp01(1f - (now - _strikeAt) / StrikeSeconds);
        }

        // 화살·마법이 수정에 꽂히는 빛줄기 (선 하나, 처음 쓸 때 만든다)
        private void ShowStreak(Vector3 from)
        {
            if (_streak == null)
            {
                var go = new GameObject("StrikeStreak");
                go.transform.SetParent(transform, false);
                _streak = go.AddComponent<LineRenderer>();
                _streak.sharedMaterial = _mote;
                _streak.positionCount = 2;
                _streak.useWorldSpace = true;
                _streak.numCapVertices = 2;
                _streak.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _streak.receiveShadows = false;
            }

            _streak.SetPosition(0, from);
            _streak.SetPosition(1, _crystal.position);
            _streak.enabled = true;
            _streakAt = Time.unscaledTime;
        }

        private void UpdateStreak(float now)
        {
            if (_streak == null || !_streak.enabled)
            {
                return;
            }

            float fade = 1f - (now - _streakAt) / StreakSeconds;
            if (fade <= 0f)
            {
                _streak.enabled = false;
                return;
            }

            var color = new Color(0.85f, 0.65f, 1f, fade);
            _streak.startColor = color * new Color(1f, 1f, 1f, 0.3f);
            _streak.endColor = color;
            _streak.startWidth = 0.04f * fade;
            _streak.endWidth = 0.12f * fade;
        }

        // 봉인이 풀리는 순간: 수정이 깨지고 빛이 번쩍인다
        private void Burst()
        {
            _released = true;
            _releasedAt = Time.unscaledTime;
            if (_streak != null)
            {
                _streak.enabled = false;
            }

            _stoneBody.localPosition = _stoneRest;
            _burst.Play();
            // 11/30: 결계가 깨지는 소리 (창살 소리와 함께)
            SoundManager.Play(SoundId.Gimmick_SealBreak, transform.position);
            _crystal.gameObject.SetActive(false);
            foreach (Transform shard in _shards)
            {
                shard.gameObject.SetActive(true);
                shard.position = _crystal.position;
                _shardVelocity.Add(Random.onUnitSphere * Random.Range(1.6f, 2.8f) + Vector3.up * 1.2f);
            }
        }

        // 풀린 뒤: 결계가 위아래로 접히며 사라지고, 수정 조각은 흩어져 떨어지고, 문양 빛은 꺼진다 (돌기둥은 남는다)
        private void Release(float after, float dt)
        {
            float collapse = Mathf.Clamp01(after / CollapseSeconds);
            _barrier.localScale = new Vector3(_barrierScale.x * (1f + collapse * 0.08f), _barrierScale.y * (1f - collapse * collapse), _barrierScale.z);
            Paint(_barrierRenderer, new Color(0.9f, 0.7f, 1f, 0.9f * (1f - collapse)));
            float fade = Mathf.Clamp01(1f - after / 0.6f);
            Paint(_runes, Color.Lerp(new Color(0.06f, 0.05f, 0.07f), RuneHot, fade));
            _glow.intensity = 8f * fade;

            float shardFade = Mathf.Clamp01(1f - after / ShardSeconds);
            for (int i = 0; i < _shards.Count; i++)
            {
                _shardVelocity[i] += Vector3.down * 9f * dt;
                _shards[i].position += _shardVelocity[i] * dt;
                _shards[i].Rotate(new Vector3(300f, 200f, 150f) * dt, Space.Self);
                _shards[i].localScale = Vector3.one * (0.09f * shardFade);
            }

            if (after > ShardSeconds && _barrier.gameObject.activeSelf)
            {
                _barrier.gameObject.SetActive(false);
                foreach (Transform shard in _shards)
                {
                    shard.gameObject.SetActive(false);
                }

                enabled = false;   // 꺼진 돌기둥만 남긴다
            }
        }

        private void Paint(Renderer[] renderers, Color color)
        {
            foreach (Renderer renderer in renderers)
            {
                Paint(renderer, color);
            }
        }

        private void Paint(Renderer renderer, Color color)
        {
            if (renderer == null)
            {
                return;
            }

            _block ??= new MaterialPropertyBlock();
            renderer.GetPropertyBlock(_block);
            _block.SetColor("_BaseColor", color);
            _block.SetColor("_EmissionColor", color);
            renderer.SetPropertyBlock(_block);
        }

        // ── 모양 만들기 ──

        private void Build(float scale, Transform bars)
        {
            EnsureMaterials();
            _seed = Random.Range(0f, 10f);
            var runes = new List<Renderer>();

            // 봉인석: 받침 두 단 + 위로 좁아지는 돌기둥 + 앞뒤 세로 문양 + 꼭대기 받침
            _stoneBody = new GameObject("SealStone").transform;
            _stoneBody.SetParent(transform, false);
            _stoneBody.localScale = Vector3.one * scale;
            _stoneRest = Vector3.zero;
            Part(_stoneBody, new Vector3(0f, 0.08f, 0f), new Vector3(0.62f, 0.16f, 0.62f), _stone);
            Part(_stoneBody, new Vector3(0f, 0.22f, 0f), new Vector3(0.46f, 0.12f, 0.46f), _stone);
            Part(_stoneBody, new Vector3(0f, 0.55f, 0f), new Vector3(0.3f, 0.56f, 0.3f), _stone);
            Part(_stoneBody, new Vector3(0f, 0.95f, 0f), new Vector3(0.24f, 0.3f, 0.24f), _stone);
            Part(_stoneBody, new Vector3(0f, 1.13f, 0f), new Vector3(0.34f, 0.06f, 0.34f), _stone);
            foreach (float side in new[] { -1f, 1f })
            {
                runes.Add(Part(_stoneBody, new Vector3(0f, 0.6f, 0.152f * side), new Vector3(0.05f, 0.42f, 0.01f), _rune));
                runes.Add(Part(_stoneBody, new Vector3(0.152f * side, 0.6f, 0f), new Vector3(0.01f, 0.42f, 0.05f), _rune));
                runes.Add(Part(_stoneBody, new Vector3(0f, 0.95f, 0.122f * side), new Vector3(0.07f, 0.07f, 0.01f), _rune, Quaternion.Euler(0f, 0f, 45f)));
            }

            // 떠 있는 수정 (마름모꼴 = 기울인 상자)
            _crystal = new GameObject("Crystal").transform;
            _crystal.SetParent(_stoneBody, false);
            _crystal.localPosition = new Vector3(0f, CrystalHeight, 0f);
            runes.Add(Part(_crystal, Vector3.zero, new Vector3(0.17f, 0.17f, 0.17f), _rune));
            _runes = runes.ToArray();

            // 깨질 때 흩어질 수정 조각 (처음엔 숨김)
            for (int i = 0; i < 7; i++)
            {
                Transform shard = new GameObject("CrystalShard").transform;
                shard.SetParent(transform, false);
                Part(shard, Vector3.zero, Vector3.one, _rune);
                shard.localScale = Vector3.one * 0.09f;
                shard.gameObject.SetActive(false);
                _shards.Add(shard);
            }

            _glow = new GameObject("SealGlow").AddComponent<Light>();
            _glow.transform.SetParent(_crystal, false);
            _glow.type = LightType.Point;
            _glow.color = LightColor;
            _glow.range = 3.5f;
            _glow.intensity = IdleLight;
            _glow.shadows = LightShadows.None;

            BuildBarrier(bars);

            _burst = CreateBurst();
            Paint(_runes, RuneIdle);
            Paint(_barrierRenderer, BarrierIdle);
        }

        // 창살 바로 바깥을 덮는 결계 판. 창살 메시 크기를 읽어 문 구멍에 맞춘다 (창살의 부모 = 문틀 기준 +Z가 바깥)
        private void BuildBarrier(Transform bars)
        {
            _barrier = new GameObject("Barrier").transform;
            var size = new Vector3(2.1f, 2.8f, 1f);
            if (bars != null && bars.parent != null && bars.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
            {
                Transform frame = bars.parent;
                Bounds bounds = filter.sharedMesh.bounds;
                Vector3 center = frame.InverseTransformPoint(bars.TransformPoint(bounds.center));
                float halfDepth = Mathf.Abs(frame.InverseTransformVector(bars.TransformVector(new Vector3(0f, 0f, bounds.extents.z))).z);
                Vector3 world = frame.InverseTransformVector(bars.TransformVector(bounds.size));
                size = new Vector3(Mathf.Abs(world.x), Mathf.Abs(world.y), 1f);
                _barrier.SetParent(frame, false);
                _barrier.localPosition = center + Vector3.forward * (halfDepth + BarrierOutward);
                _barrier.localRotation = Quaternion.Euler(0f, 180f, 0f);   // 판(Quad)의 앞면이 문 바깥(+Z)을 보게
            }
            else
            {
                _barrier.SetParent(transform.parent, false);
                _barrier.localPosition = new Vector3(2.15f, 1.4f, 0f);
                _barrier.localRotation = Quaternion.Euler(0f, -90f, 0f);
            }

            _barrier.SetParent(transform, true);
            _barrierScale = size;
            _barrier.localScale = Vector3.one;
            _barrier.localScale = new Vector3(size.x / _barrier.lossyScale.x, size.y / _barrier.lossyScale.y, 1f);
            _barrierScale = _barrier.localScale;

            // CreatePrimitive + Destroy는 충돌체가 프레임 끝까지 남아, 같은 프레임에 굽는 길찾기 지도가 문을 막힌 곳으로 굽는다.
            // 그러면 창살이 열려도 동료가 나올 길이 없다 (11/27 갇힘). 처음부터 충돌체 없이 만든다
            _barrierRenderer = VisualPrimitive.Create(PrimitiveType.Quad, _barrier, Vector3.zero, Quaternion.identity, Vector3.one, _barrierMaterial);
            _barrierRenderer.gameObject.name = "BarrierFace";
            _barrierRenderer.receiveShadows = false;
        }

        private static Renderer Part(Transform parent, Vector3 position, Vector3 scale, Material material, Quaternion? rotation = null)
        {
            // 충돌체 없이 만든다 (길찾기 지도를 막지 않게, VisualPrimitive 참고)
            return VisualPrimitive.Create(PrimitiveType.Cube, parent, position, rotation ?? Quaternion.identity, scale, material);
        }

        // 풀리는 순간 수정에서 사방으로 퍼지는 빛
        private ParticleSystem CreateBurst()
        {
            var go = new GameObject("SealBurst");
            go.transform.SetParent(_crystal, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.1f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.9f, 0.7f, 1f), new Color(0.55f, 0.35f, 1f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.useUnscaledTime = true;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 50) });
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.1f;
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = _mote;
            return ps;
        }

        // 결계 무늬: 가장자리가 밝고 가운데는 옅으며, 가로 줄무늬가 희미하게 지나간다 (가운데로 갇힌 캐릭터가 보이게)
        private static Texture2D BarrierTexture(List<Object> owned)
        {
            const int width = 32;
            const int height = 64;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "SealBarrier", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width;
                    float v = (y + 0.5f) / height;
                    float edge = Mathf.Max(Mathf.Pow(Mathf.Abs(u - 0.5f) * 2f, 6f), Mathf.Pow(Mathf.Abs(v - 0.5f) * 2f, 8f));
                    float lines = (y % 8 == 0) ? 0.18f : 0f;
                    float a = Mathf.Clamp01(0.1f + lines + edge * 0.9f);
                    pixels[y * width + x] = new Color(1f, 1f, 1f, a);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(false);
            owned.Add(texture);
            return texture;
        }

        // 머티리얼은 한 번만 만들어 모든 봉인이 같이 쓴다 (밝기는 봉인마다 PropertyBlock으로 바꾼다)
        private static void EnsureMaterials()
        {
            if (_stone != null)
            {
                return;
            }

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            _stone = new Material(lit) { name = "SealStone", hideFlags = HideFlags.HideAndDontSave };
            _stone.SetColor("_BaseColor", new Color(0.28f, 0.27f, 0.31f));
            _stone.SetFloat("_Smoothness", 0.15f);
            _rune = new Material(lit) { name = "SealRune", hideFlags = HideFlags.HideAndDontSave };
            _rune.EnableKeyword("_EMISSION");
            _rune.SetColor("_BaseColor", RuneIdle);
            _rune.SetColor("_EmissionColor", RuneIdle);

            var owned = new List<Object>();
            _mote = CutsceneUtility.ParticleMaterial(CutsceneUtility.SoftDot(owned), true, owned);
            _barrierMaterial = CutsceneUtility.ParticleMaterial(BarrierTexture(owned), true, owned);
            _barrierMaterial.name = "SealBarrier";
            if (_barrierMaterial.HasProperty("_Cull"))
            {
                _barrierMaterial.SetFloat("_Cull", 0f);   // 앞뒤 어느 쪽에서 봐도 보이게
            }
        }
    }
}
