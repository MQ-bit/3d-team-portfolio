using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 회복 연출 한 번 (11/28 송재현). 발밑에서 빛 알갱이가 솟고 가슴께가 잠깐 환해진다.
    /// 최대 체력·최대 자원 증강을 골라 늘어난 만큼 채워질 때 HeroUpgrades가 부른다 (체력은 초록, 자원은 직업색).
    /// 입자는 코드로 만들고 다 재생되면 스스로 사라진다. 값은 모두 연출 값이라 코드에 둔다.
    /// </summary>
    public static class RecoveryBurst
    {
        public static readonly Color HealthColor = new Color(0.45f, 1f, 0.5f);

        private const int Motes = 26;
        private const float MoteRadius = 0.6f;
        private const float GlowHeight = 1.1f;
        private const float GlowSize = 2.4f;
        private const float LightRange = 4f;
        private const float LightIntensity = 4f;
        private const float Seconds = 0.9f;

        /// <summary>target 몸에 color 빛으로 회복 연출을 한 번 띄운다. material이 없으면 하지 않는다.</summary>
        public static void Play(Transform target, Color color, Material material)
        {
            if (target == null || material == null)
            {
                return;
            }

            // 11/30: 회복 소리 (제단 회복과 같은 소리)
            SoundManager.Play(SoundId.Gimmick_Heal, target.position);

            var root = new GameObject("RecoveryBurst");
            root.transform.SetParent(target, false);
            Object.Destroy(root, Seconds + 0.6f);

            ParticleSystem motes = Create(root.transform, "Motes", Vector3.up * 0.1f, material);
            ParticleSystem.MainModule main = motes.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, Seconds);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
            main.startColor = color;
            ParticleSystem.ShapeModule shape = motes.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = MoteRadius;
            shape.rotation = new Vector3(-90f, 0f, 0f);   // 원판을 눕혀 위로 쏜다
            ParticleSystem.SizeOverLifetimeModule size = motes.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
            motes.Emit(Motes);

            ParticleSystem glow = Create(root.transform, "Glow", Vector3.up * GlowHeight, material);
            ParticleSystem.MainModule glowMain = glow.main;
            glowMain.startLifetime = 0.5f;
            glowMain.startSpeed = 0f;
            glowMain.startSize = GlowSize;
            Color glowColor = color;
            glowColor.a = 0.8f;
            glowMain.startColor = glowColor;
            ParticleSystem.SizeOverLifetimeModule glowSize = glow.sizeOverLifetime;
            glowSize.enabled = true;
            glowSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.2f));
            glow.Emit(1);

            // 빛이 짧게 번쩍였다 사그라든다
            var lightObject = new GameObject("Light");
            lightObject.transform.SetParent(root.transform, false);
            lightObject.transform.localPosition = Vector3.up * GlowHeight;
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = LightRange;
            light.intensity = LightIntensity;
            light.shadows = LightShadows.None;
            lightObject.AddComponent<RecoveryBurstLight>().Begin(LightIntensity, Seconds);
        }

        private static ParticleSystem Create(Transform parent, string name, Vector3 localPosition, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;
            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.5f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }
    }
}
