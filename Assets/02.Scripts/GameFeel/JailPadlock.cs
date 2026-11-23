using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 감옥 창살에 걸린 3D 자물쇠와 부서지는 연출 (11/23, 예전 공중에 뜨는 2D 자물쇠 JailLockBreakVfx를 대신한다).
    /// - 감옥(Jail)이 켜질 때 창살 앞 가운데에 쇠 자물쇠(몸통·고리·열쇠 구멍)를 단다. 닫힌 감옥에는 늘 자물쇠가 보인다.
    /// - 감옥을 열면(Jail.Unlocking) 자물쇠가 덜컥거리다가 Jail.UnlockSeconds 직전에 터진다:
    ///   고리는 위로 튀어 돌며 날아가고, 몸통은 떨어지며 구르고, 불티·먼지가 튀고 짧게 불빛이 번쩍인다. 그 순간 창살이 열린다.
    /// 모양은 기본 도형으로 코드에서 만든다 (에셋 없음, 충돌체 없음). 실제 시간으로 움직인다. 수치는 모두 연출 값이다.
    /// </summary>
    public sealed class JailPadlock : MonoBehaviour
    {
        // ── 배치 (감옥 기준, 감옥 앞 = +X) ──
        private static readonly Vector3 LocalPosition = new Vector3(2.16f, 1.15f, 0f);
        private const float BodyWidth = 0.34f;
        private const float BodyHeight = 0.3f;
        private const float BodyDepth = 0.14f;
        private const float LockScale = 1.45f;       // 멀리서도 보이게 실제보다 크게

        // ── 시간 (초) ──
        private const float RattleSeconds = 0.4f;
        private const float BreakTime = Jail.UnlockSeconds - 0.06f;
        private const float EndTime = BreakTime + 1.2f;
        private const float Gravity = 9f;

        private static Material _iron;
        private static Material _brass;
        private static Material _spark;
        private static Material _dust;

        private Jail _jail;
        private Transform _body;
        private Transform _shackle;
        private Light _flash;
        private ParticleSystem _sparks;
        private ParticleSystem _smoke;
        private float _breakAt = -1f;
        private bool _burst;
        private Vector3 _bodyVelocity;
        private Vector3 _shackleVelocity;
        private Vector3 _bodySpin;
        private Vector3 _shackleSpin;
        private Vector3 _restPosition;

        /// <summary>감옥에 자물쇠를 단다 (Jail.Awake가 부른다). 이미 있으면 그대로 둔다.</summary>
        public static void Attach(Jail jail)
        {
            if (jail == null || jail.GetComponentInChildren<JailPadlock>(true) != null)
            {
                return;
            }

            var go = new GameObject("Padlock");
            go.transform.SetParent(jail.transform, false);
            go.transform.localPosition = LocalPosition;
            go.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);   // 자물쇠 앞(+Z)이 감옥 앞(+X)을 본다
            go.transform.localScale = Vector3.one * LockScale;
            go.AddComponent<JailPadlock>().Build(jail);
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
            if (jail == _jail && _breakAt < 0f)
            {
                _breakAt = Time.unscaledTime;
                _restPosition = transform.localPosition;
            }
        }

        private void Update()
        {
            if (_breakAt < 0f)
            {
                return;
            }

            float t = Time.unscaledTime - _breakAt;
            float dt = Time.unscaledDeltaTime;
            if (t < BreakTime)
            {
                // 덜컥거림: 점점 세게 흔들린다
                float strength = Mathf.Clamp01(t / RattleSeconds);
                float shake = Mathf.Sin(t * 70f) * 14f * strength;
                transform.localRotation = Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(0f, 0f, shake);
                transform.localPosition = _restPosition + Vector3.up * (Mathf.Abs(Mathf.Sin(t * 35f)) * 0.03f * strength);
                return;
            }

            if (!_burst)
            {
                Burst();
            }

            // 날아가는 조각
            _bodyVelocity += Vector3.down * Gravity * dt;
            _shackleVelocity += Vector3.down * Gravity * dt;
            _body.position += _bodyVelocity * dt;
            _shackle.position += _shackleVelocity * dt;
            _body.Rotate(_bodySpin * dt, Space.World);
            _shackle.Rotate(_shackleSpin * dt, Space.World);

            float after = t - BreakTime;
            if (_flash != null)
            {
                _flash.intensity = Mathf.Max(0f, 6f * (1f - after / 0.25f));
            }

            // 바닥 아래로 내려가기 전에 작아지며 사라진다
            float shrink = Mathf.Clamp01(1f - (after - 0.6f) / 0.4f);
            _body.localScale = Vector3.one * shrink;
            _shackle.localScale = Vector3.one * shrink;

            if (t > EndTime)
            {
                Destroy(gameObject);
            }
        }

        private void Burst()
        {
            _burst = true;
            Vector3 outward = transform.forward;
            _body.SetParent(null, true);
            _shackle.SetParent(null, true);
            _bodyVelocity = outward * 1.4f + Vector3.up * 1.6f;
            _shackleVelocity = outward * 0.8f + Vector3.up * 4.2f + transform.right * 0.6f;
            _bodySpin = new Vector3(260f, 120f, 340f);
            _shackleSpin = new Vector3(-400f, 600f, 180f);
            _sparks.Play();
            _smoke.Play();
            Destroy(_body.gameObject, EndTime - BreakTime + 0.1f);
            Destroy(_shackle.gameObject, EndTime - BreakTime + 0.1f);
        }

        // ── 모양 만들기 ──

        private void Build(Jail jail)
        {
            _jail = jail;
            EnsureMaterials();

            // 몸통 (쇠) + 앞판 (놋쇠) + 열쇠 구멍
            _body = new GameObject("Body").transform;
            _body.SetParent(transform, false);
            Part(PrimitiveType.Cube, _body, Vector3.zero, new Vector3(BodyWidth, BodyHeight, BodyDepth), _iron);
            Part(PrimitiveType.Cube, _body, new Vector3(0f, 0f, BodyDepth * 0.5f + 0.005f), new Vector3(BodyWidth * 0.8f, BodyHeight * 0.75f, 0.02f), _brass);
            Part(PrimitiveType.Cylinder, _body, new Vector3(0f, 0.02f, BodyDepth * 0.5f + 0.018f), new Vector3(0.05f, 0.006f, 0.05f), _iron, Quaternion.Euler(90f, 0f, 0f));
            Part(PrimitiveType.Cube, _body, new Vector3(0f, -0.035f, BodyDepth * 0.5f + 0.018f), new Vector3(0.018f, 0.05f, 0.012f), _iron);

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

            _flash = new GameObject("Flash").AddComponent<Light>();
            _flash.transform.SetParent(transform, false);
            _flash.transform.localPosition = new Vector3(0f, 0f, 0.4f);
            _flash.type = LightType.Point;
            _flash.color = new Color(1f, 0.7f, 0.35f);
            _flash.range = 4f;
            _flash.intensity = 0f;
            _flash.shadows = LightShadows.None;

            _sparks = CreateSparks();
            _smoke = CreateSmoke();
        }

        private static void Part(PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material, Quaternion? rotation = null)
        {
            var part = GameObject.CreatePrimitive(type);
            Object.Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = rotation ?? Quaternion.identity;
            part.transform.localScale = scale;
            MeshRenderer renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private ParticleSystem CreateSparks()
        {
            var go = new GameObject("Sparks");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.05f, 0.1f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.5f, 0.15f));
            main.gravityModifier = 1.4f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.useUnscaledTime = true;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });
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
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            main.startColor = new Color(0.55f, 0.5f, 0.45f, 0.45f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.useUnscaledTime = true;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 8) });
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

        // 머티리얼은 한 번만 만들어 모든 자물쇠가 같이 쓴다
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

            var owned = new List<Object>();
            Texture2D dot = CutsceneUtility.SoftDot(owned);
            _spark = CutsceneUtility.ParticleMaterial(dot, true, owned);
            _dust = CutsceneUtility.ParticleMaterial(dot, false, owned);
        }
    }
}
