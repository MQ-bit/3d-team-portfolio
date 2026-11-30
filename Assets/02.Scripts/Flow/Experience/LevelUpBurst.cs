using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 레벨업 강조 연출 (11/28 송재현). 레벨업하는 순간 캐릭터 자리에서 터지고, 그 뒤에 증강(레벨업 보상) 카드가 뜬다 (UI_LevelUpReward):
    /// 금빛 섬광(점광원)·발밑 바닥 광채 → 바닥에서 솟는 빛기둥 → 바닥에 퍼지는 충격파 고리 둘 → 소용돌이치며 오르는 불티·느린 빛 알갱이, 짧은 화면 흔들림.
    /// 그림은 모두 코드로 만든다 (Sprites/Default + 부드러운 원 무늬, 다른 런타임 표시(핑 고리 등)와 같은 방식). 끝나면 스스로 지운다.
    /// 카드가 떠서 게임이 멈춰도 끝까지 보이게 실제 시간으로 돈다 (파티클도 실제 시간). 값은 모두 연출 값이다.
    /// </summary>
    public sealed class LevelUpBurst : MonoBehaviour
    {
        private const float Lifetime = 2.2f;
        private const float RingSeconds = 0.55f;
        private const float RingRadius = 5.5f;
        private const int RingSegments = 72;
        private const float PillarHeight = 7f;
        private const float PillarSeconds = 0.9f;
        private const float FlashSeconds = 0.7f;
        private const float FlashIntensity = 14f;
        private const float GlowRadius = 3.6f;
        private const float GlowSeconds = 0.75f;
        private static readonly Color Gold = new(1f, 0.82f, 0.38f, 1f);
        private static readonly Color Ember = new(1f, 0.55f, 0.2f, 1f);
        private static Material _material;

        private Transform _target;
        private float _age;
        private Light _light;
        private LineRenderer _ring;
        private LineRenderer _ringInner;
        private LineRenderer _pillar;
        private LineRenderer _pillarCore;
        private Transform _glow;
        private Material _glowMaterial;

        /// <summary>target(플레이어) 발밑에서 터뜨린다. 연출은 target을 따라간다.</summary>
        public static void Play(Transform target)
        {
            if (target == null)
            {
                return;
            }

            var go = new GameObject("LevelUpBurst");
            go.transform.position = target.position;
            go.AddComponent<LevelUpBurst>().Build(target);
            CameraShake.Play(ShakeKind.BerserkSlash, target.gameObject, target.position, Vector3.zero);
        }

        private static Material SharedMaterial
        {
            get
            {
                if (_material == null)
                {
                    var shader = Shader.Find("Sprites/Default");
                    _material = new Material(shader) { name = "LevelUpBurst", mainTexture = UIKit.SoftGlow.texture };
                }

                return _material;
            }
        }

        private void Build(Transform target)
        {
            _target = target;

            _light = new GameObject("Flash").AddComponent<Light>();
            _light.transform.SetParent(transform, false);
            _light.transform.localPosition = Vector3.up * 1.4f;
            _light.type = LightType.Point;
            _light.color = Gold;
            _light.range = 9f;
            _light.intensity = 0f;
            _light.shadows = LightShadows.None;

            _ring = CreateLine("Shockwave", RingSegments + 1, true);
            _ringInner = CreateLine("ShockwaveInner", RingSegments + 1, true);
            _pillar = CreateLine("Pillar", 2, false);
            _pillarCore = CreateLine("PillarCore", 2, false);
            CreateGlow();

            CreateSparks();
            CreateMotes();
            Tick();
        }

        private LineRenderer CreateLine(string objectName, int points, bool loop)
        {
            LineRenderer line = new GameObject(objectName).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.useWorldSpace = false;
            line.loop = loop;
            line.positionCount = points;
            line.sharedMaterial = SharedMaterial;
            line.textureMode = LineTextureMode.Stretch;
            line.alignment = loop ? LineAlignment.TransformZ : LineAlignment.View;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 2;
            if (loop)
            {
                line.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // 바닥에 눕힌다
            }

            return line;
        }

        // 발밑 바닥 광채: 부드러운 원이 퍼지며 사라진다
        private void CreateGlow()
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(quad.GetComponent<Collider>());
            quad.name = "GroundGlow";
            _glow = quad.transform;
            _glow.SetParent(transform, false);
            _glow.localPosition = Vector3.up * 0.05f;
            _glow.localRotation = Quaternion.Euler(90f, 0f, 0f);
            MeshRenderer renderer = quad.GetComponent<MeshRenderer>();
            _glowMaterial = new Material(SharedMaterial);
            renderer.sharedMaterial = _glowMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void OnDestroy()
        {
            if (_glowMaterial != null)
            {
                Destroy(_glowMaterial);
            }
        }

        // 소용돌이치며 솟는 불티 (한 번에 터진다)
        private void CreateSparks()
        {
            ParticleSystem sparks = CreateParticles("Sparks");
            ParticleSystem.MainModule main = sparks.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.28f);
            main.startColor = new ParticleSystem.MinMaxGradient(Gold, Ember);
            main.gravityModifier = 0.35f;
            main.maxParticles = 180;

            ParticleSystem.EmissionModule emission = sparks.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 140) });

            ParticleSystem.ShapeModule shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 28f;
            shape.radius = 0.7f;
            shape.rotation = new Vector3(-90f, 0f, 0f);   // 위로

            ParticleSystem.VelocityOverLifetimeModule velocity = sparks.velocityOverLifetime;
            velocity.enabled = true;
            velocity.orbitalY = new ParticleSystem.MinMaxCurve(4f);   // 소용돌이
            velocity.space = ParticleSystemSimulationSpace.Local;

            FadeOut(sparks);
            ParticleSystemRenderer renderer = sparks.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.06f;
            renderer.lengthScale = 1.5f;
            sparks.Play();
        }

        // 천천히 떠오르는 빛 알갱이 (조금 늦게, 넓게)
        private void CreateMotes()
        {
            ParticleSystem motes = CreateParticles("Motes");
            ParticleSystem.MainModule main = motes.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.4f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.6f, 0.9f), new Color(1f, 0.7f, 0.3f, 0.7f));
            main.gravityModifier = -0.15f;
            main.maxParticles = 60;

            ParticleSystem.EmissionModule emission = motes.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0.12f, 40) });

            ParticleSystem.ShapeModule shape = motes.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 2.2f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            FadeOut(motes);
            motes.Play();
        }

        private ParticleSystem CreateParticles(string objectName)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * 0.1f;
            ParticleSystem particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = particles.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.useUnscaledTime = true;   // 카드가 떠 게임이 멈춰도 계속 흩날린다
            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 0f;
            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = SharedMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return particles;
        }

        private static void FadeOut(ParticleSystem particles)
        {
            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
        }

        private void Update()
        {
            _age += Time.unscaledDeltaTime;
            if (_age >= Lifetime)
            {
                Destroy(gameObject);
                return;
            }

            Tick();
        }

        private void Tick()
        {
            if (_target != null)
            {
                transform.position = _target.position;
            }

            // 섬광: 확 밝아졌다가 빠르게 꺼진다
            float flash = Mathf.Clamp01(_age / FlashSeconds);
            _light.intensity = FlashIntensity * (flash < 0.12f ? flash / 0.12f : Mathf.Pow(1f - (flash - 0.12f) / 0.88f, 2f));

            // 충격파: 바깥 고리가 먼저, 안쪽 고리가 조금 늦게 퍼진다
            DrawRing(_ring, _age / RingSeconds, RingRadius, 0.65f);
            DrawRing(_ringInner, (_age - 0.12f) / (RingSeconds * 1.2f), RingRadius * 0.7f, 0.35f);

            // 바닥 광채: 빠르게 커지며 옅어진다
            float g = Mathf.Clamp01(_age / GlowSeconds);
            _glow.localScale = Vector3.one * (GlowRadius * 2f * Mathf.Lerp(0.5f, 1.25f, 1f - Mathf.Pow(1f - g, 2f)));
            _glowMaterial.color = new Color(Gold.r, Gold.g, Gold.b, 0.85f * (1f - g));

            // 빛기둥: 바닥에서 위로 솟았다가 가늘어지며 사라진다
            float p = Mathf.Clamp01(_age / PillarSeconds);
            float rise = 1f - Mathf.Pow(1f - Mathf.Clamp01(p / 0.25f), 3f);
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 1f, p));
            DrawPillar(_pillar, rise, 2.6f * fade, new Color(Gold.r, Gold.g, Gold.b, 0.55f * fade));
            DrawPillar(_pillarCore, rise, 0.9f * fade, new Color(1f, 0.97f, 0.85f, 0.9f * fade));
        }

        private static void DrawRing(LineRenderer ring, float t, float radius, float width)
        {
            t = Mathf.Clamp01(t);
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            float r = Mathf.Lerp(0.3f, radius, eased);
            float alpha = t <= 0f ? 0f : 1f - t;
            ring.startWidth = ring.endWidth = Mathf.Lerp(width, width * 0.15f, t);
            Color color = new(Gold.r, Gold.g, Gold.b, alpha);
            ring.startColor = ring.endColor = color;
            for (int i = 0; i <= RingSegments; i++)
            {
                float a = i * Mathf.PI * 2f / RingSegments;
                ring.SetPosition(i, new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, -0.06f));   // 눕힌 좌표계에서 -Z = 바닥 위
            }
        }

        private static void DrawPillar(LineRenderer pillar, float rise, float width, Color color)
        {
            pillar.SetPosition(0, Vector3.zero);
            pillar.SetPosition(1, Vector3.up * (PillarHeight * rise));
            pillar.startWidth = width;
            pillar.endWidth = width * 0.2f;
            pillar.startColor = color;
            pillar.endColor = new Color(color.r, color.g, color.b, 0f);
        }
    }
}
