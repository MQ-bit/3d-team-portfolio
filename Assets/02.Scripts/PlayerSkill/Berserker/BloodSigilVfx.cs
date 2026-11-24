using UnityEngine;

/// <summary>
/// 광전사 R 광폭화 동안 발밑에 깔리는 피의 문양 (BloodSigilDecal 셰이더를 쓴 단위 큐브 데칼).
/// Play로 디졸브되며 서서히 나타나고, 유지되는 동안 셰이더가 빛을 일렁이게 하며 붉은 조명이 함께 숨 쉬듯 밝아졌다 어두워진다.
/// Hide로 다시 디졸브되며 사라진 뒤 스스로 지운다. 캐릭터 루트의 자식으로 붙어 따라다니고, 천천히 돈다.
/// 판정은 하지 않는다 (BerserkSkill이 Play·Hide를 부른다).
/// </summary>
public class BloodSigilVfx : MonoBehaviour
{
    private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
    private static readonly int OpacityId = Shader.PropertyToID("_Opacity");

    [Tooltip("문양 데칼을 그리는 단위 큐브 (BloodSigilDecal 머티리얼)")]
    [SerializeField] private Renderer _decal;
    [Tooltip("문양과 함께 일렁이는 붉은 조명 (비우면 없다)")]
    [SerializeField] private Light _light;
    [Tooltip("문양 지름(m)")]
    [SerializeField, Min(0.1f)] private float _size = 5f;
    [Tooltip("투영 깊이(m). 발밑 위아래로 절반씩 덮어 경사에서도 끊기지 않게 한다")]
    [SerializeField, Min(0.05f)] private float _projectionDepth = 3f;
    [Tooltip("디졸브로 나타나는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _appearSeconds = 0.9f;
    [Tooltip("디졸브로 사라지는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _vanishSeconds = 0.6f;
    [Tooltip("문양이 도는 속도(도/초)")]
    [SerializeField] private float _spinDegreesPerSecond = 12f;
    [Tooltip("조명 밝기: 평균과 일렁이는 폭, 일렁이는 빠르기")]
    [SerializeField, Min(0f)] private float _lightIntensity = 2.5f;
    [SerializeField, Min(0f)] private float _lightPulse = 1.2f;
    [SerializeField, Min(0f)] private float _lightPulseSpeed = 2.2f;

    private MaterialPropertyBlock _block;
    private float _dissolve;
    private float _target;
    private float _speed;
    private bool _hiding;

    /// <summary>디졸브로 나타나기 시작한다.</summary>
    public void Play()
    {
        _block ??= new MaterialPropertyBlock();
        if (_decal != null)
        {
            _decal.transform.localScale = new Vector3(_size, _projectionDepth, _size);
        }

        _dissolve = 0f;
        _target = 1f;
        _speed = 1f / _appearSeconds;
        _hiding = false;
        transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        Apply();
    }

    /// <summary>디졸브로 사라진 뒤 스스로 지운다. 캐릭터에서 떼어 그 자리에서 사라진다.</summary>
    public void Hide()
    {
        if (_hiding)
        {
            return;
        }

        _hiding = true;
        _target = 0f;
        _speed = 1f / _vanishSeconds;
        transform.SetParent(null, true);
    }

    private void Update()
    {
        if (_block == null)
        {
            return;
        }

        _dissolve = Mathf.MoveTowards(_dissolve, _target, _speed * Time.deltaTime);
        transform.Rotate(0f, _spinDegreesPerSecond * Time.deltaTime, 0f, Space.Self);
        Apply();
        if (_hiding && _dissolve <= 0f)
        {
            Destroy(gameObject);
        }
    }

    private void Apply()
    {
        if (_decal != null)
        {
            _decal.GetPropertyBlock(_block);
            _block.SetFloat(DissolveId, _dissolve);
            _block.SetFloat(OpacityId, 1f);
            _decal.SetPropertyBlock(_block);
        }

        if (_light != null)
        {
            // 숨 쉬듯 밝아졌다 어두워지고, 문양이 나타난 만큼만 켠다
            float pulse = Mathf.Sin(Time.time * _lightPulseSpeed * Mathf.PI * 2f) * 0.5f + 0.5f;
            float flicker = Mathf.PerlinNoise(Time.time * 6f, 0.37f);
            _light.intensity = (_lightIntensity + _lightPulse * (pulse * 0.7f + flicker * 0.3f - 0.5f)) * _dissolve;
        }
    }
}
