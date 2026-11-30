using UnityEngine;

/// <summary>
/// 광전사 대지 베기 때 도끼가 달아오르는 빛. 도끼 메시를 그대로 겹친 가산 껍질(_shell)의 밝기와, 날에서 흩날리는 불씨·작은 빛을
/// 들어 올리는 동안 서서히 올리고, 내려찍는 순간 번쩍인 뒤 식힌다. 판정과는 상관없는 연출이다.
/// BerserkerAttack이 대지 베기를 시작할 때 Play(타격 시각, 동작 끝 시각), 끊길 때 Stop()을 부른다.
/// </summary>
public sealed class BerserkerAxeGlow : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    [Tooltip("도끼 메시를 겹친 가산 껍질 렌더러")]
    [SerializeField] private Renderer _shell;
    [Tooltip("날에서 흩날리는 불씨 (들어 올리는 동안만 뿜는다)")]
    [SerializeField] private ParticleSystem _embers;
    [Tooltip("내려찍는 순간 날에서 한 번 터지는 불꽃")]
    [SerializeField] private ParticleSystem _impactSparks;
    [SerializeField] private Light _light;
    [SerializeField, ColorUsage(false, true)] private Color _color = new Color(1.8f, 0.5f, 0.14f);
    [Tooltip("들어 올리는 동안 껍질 밝기 (0~1, 타격 직전에 끝 값)")]
    [SerializeField] private Vector2 _chargeAlpha = new Vector2(0.05f, 0.35f);
    [Tooltip("내려찍는 순간 껍질 밝기")]
    [SerializeField, Min(0f)] private float _flashAlpha = 0.8f;
    [Tooltip("타격 뒤 식는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _coolSeconds = 0.45f;
    [SerializeField, Min(0f)] private float _lightIntensity = 1.5f;

    private MaterialPropertyBlock _block;
    private float _start;
    private float _hit;
    private bool _playing;
    private bool _flashed;
    private float _strength = 1f;

    private void Awake()
    {
        _block = new MaterialPropertyBlock();
        Apply(0f);
    }

    public void Play(float hitTime)
    {
        Play(hitTime, 1f, true);
    }

    /// <summary>
    /// strength배 밝기로 달아오른다 (평타 3타처럼 짧게 강조할 때는 1보다 작게). embers가 false면 들어 올리는 동안 불씨를 뿜지 않고 빛과 타격 불꽃만 낸다.
    /// </summary>
    public void Play(float hitTime, float strength, bool embers)
    {
        _start = Time.time;
        _hit = Mathf.Max(hitTime, _start + 0.01f);
        _strength = Mathf.Max(0f, strength);
        _playing = true;
        _flashed = false;
        if (embers && _embers != null) _embers.Play(true);
    }

    public void Stop()
    {
        if (!_playing) return;
        _playing = false;
        if (_embers != null) _embers.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Apply(0f);
    }

    private void OnDisable() => Stop();

    private void Update()
    {
        if (!_playing) return;
        float now = Time.time;
        float alpha;
        if (now < _hit)
        {
            // 들어 올릴수록 달아오른다 (끝으로 갈수록 빨리)
            float t = Mathf.InverseLerp(_start, _hit, now);
            alpha = Mathf.Lerp(_chargeAlpha.x, _chargeAlpha.y, t * t);
        }
        else
        {
            if (!_flashed)
            {
                _flashed = true;
                if (_embers != null) _embers.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                if (_impactSparks != null) _impactSparks.Play(true);
            }

            float t = (now - _hit) / _coolSeconds;
            if (t >= 1f)
            {
                _playing = false;
                Apply(0f);
                return;
            }

            alpha = _flashAlpha * (1f - t) * (1f - t);
        }

        Apply(alpha * _strength);
    }

    private void Apply(float alpha)
    {
        if (_shell != null)
        {
            _shell.enabled = alpha > 0.001f;
            Color color = _color;
            color.a = Mathf.Clamp01(alpha);
            _shell.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, color);
            _shell.SetPropertyBlock(_block);
        }

        if (_light != null)
        {
            _light.enabled = alpha > 0.001f;
            _light.intensity = _lightIntensity * alpha;
        }
    }
}
