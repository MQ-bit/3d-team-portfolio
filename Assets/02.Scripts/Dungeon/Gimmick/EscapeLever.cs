using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 탈출구 옆 레버 (JH28). 플레이어가 F로 상호작용하면 부모의 EscapeHoldout 카운트다운을 시작한다.
    /// F 입력·홀드 판정은 PlayerInteraction이 한다. 상호작용 트리거 콜라이더는 Interactable 레이어로 둔다.
    /// 탈출구 프리팹(EscapeZone) 안에 두면 EscapeZone은 들어오는 것만으로는 카운트다운을 시작하지 않는다.
    /// 11/28 잘 안 보이던 문제 (송재현): 레버가 벽과 같은 아틀라스 재질이라 벽에 묻혀서, 당기기 전까지 손잡이 둘레에
    /// 금빛 빛 무리와 점광원을 맥박치듯 켜 둔다 (탈출구 빛기둥 EscapeBeacon과 같은 색). 당기면 천천히 꺼진다. 연출 값은 코드에 둔다.
    /// </summary>
    public class EscapeLever : MonoBehaviour, IInteractable
    {
        private const string PromptText = "레버 당기기";

        [Tooltip("레버 홀드 시간을 읽는다 (06.ScriptableObjects/Dungeon/GimmickData)")]
        [SerializeField] private GimmickData _data;
        [Tooltip("당기면 돌아가는 손잡이. 로컬 X축으로 돌린다")]
        [SerializeField] private Transform _handle;

        // 연출 값
        [Tooltip("당긴 뒤 손잡이 각도 (도)")]
        [SerializeField] private float _pulledAngle = 70f;
        [Tooltip("손잡이가 넘어가는 시간 (초)")]
        [SerializeField] private float _pullSeconds = 0.25f;
        [Tooltip("당기기 전 손잡이 둘레 빛 무리 재질 (가산 광원 재질, 예: 04.Art/Effects/BoltGlowAdd). 비우면 점광원만")]
        [SerializeField] private Material _glowMaterial;

        // 연출 값: 강조 빛 (탈출구 빛기둥과 같은 금빛)
        private static readonly Color GlowColor = new Color(1f, 0.82f, 0.45f);
        private const float GlowHeight = 1.3f;        // 손잡이 높이쯤 (로컬 m)
        private const float GlowSize = 2.6f;
        private const float GlowAlpha = 1f;
        private const float LightRange = 5.5f;
        private const float LightIntensity = 6f;
        private const float PulseSpeed = 3f;
        private const float PulseAmount = 0.35f;
        private const float FadeSeconds = 0.6f;

        private EscapeHoldout _holdout;
        private Quaternion _restRotation;
        private float _pulledAt = -1f;
        private ParticleSystem _glow;
        private Light _light;
        private float _highlight = 1f;

        public string Prompt => PromptText;
        public float HoldSeconds => _data != null ? _data.EscapeLeverHoldSeconds : 0f;

        private void Awake()
        {
            _holdout = GetComponentInParent<EscapeHoldout>();
            if (_holdout == null)
            {
                Debug.LogError($"[EscapeLever] {name}: 부모에 EscapeHoldout이 없습니다.", this);
            }

            if (_data == null)
            {
                Debug.LogError($"[EscapeLever] {name}: GimmickData가 연결되지 않았습니다.", this);
            }

            if (_handle != null)
            {
                _restRotation = _handle.localRotation;
            }

            CreateHighlight();
        }

        // 카운트다운이 시작된 뒤에는 다시 당길 수 없다 (다른 경로로 시작돼도 마찬가지)
        public bool CanInteract(GameObject user) =>
            isActiveAndEnabled && user != null && _holdout != null && !_holdout.IsHolding && !_holdout.IsOpen;

        public void Interact(GameObject user)
        {
            if (!CanInteract(user))
            {
                return;
            }

            _pulledAt = Time.time;
            SoundManager.Play(SoundId.Gimmick_Lever, transform.position);
            _holdout.Begin();
        }

        private void Update()
        {
            UpdateHighlight();
            if (_pulledAt < 0f || _handle == null)
            {
                return;
            }

            float t = _pullSeconds > 0f ? Mathf.Clamp01((Time.time - _pulledAt) / _pullSeconds) : 1f;
            _handle.localRotation = _restRotation * Quaternion.Euler(_pulledAngle * t, 0f, 0f);
            if (t >= 1f)
            {
                _pulledAt = -1f;
            }
        }

        // 당길 수 있는 동안 켜 두고, 카운트다운이 시작되면(다른 경로로 시작돼도) 천천히 끈다
        private void UpdateHighlight()
        {
            bool available = _holdout != null && !_holdout.IsHolding && !_holdout.IsOpen;
            _highlight = Mathf.MoveTowards(_highlight, available ? 1f : 0f, Time.deltaTime / FadeSeconds);
            float pulse = 1f + PulseAmount * Mathf.Sin(Time.time * PulseSpeed);
            if (_light != null)
            {
                _light.intensity = LightIntensity * _highlight * pulse;
                _light.enabled = _highlight > 0f;
            }

            if (_glow != null)
            {
                ParticleSystem.MainModule main = _glow.main;
                Color color = GlowColor;
                color.a = GlowAlpha * _highlight * pulse;
                main.startColor = color;
                if (_highlight <= 0f && _glow.isPlaying)
                {
                    _glow.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
        }

        private void CreateHighlight()
        {
            var lightObject = new GameObject("LeverLight");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.localPosition = Vector3.up * GlowHeight;
            _light = lightObject.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.color = GlowColor;
            _light.range = LightRange;
            _light.shadows = LightShadows.None;

            if (_glowMaterial == null)
            {
                return;
            }

            // 손잡이 둘레에 겹쳐 뜨는 부드러운 빛 무리 (카메라를 향한다)
            var go = new GameObject("LeverGlow");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * GlowHeight;
            _glow = go.AddComponent<ParticleSystem>();
            _glow.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = _glow.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = 1.2f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(GlowSize * 0.8f, GlowSize);
            main.maxParticles = 6;

            ParticleSystem.EmissionModule emission = _glow.emission;
            emission.rateOverTime = 4f;

            ParticleSystem.ShapeModule shape = _glow.shape;
            shape.enabled = false;

            ParticleSystem.ColorOverLifetimeModule fade = _glow.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.4f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _glowMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _glow.Play();
        }
    }
}
