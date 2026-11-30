using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 탈출구 빛기둥 (11/26). 머리 위 "출구" 표시 대신, 문 건너편에서 벽 위로 솟는 금빛 기둥과 문틀 빛으로 멀리서도 출구를 알아보게 한다.
    /// 문이 열리면(EscapeHoldout.Opened) 기둥과 빛이 더 밝아진다. 모두 연출 값이라 코드에 둔다.
    /// EscapeZone 프리팹 루트에 붙인다 (로컬 +Z가 문 바깥쪽).
    /// </summary>
    public sealed class EscapeBeacon : MonoBehaviour
    {
        [Tooltip("빛기둥 입자 재질 (가산 광원 재질, 예: 04.Art/Effects/BoltGlowAdd)")]
        [SerializeField] private Material _glowMaterial;

        // 연출 값
        [SerializeField] private Color _color = new Color(1f, 0.82f, 0.45f);
        [SerializeField] private float _pillarHeight = 14f;
        [SerializeField] private float _pillarWidth = 2.2f;
        [SerializeField] private float _pillarOffset = 2f;        // 문에서 바깥쪽으로 (문 건너편 칸 가운데)
        [SerializeField] private float _closedAlpha = 0.35f;
        [SerializeField] private float _openAlpha = 0.8f;
        [SerializeField] private float _lightRange = 9f;
        [SerializeField] private float _closedLight = 2.5f;
        [SerializeField] private float _openLight = 5f;
        [SerializeField] private float _pulseSpeed = 1.6f;

        private const float PulseAmount = 0.15f;
        private const int Motes = 12;

        private EscapeHoldout _holdout;
        private ParticleSystem _pillar;
        private ParticleSystem _motes;
        private Light _light;
        private float _open01;

        private void Awake()
        {
            TryGetComponent(out _holdout);
            if (_glowMaterial == null)
            {
                Debug.LogError($"[EscapeBeacon] {name}: 빛기둥 재질이 비어 있어 기둥을 만들지 않습니다.", this);
            }
            else
            {
                _pillar = CreatePillar();
                _motes = CreateMotes();
            }

            var lightObject = new GameObject("BeaconLight");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.localPosition = new Vector3(0f, 2.6f, -0.8f);   // 문 안쪽 위에서 문틀을 비춘다
            _light = lightObject.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.color = _color;
            _light.range = _lightRange;
            _light.shadows = LightShadows.None;
        }

        private void Update()
        {
            float target = _holdout != null && _holdout.IsOpen ? 1f : 0f;
            _open01 = Mathf.MoveTowards(_open01, target, Time.deltaTime);
            float pulse = 1f + PulseAmount * Mathf.Sin(Time.time * _pulseSpeed);

            if (_light != null)
            {
                _light.intensity = Mathf.Lerp(_closedLight, _openLight, _open01) * pulse;
            }

            if (_pillar != null)
            {
                ParticleSystem.MainModule main = _pillar.main;
                Color color = _color;
                color.a = Mathf.Lerp(_closedAlpha, _openAlpha, _open01) * pulse;
                main.startColor = color;
            }
        }

        // 세로로 길게 늘인 빛 입자 몇 개를 겹쳐 기둥처럼 보이게 한다 (카메라를 향해 세로로 선다)
        private ParticleSystem CreatePillar()
        {
            ParticleSystem ps = CreateSystem("BeaconPillar", new Vector3(0f, _pillarHeight * 0.5f, _pillarOffset));
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = 2.4f;
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(_pillarWidth * 0.8f, _pillarWidth);
            main.startSizeY = _pillarHeight;
            main.startSizeZ = 1f;
            main.maxParticles = 8;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 2.5f;

            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            ps.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.VerticalBillboard;
            ps.Play();
            return ps;
        }

        // 기둥 안에서 위로 떠오르는 작은 빛 알갱이
        private ParticleSystem CreateMotes()
        {
            ParticleSystem ps = CreateSystem("BeaconMotes", new Vector3(0f, 0.5f, _pillarOffset));
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = 3f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
            main.startColor = _color;
            main.maxParticles = Motes * 4;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = Motes;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = _pillarWidth * 0.35f;
            shape.rotation = new Vector3(-90f, 0f, 0f);   // 원판을 눕혀 위로 쏜다

            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
            ps.Play();
            return ps;
        }

        private ParticleSystem CreateSystem(string objectName, Vector3 localPosition)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPosition;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.playOnAwake = false;

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _glowMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }
    }
}
