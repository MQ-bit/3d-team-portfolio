using UnityEngine;

/// <summary>
/// 광전사 R 광폭화 동안 발밑에 깔리는 피의 문양 (BloodSigilDecal 셰이더를 쓴 단위 큐브 데칼).
/// Play로 불씨와 함께 가운데부터 서서히 그려지고, 유지되는 동안 군데군데 타들어가며 낡아 간다
/// (탄 자리는 그을음만 남고, 타는 경계에 불씨가 붙는다). 남은 줄은 은은하게 일렁이고 붉은 조명이 숨 쉬듯 밝아졌다 어두워진다.
/// Hide로 남은 문양이 빠르게 타 버린 뒤 스스로 지운다. 캐릭터 루트의 자식으로 붙어 따라다니고, 천천히 돈다.
/// 판정은 하지 않는다 (BerserkSkill이 Play·Hide를 부른다).
/// </summary>
public class BloodSigilVfx : MonoBehaviour
{
    private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
    private static readonly int AgeId = Shader.PropertyToID("_Age");
    private static readonly int OpacityId = Shader.PropertyToID("_Opacity");

    // 다 타 버렸다고 보는 _Age (타는 노이즈 최댓값 + 불씨·그을음 띠 여유)
    private const float BurnedOutAge = 1.15f;

    [Tooltip("문양 데칼을 그리는 단위 큐브 (BloodSigilDecal 머티리얼)")]
    [SerializeField] private Renderer _decal;
    [Tooltip("문양과 함께 일렁이는 붉은 조명 (비우면 없다)")]
    [SerializeField] private Light _light;
    [Tooltip("문양 지름(m)")]
    [SerializeField, Min(0.1f)] private float _size = 5f;
    [Tooltip("투영 깊이(m). 발밑 위아래로 절반씩 덮어 경사에서도 끊기지 않게 한다")]
    [SerializeField, Min(0.05f)] private float _projectionDepth = 3f;
    [Tooltip("불씨와 함께 그려지는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _appearSeconds = 0.9f;
    [Tooltip("유지되는 동안 초당 타들어가는 양 (_Age). 0이면 낡지 않는다")]
    [SerializeField, Min(0f)] private float _agePerSecond = 0.06f;
    [Tooltip("유지되는 동안 이 이상은 타지 않는다 (문양이 다 사라지지 않게)")]
    [SerializeField, Range(0f, 1f)] private float _maxAge = 0.5f;
    [Tooltip("끝날 때 남은 문양이 다 타 버리는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _vanishSeconds = 0.6f;
    [Tooltip("문양이 도는 속도(도/초)")]
    [SerializeField] private float _spinDegreesPerSecond = 12f;
    [Tooltip("조명 밝기: 평균과 일렁이는 폭, 일렁이는 빠르기")]
    [SerializeField, Min(0f)] private float _lightIntensity = 1f;
    [SerializeField, Min(0f)] private float _lightPulse = 0.4f;
    [SerializeField, Min(0f)] private float _lightPulseSpeed = 2.2f;
    [Tooltip("문양 위에서 피어오르는 붉은 증기 (월드 시뮬레이션). 문양이 나타나면 뿜기 시작하고, 끝나면 멈춘 뒤 남은 증기가 흩어지고 지운다")]
    [SerializeField] private ParticleSystem[] _steam;

    private MaterialPropertyBlock _block;
    private float _dissolve;
    private float _age;
    private float _burnOutSpeed;
    private bool _hiding;

    /// <summary>불씨와 함께 그려지기 시작한다.</summary>
    public void Play()
    {
        _block ??= new MaterialPropertyBlock();
        if (_decal != null)
        {
            _decal.transform.localScale = new Vector3(_size, _projectionDepth, _size);
        }

        _dissolve = 0f;
        _age = 0f;
        _hiding = false;
        transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        Apply();
        if (_steam != null)
        {
            foreach (ParticleSystem steam in _steam)
            {
                if (steam != null)
                {
                    steam.Play();
                }
            }
        }
    }

    /// <summary>남은 문양이 빠르게 타 버린 뒤 스스로 지운다. 캐릭터에서 떼어 그 자리에서 탄다.</summary>
    public void Hide()
    {
        if (_hiding)
        {
            return;
        }

        _hiding = true;
        _burnOutSpeed = (BurnedOutAge - _age) / _vanishSeconds;
        transform.SetParent(null, true);
        ReleaseSteam();
    }

    // 증기는 새로 뿜지 않고, 문양이 지워진 뒤에도 남은 증기가 다 흩어질 때까지 따로 남겨 둔다
    private void ReleaseSteam()
    {
        if (_steam == null)
        {
            return;
        }

        foreach (ParticleSystem steam in _steam)
        {
            if (steam == null)
            {
                continue;
            }

            steam.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            steam.transform.SetParent(null, true);
            Destroy(steam.gameObject, steam.main.startLifetime.constantMax);
        }

        _steam = null;
    }

    private void Update()
    {
        if (_block == null)
        {
            return;
        }

        float dt = Time.deltaTime;
        _dissolve = Mathf.MoveTowards(_dissolve, 1f, dt / _appearSeconds);
        if (_hiding)
        {
            _age += _burnOutSpeed * dt;
        }
        else if (_dissolve >= 1f)
        {
            // 다 그려진 뒤부터 서서히 낡는다
            _age = Mathf.Min(_maxAge, _age + _agePerSecond * dt);
        }

        transform.Rotate(0f, _spinDegreesPerSecond * dt, 0f, Space.Self);
        Apply();
        if (_hiding && _age >= BurnedOutAge)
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
            _block.SetFloat(AgeId, _age);
            _block.SetFloat(OpacityId, 1f);
            _decal.SetPropertyBlock(_block);
        }

        if (_light != null)
        {
            // 숨 쉬듯 밝아졌다 어두워지고, 문양이 남은 만큼만 켠다
            float pulse = Mathf.Sin(Time.time * _lightPulseSpeed * Mathf.PI * 2f) * 0.5f + 0.5f;
            float flicker = Mathf.PerlinNoise(Time.time * 6f, 0.37f);
            float remaining = _dissolve * Mathf.Clamp01(1f - _age / BurnedOutAge);
            _light.intensity = (_lightIntensity + _lightPulse * (pulse * 0.7f + flicker * 0.3f - 0.5f)) * remaining;
        }
    }
}
