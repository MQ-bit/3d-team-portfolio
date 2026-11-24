using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 감옥 창살에 걸린 3D 자물쇠와 부서지는 연출 (11/23 JailLockBreakVfx 대체, 11/24 개선).
    /// - 감옥(Jail)이 켜질 때 창살 앞 가운데에 쇠 자물쇠(몸통·놋쇠 앞판·열쇠 구멍·고리)를 단다. 닫힌 감옥에는 늘 자물쇠가 보인다.
    /// - 감옥을 열면(Jail.Unlocking) 자물쇠가 점점 세게 덜컥거리며 몸통에 붉은 금이 달아오르다가 Jail.UnlockSeconds 직전에 터진다:
    ///   고리는 위로 튀어 돌며 날아가고, 몸통은 두 쪽으로 갈라져 떨어지고, 쇳조각·불티·먼지가 튀고 불빛이 번쩍인다. 그 순간 창살이 열린다.
    /// - 오프닝처럼 Jail이 없는 곳은 Create로 달고 Break로 터뜨린다 (직업 선택 무대는 Jail을 그대로 써서 같은 연출이 나온다).
    /// 모양은 기본 도형으로 코드에서 만든다 (에셋 없음, 충돌체 없음). 실제 시간으로 움직인다. 수치는 모두 연출 값이다.
    /// </summary>
    public sealed class JailPadlock : MonoBehaviour
    {
        // ── 배치 (감옥 기준, 감옥 앞 = +X) ──
        private static readonly Vector3 JailLocalPosition = new Vector3(2.16f, 1.15f, 0f);   // 창살 크기를 못 쟀을 때만 쓰는 자리
        private const float LockHeightRatio = 0.29f;   // 창살(벽 모델) 높이의 이 비율에 건다
        private const float LockOutward = 0.16f;       // 창살 가운데에서 바깥(+X)으로 떨어진 거리 (m)
        private const float BodyWidth = 0.34f;
        private const float BodyHeight = 0.3f;
        private const float BodyDepth = 0.14f;
        private const float JailLockScale = 1.45f;   // 멀리서도 보이게 실제보다 크게

        // ── 시간 (초) ──
        private const float JailBreakDelay = Jail.UnlockSeconds - 0.06f;
        private const float RattleRampSeconds = 0.4f;
        private const float FlyingSeconds = 1.2f;
        private const float Gravity = 9f;

        private static Material _iron;
        private static Material _brass;
        private static Material _crack;
        private static Material _spark;
        private static Material _dust;

        private Jail _jail;
        private Transform _bodyLeft;
        private Transform _bodyRight;
        private Transform _shackle;
        private readonly List<Transform> _chips = new List<Transform>();
        private readonly List<Vector3> _chipVelocity = new List<Vector3>();
        private Renderer[] _cracks;
        private Light _flash;
        private ParticleSystem _sparks;
        private ParticleSystem _embers;
        private ParticleSystem _smoke;
        private MaterialPropertyBlock _block;
        private float _startAt = -1f;
        private float _breakDelay;
        private bool _burst;
        private float _burstAt;
        private Vector3 _leftVelocity;
        private Vector3 _rightVelocity;
        private Vector3 _shackleVelocity;
        private Vector3 _leftSpin;
        private Vector3 _rightSpin;
        private Vector3 _shackleSpin;
        private Vector3 _restPosition;
        private Quaternion _restRotation;

        /// <summary>감옥에 자물쇠를 단다 (Jail.Awake가 부른다). 이미 있으면 그대로 둔다.</summary>
        public static void Attach(Jail jail, Bounds gateBounds)
        {
            if (jail == null || jail.GetComponentInChildren<JailPadlock>(true) != null)
            {
                return;
            }

            // 자물쇠 앞(+Z)이 감옥 앞(+X)을 본다
            Vector3 position = gateBounds.size.y > 0f
                ? new Vector3(gateBounds.center.x + LockOutward, gateBounds.min.y + gateBounds.size.y * LockHeightRatio, gateBounds.center.z)
                : JailLocalPosition;
            JailPadlock padlock = Create(jail.transform, position, Quaternion.Euler(0f, 90f, 0f), JailLockScale);
            padlock._jail = jail;
        }

        /// <summary>parent 아래에 자물쇠를 단다. 자물쇠 앞면(+Z)이 rotation 방향을 본다. 터뜨리려면 Break를 부른다.</summary>
        public static JailPadlock Create(Transform parent, Vector3 localPosition, Quaternion localRotation, float scale)
        {
            var go = new GameObject("Padlock");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = Vector3.one * scale;
            JailPadlock padlock = go.AddComponent<JailPadlock>();
            padlock.Build();
            return padlock;
        }

        /// <summary>덜컥거리기 시작해 delay초 뒤에 터진다 (이미 시작했으면 무시).</summary>
        public void Break(float delay)
        {
            if (_startAt >= 0f)
            {
                return;
            }

            _startAt = Time.unscaledTime;
            _breakDelay = Mathf.Max(0f, delay);
            _restPosition = transform.localPosition;
            _restRotation = transform.localRotation;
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
            if (_startAt < 0f)
            {
                return;
            }

            float t = Time.unscaledTime - _startAt;
            if (t < _breakDelay)
            {
                Rattle(t);
                return;
            }

            if (!_burst)
            {
                Burst();
            }

            Fly(Time.unscaledTime - _burstAt, Time.unscaledDeltaTime);
        }

        // 덜컥거림: 점점 세게 흔들리고, 금이 붉게 달아오른다
        private void Rattle(float t)
        {
            float strength = Mathf.Clamp01(t / RattleRampSeconds);
            float shake = (Mathf.Sin(t * 70f) * 14f + Mathf.Sin(t * 113f) * 5f) * strength;
            transform.localRotation = _restRotation * Quaternion.Euler(0f, 0f, shake);
            transform.localPosition = _restPosition + transform.parent.InverseTransformVector(Vector3.up) * (Mathf.Abs(Mathf.Sin(t * 35f)) * 0.03f * strength);

            float glow = _breakDelay > 0f ? Mathf.Clamp01(t / _breakDelay) : 1f;
            SetCrackGlow(glow * glow);
        }

        private void Burst()
        {
            _burst = true;
            _burstAt = Time.unscaledTime;
            Vector3 outward = transform.forward;
            Vector3 side = transform.right;

            foreach (Transform piece in new[] { _bodyLeft, _bodyRight, _shackle })
            {
                piece.SetParent(null, true);
            }

            _leftVelocity = outward * 1.3f + Vector3.up * 1.8f - side * 1.1f;
            _rightVelocity = outward * 1.5f + Vector3.up * 1.4f + side * 1.2f;
            _shackleVelocity = outward * 0.8f + Vector3.up * 4.4f + side * 0.5f;
            _leftSpin = new Vector3(260f, 120f, -380f);
            _rightSpin = new Vector3(-220f, -160f, 420f);
            _shackleSpin = new Vector3(-400f, 600f, 180f);

            for (int i = 0; i < _chips.Count; i++)
            {
                _chips[i].SetParent(null, true);
                float angle = (i + 0.5f) / _chips.Count * Mathf.PI * 2f;
                _chipVelocity.Add(outward * Random.Range(1.5f, 2.8f) + (side * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle)) * Random.Range(1.5f, 2.6f));
            }

            SetCrackGlow(1f);
            _sparks.Play();
            _embers.Play();
            _smoke.Play();
            SoundManager.Play(SoundId.Gimmick_LockBreak, transform.position);

            float life = FlyingSeconds + 0.1f;
            foreach (Transform piece in new[] { _bodyLeft, _bodyRight, _shackle })
            {
                Destroy(piece.gameObject, life);
            }

            foreach (Transform chip in _chips)
            {
                Destroy(chip.gameObject, life);
            }
        }

        // 날아가는 조각. 바닥 아래로 내려가기 전에 작아지며 사라진다
        private void Fly(float after, float dt)
        {
            Vector3 fall = Vector3.down * Gravity * dt;
            _leftVelocity += fall;
            _rightVelocity += fall;
            _shackleVelocity += fall;
            Move(_bodyLeft, _leftVelocity, _leftSpin, dt);
            Move(_bodyRight, _rightVelocity, _rightSpin, dt);
            Move(_shackle, _shackleVelocity, _shackleSpin, dt);
            for (int i = 0; i < _chips.Count; i++)
            {
                _chipVelocity[i] += fall;
                Move(_chips[i], _chipVelocity[i], new Vector3(500f, 300f, 200f), dt);
            }

            if (_flash != null)
            {
                _flash.intensity = Mathf.Max(0f, 9f * (1f - after / 0.3f));
            }

            // 갈라진 면의 금은 식어 간다
            SetCrackGlow(Mathf.Clamp01(1f - after / 0.5f));

            float shrink = Mathf.Clamp01(1f - (after - 0.6f) / 0.4f);
            foreach (Transform piece in new[] { _bodyLeft, _bodyRight, _shackle })
            {
                if (piece != null)
                {
                    piece.localScale = Vector3.one * transform.lossyScale.x * shrink;
                }
            }

            if (after > FlyingSeconds)
            {
                Destroy(gameObject);
            }
        }

        private static void Move(Transform piece, Vector3 velocity, Vector3 spin, float dt)
        {
            if (piece == null)
            {
                return;
            }

            piece.position += velocity * dt;
            piece.Rotate(spin * dt, Space.World);
        }

        private void SetCrackGlow(float amount)
        {
            if (_cracks == null)
            {
                return;
            }

            _block ??= new MaterialPropertyBlock();
            var color = Color.Lerp(new Color(0.08f, 0.05f, 0.04f), new Color(1f, 0.45f, 0.12f) * 4f, amount);
            foreach (Renderer crack in _cracks)
            {
                if (crack == null)
                {
                    continue;
                }

                crack.GetPropertyBlock(_block);
                _block.SetColor("_BaseColor", color);
                _block.SetColor("_EmissionColor", color);
                crack.SetPropertyBlock(_block);
            }
        }

        // ── 모양 만들기 ──

        private void Build()
        {
            EnsureMaterials();

            // 몸통은 처음부터 좌우 두 쪽으로 만들어 두고, 터질 때 따로 날린다 (붙어 있을 때는 한 덩어리로 보인다)
            float half = BodyWidth * 0.5f;
            _bodyLeft = BodyHalf("BodyLeft", -half * 0.5f, half);
            _bodyRight = BodyHalf("BodyRight", half * 0.5f, half);

            // 열쇠 구멍 (오른쪽 조각에 붙는다)
            Part(PrimitiveType.Cylinder, _bodyRight, new Vector3(-half * 0.5f, 0.02f, BodyDepth * 0.5f + 0.018f), new Vector3(0.05f, 0.006f, 0.05f), _iron, Quaternion.Euler(90f, 0f, 0f));
            Part(PrimitiveType.Cube, _bodyRight, new Vector3(-half * 0.5f, -0.035f, BodyDepth * 0.5f + 0.018f), new Vector3(0.018f, 0.05f, 0.012f), _iron);

            // 금: 갈라질 자리를 따라 지그재그로 (처음엔 거의 안 보이다가 달아오른다)
            var cracks = new List<Renderer>();
            float front = BodyDepth * 0.5f + 0.02f;
            cracks.Add(Part(PrimitiveType.Cube, transform, new Vector3(0.01f, 0.08f, front), new Vector3(0.012f, 0.12f, 0.01f), _crack, Quaternion.Euler(0f, 0f, 12f)));
            cracks.Add(Part(PrimitiveType.Cube, transform, new Vector3(-0.012f, -0.05f, front), new Vector3(0.012f, 0.13f, 0.01f), _crack, Quaternion.Euler(0f, 0f, -15f)));
            cracks.Add(Part(PrimitiveType.Cube, transform, new Vector3(0.06f, 0.0f, front), new Vector3(0.07f, 0.01f, 0.01f), _crack, Quaternion.Euler(0f, 0f, 25f)));
            _cracks = cracks.ToArray();

            // 고리: 양쪽 기둥 + 위 아치 (원기둥 세 개)
            _shackle = new GameObject("Shackle").transform;
            _shackle.SetParent(transform, false);
            float legX = BodyWidth * 0.32f;
            float legHeight = 0.16f;
            foreach (float x in new[] { -legX, legX })
            {
                Part(PrimitiveType.Cylinder, _shackle, new Vector3(x, BodyHeight * 0.5f + legHeight * 0.5f, 0f), new Vector3(0.045f, legHeight * 0.5f, 0.045f), _iron);
            }

            Part(PrimitiveType.Cylinder, _shackle, new Vector3(0f, BodyHeight * 0.5f + legHeight, 0f), new Vector3(0.045f, legX, 0.045f), _iron, Quaternion.Euler(0f, 0f, 90f));

            // 터질 때 튀는 쇳조각 (안쪽에 숨겨 둔다)
            for (int i = 0; i < 5; i++)
            {
                Transform chip = new GameObject("Chip").transform;
                chip.SetParent(transform, false);
                chip.localPosition = new Vector3(Random.Range(-0.08f, 0.08f), Random.Range(-0.08f, 0.08f), 0f);
                Part(PrimitiveType.Cube, chip, Vector3.zero, Vector3.one * Random.Range(0.03f, 0.05f), i % 2 == 0 ? _iron : _brass);
                _chips.Add(chip);
            }

            _flash = new GameObject("Flash").AddComponent<Light>();
            _flash.transform.SetParent(transform, false);
            _flash.transform.localPosition = new Vector3(0f, 0f, 0.4f);
            _flash.type = LightType.Point;
            _flash.color = new Color(1f, 0.6f, 0.3f);
            _flash.range = 5f;
            _flash.intensity = 0f;
            _flash.shadows = LightShadows.None;

            _sparks = CreateSparks("Sparks", 45, new Vector2(3f, 7f), new Vector2(0.25f, 0.6f), 1.4f);
            _embers = CreateSparks("Embers", 14, new Vector2(0.6f, 1.6f), new Vector2(0.6f, 1.2f), 0.25f);
            _smoke = CreateSmoke();
            SetCrackGlow(0f);
        }

        // 몸통 반쪽: 쇠 몸통 + 놋쇠 앞판
        private Transform BodyHalf(string name, float centerX, float width)
        {
            Transform half = new GameObject(name).transform;
            half.SetParent(transform, false);
            half.localPosition = new Vector3(centerX, 0f, 0f);
            Part(PrimitiveType.Cube, half, Vector3.zero, new Vector3(width, BodyHeight, BodyDepth), _iron);
            Part(PrimitiveType.Cube, half, new Vector3(0f, 0f, BodyDepth * 0.5f + 0.005f), new Vector3(width * 0.8f, BodyHeight * 0.75f, 0.02f), _brass);
            return half;
        }

        private static Renderer Part(PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material, Quaternion? rotation = null)
        {
            // 충돌체 없이 만든다 (길찾기 지도를 막지 않게, VisualPrimitive 참고)
            return VisualPrimitive.Create(type, parent, position, rotation ?? Quaternion.identity, scale, material);
        }

        private ParticleSystem CreateSparks(string name, short count, Vector2 speed, Vector2 lifetime, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.05f, 0.1f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.x, lifetime.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.45f, 0.12f));
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.useUnscaledTime = true;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, count) });
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.08f;
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _spark;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.04f;
            renderer.lengthScale = 1.5f;
            return ps;
        }

        private ParticleSystem CreateSmoke()
        {
            var go = new GameObject("Dust");
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.startColor = new Color(0.55f, 0.5f, 0.45f, 0.45f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.useUnscaledTime = true;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 12) });
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f;
            ParticleSystem.ColorOverLifetimeModule color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.4f));
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = _dust;
            return ps;
        }

        // 머티리얼은 한 번만 만들어 모든 자물쇠가 같이 쓴다 (금의 밝기는 자물쇠마다 PropertyBlock으로 바꾼다)
        private static void EnsureMaterials()
        {
            if (_iron != null)
            {
                return;
            }

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            _iron = new Material(lit) { name = "PadlockIron", hideFlags = HideFlags.HideAndDontSave };
            _iron.SetColor("_BaseColor", new Color(0.2f, 0.19f, 0.19f));
            _iron.SetFloat("_Metallic", 0.8f);
            _iron.SetFloat("_Smoothness", 0.45f);
            _brass = new Material(lit) { name = "PadlockBrass", hideFlags = HideFlags.HideAndDontSave };
            _brass.SetColor("_BaseColor", new Color(0.55f, 0.4f, 0.16f));
            _brass.SetFloat("_Metallic", 0.9f);
            _brass.SetFloat("_Smoothness", 0.55f);
            _crack = new Material(lit) { name = "PadlockCrack", hideFlags = HideFlags.HideAndDontSave };
            _crack.EnableKeyword("_EMISSION");
            _crack.SetColor("_BaseColor", new Color(0.08f, 0.05f, 0.04f));
            _crack.SetColor("_EmissionColor", Color.black);

            var owned = new List<Object>();
            Texture2D dot = CutsceneUtility.SoftDot(owned);
            _spark = CutsceneUtility.ParticleMaterial(dot, true, owned);
            _dust = CutsceneUtility.ParticleMaterial(dot, false, owned);
        }
    }
}
