using UnityEngine;

/// <summary>
/// 마법사 Q 구슬 둘레의 마나 증폭 공간을 보여 주는 은은한 보라 막 (구슬 기운 프리팹 루트에 둔다).
/// 막은 구 메시(_field)에 가장자리만 빛나는 오라 껍질 셰이더(AuraShell)를 씌운 것이고, Begin으로 반지름을 맞춰 서서히 나타나고 End로 서서히 사라진다.
/// 머티리얼은 복사해서 쓰므로 원본 머티리얼은 바뀌지 않는다.
/// </summary>
public class ManaFieldVfx : MonoBehaviour
{
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    [Tooltip("막으로 쓰는 구 메시 (지름 1m 기준, 반지름에 맞춰 키운다)")]
    [SerializeField] private Renderer _field;
    [Tooltip("다 나타났을 때의 밝기 (은은하게)")]
    [SerializeField] private float _intensity = 0.35f;
    [SerializeField] private float _fadeInSeconds = 0.35f;

    private Material _material;
    private float _current;
    private float _target;
    private float _fadeSeconds;

    /// <summary>막을 radius(m)로 맞추고 서서히 나타낸다.</summary>
    public void Begin(float radius)
    {
        if (_field == null)
        {
            return;
        }

        _field.transform.localScale = Vector3.one * (radius * 2f);
        _target = _intensity;
        _fadeSeconds = _fadeInSeconds;
    }

    /// <summary>막을 seconds 동안 서서히 거둔다.</summary>
    public void End(float seconds)
    {
        _target = 0f;
        _fadeSeconds = Mathf.Max(0.01f, seconds);
    }

    private void Awake()
    {
        if (_field == null)
        {
            return;
        }

        _material = new Material(_field.sharedMaterial);
        _material.SetFloat(IntensityId, 0f);
        _field.sharedMaterial = _material;
    }

    private void OnDestroy()
    {
        if (_material != null)
        {
            Destroy(_material);
        }
    }

    private void Update()
    {
        if (_material == null || Mathf.Approximately(_current, _target))
        {
            return;
        }

        float step = _intensity / Mathf.Max(0.01f, _fadeSeconds) * Time.deltaTime;
        _current = Mathf.MoveTowards(_current, _target, step);
        _material.SetFloat(IntensityId, _current);
    }
}
