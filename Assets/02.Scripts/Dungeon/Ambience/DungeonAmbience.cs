using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 맵이 멈춰 있어 보이지 않게 플레이어 주변 공기 중에 옅은 먼지가 천천히 떠다니게 한다 (11/30, 연출).
    /// 플레이에는 영향이 없다. 입자 시스템 하나를 플레이어 위치에 따라 옮기고, 입자는 월드에 남아 제자리에서 떠다닌다.
    /// ProceduralDungeon 프리팹에 붙인다.
    /// </summary>
    public class DungeonAmbience : MonoBehaviour
    {
        [SerializeField] private AmbienceData _data;

        private ParticleSystem _motes;
        private Transform _player;

        private void Start()
        {
            if (_data == null)
            {
                Debug.LogWarning("[DungeonAmbience] AmbienceData가 비어 있어 떠다니는 먼지를 끈다", this);
                enabled = false;
                return;
            }

            _motes = CreateMotes();
        }

        private void LateUpdate()
        {
            if (_player == null && Party.HasPlayer)
            {
                _player = Party.Player.Object.transform;
            }

            if (_player != null)
            {
                _motes.transform.position = _player.position + Vector3.up * _data.MoteHeight;
            }
        }

        private ParticleSystem CreateMotes()
        {
            var holder = new GameObject("AmbienceMotes");
            holder.transform.SetParent(transform, false);
            ParticleSystem system = holder.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.playOnAwake = false;
            main.duration = 5f;
            main.prewarm = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Max(1, _data.MoteCount);
            main.startLifetime = new ParticleSystem.MinMaxCurve(_data.MoteLifetime.x, _data.MoteLifetime.y);
            main.startSize = new ParticleSystem.MinMaxCurve(_data.MoteSize.x, _data.MoteSize.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0.05f);
            main.startColor = _data.MoteColor;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = true;
            float lifetime = (_data.MoteLifetime.x + _data.MoteLifetime.y) * 0.5f;
            emission.rateOverTime = _data.MoteCount / Mathf.Max(0.1f, lifetime);

            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = _data.MoteArea;

            // 처음 25% 동안 나타나고 70%부터 사라진다
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            fade.color = new ParticleSystem.MinMaxGradient(gradient);

            ParticleSystem.NoiseModule noise = system.noise;
            noise.enabled = true;
            noise.strength = _data.MoteDrift;
            noise.frequency = 0.25f;
            noise.scrollSpeed = 0.1f;

            ParticleSystemRenderer particleRenderer = holder.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = _data.DustMaterial;
            particleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            particleRenderer.receiveShadows = false;

            system.Play();
            return system;
        }
    }
}
