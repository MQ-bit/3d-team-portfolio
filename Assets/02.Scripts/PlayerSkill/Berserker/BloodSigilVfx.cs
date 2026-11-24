using UnityEngine;

/// <summary>
/// 광전사 R 광폭화 동안 발밑에 깔리는 피의 문양 (BloodSigilDecal 셰이더를 쓴 단위 큐브 데칼).
/// Play로 불씨와 함께 가운데부터 서서히 그려지는 순간부터 끝날 시각(endTime)까지 군데군데 조금씩 타들어가며 낡아 간다
/// (탄 자리는 그을음만 남고, 타는 경계에 불씨가 붙고, 검은 재가 날린다). 남은 줄은 은은하게 일렁이고 붉은 조명이 숨 쉬듯 밝아졌다 어두워진다.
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
    [Header("등에 그리기")]
    [Tooltip("켜면 바닥 대신 캐릭터 등에 그린다 (AttachToBack으로 가슴 뼈에 붙인다). 데칼 머티리얼의 Ground Only는 꺼 둔다")]
    [SerializeField] private bool _onBack;
    [Tooltip("붙일 뼈 이름 (몸 메시의 bones에서 찾는다)")]
    [SerializeField] private string _boneName = "chest";
    [Tooltip("뼈에서 등 표면까지 뒤로 띄우는 거리(m). 투영 상자의 가운데가 등 표면에 오게 한다")]
    [SerializeField] private float _backOffset = 0.63f;
    [Tooltip("뼈에서 위로 띄우는 거리(m)")]
    [SerializeField] private float _heightOffset = 0.1f;

    [Tooltip("문양 지름(m)")]
    [SerializeField, Min(0.1f)] private float _size = 5f;
    [Tooltip("투영 깊이(m). 발밑 위아래로 절반씩 덮어 경사에서도 끊기지 않게 한다")]
    [SerializeField, Min(0.05f)] private float _projectionDepth = 3f;
    [Tooltip("불씨와 함께 그려지는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _appearSeconds = 0.9f;
    [Tooltip("광폭화가 끝나는 시각까지 이만큼 탄다 (_Age). 나머지는 끝날 때 다 타 버린다")]
    [SerializeField, Range(0f, 1f)] private float _endAge = 0.85f;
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
    [Tooltip("타면서 날리는 검은 재 (월드 시뮬레이션). 문양과 함께 켜지고, 끝날 때 한꺼번에 흩날린 뒤 지운다")]
    [SerializeField] private ParticleSystem _ash;
    [Tooltip("끝날 때 남은 문양이 타 버리며 한꺼번에 날리는 재의 수")]
    [SerializeField, Min(0)] private int _ashBurstOnHide = 60;

    private MaterialPropertyBlock _block;
    private float _dissolve;
    private float _age;
    private float _burnOutSpeed;
    private float _endTime;
    private bool _hiding;

    /// <summary>불씨와 함께 그려지기 시작하고, endTime(광폭화가 끝날 시각)까지 서서히 타들어간다.</summary>
    public void Play(float endTime)
    {
        _block ??= new MaterialPropertyBlock();
        if (_decal != null)
        {
            _decal.transform.localScale = new Vector3(_size, _projectionDepth, _size);
        }

        _dissolve = 0f;
        _age = 0f;
        _hiding = false;
        _endTime = endTime;
        // 투영 축(위쪽)을 중심으로 무작위로 돌려 둔다 (바닥이면 수평으로, 등이면 등 위에서)
        transform.Rotate(0f, Random.Range(0f, 360f), 0f, Space.Self);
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

        if (_ash != null)
        {
            _ash.Play();
        }
    }

    /// <summary>등에 그리는지 (BerserkSkill이 AttachToBack을 부를지 정한다).</summary>
    public bool OnBack => _onBack;

    /// <summary>
    /// body의 가슴 뼈에 붙여 character의 등 뒤에서 등을 향해 투영한다 (Play 전에 부른다).
    /// 투영 축(위쪽)이 등 뒤를 향하고, 뼈를 따라 몸이 움직이면 함께 움직인다.
    /// </summary>
    public void AttachToBack(SkinnedMeshRenderer body, Transform character)
    {
        Transform bone = null;
        foreach (Transform candidate in body.bones)
        {
            if (candidate != null && candidate.name == _boneName)
            {
                bone = candidate;
                break;
            }
        }

        if (bone == null)
        {
            return;
        }

        Vector3 back = -character.forward;
        transform.SetPositionAndRotation(bone.position + back * _backOffset + Vector3.up * _heightOffset,
                                         Quaternion.LookRotation(Vector3.up, back));
        transform.SetParent(bone, true);
        // 뼈의 크기와 상관없이 문양 크기(m)가 그대로 나오게 한다
        Vector3 boneScale = bone.lossyScale;
        transform.localScale = new Vector3(1f / boneScale.x, 1f / boneScale.y, 1f / boneScale.z);
    }

    /// <summary>끝날 시각이 늦춰지면(광폭화 연장) 그만큼 더 천천히 탄다.</summary>
    public void SetEndTime(float endTime)
    {
        _endTime = endTime;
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
        // 바닥 문양은 캐릭터에서 떼어 그 자리에서 타고, 등 문양은 몸에 붙은 채로 탄다
        if (!_onBack)
        {
            transform.SetParent(null, true);
        }

        if (_ash != null)
        {
            _ash.Emit(_ashBurstOnHide);
        }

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
            Release(steam);
        }

        Release(_ash);
        _steam = null;
        _ash = null;
    }

    private static void Release(ParticleSystem system)
    {
        if (system == null)
        {
            return;
        }

        system.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        system.transform.SetParent(null, true);
        Destroy(system.gameObject, system.main.startLifetime.constantMax);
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
        else
        {
            // 나타나는 순간부터 끝날 시각에 _endAge가 되도록 조금씩 탄다 (연장되면 그만큼 천천히)
            float remaining = Mathf.Max(dt, _endTime - Time.time);
            _age = Mathf.Min(_endAge, _age + (_endAge - _age) / remaining * dt);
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
