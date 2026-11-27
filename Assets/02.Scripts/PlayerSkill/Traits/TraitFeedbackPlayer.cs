using UnityEngine;

/// <summary>
/// 특성 연출을 띄우는 캐릭터 쪽 부품. 특성 코드는 TraitFeedback의 정적 함수 한 줄로 부르고, 실제 프리팹·직업 색은 여기서 정한다.
/// 연출 프리팹은 흰색으로 만들어 두고, 띄울 때 모든 파티클의 시작 색에 직업 색(_color)을 곱한다.
/// - 발동(Proc): 강화가 터진 적중 지점에 섬광·불티·고리 (A 발동형 강화)
/// - 회복(Heal): 맞은 적에게서 캐릭터로 빨려 오는 빛 줄기 + 몸에서 피어오르는 회복 기운 (C 회복·흡혈형)
/// - 펄스(Pulse): 발밑에서 퍼지는 고리와 솟는 빛 (D 자원·대기시간 변동형)
/// - 상태 버프형(B): 이동 속도 동안 발밑 반딧불이(SetSpeedAura), 회피 중 서서히 흑철로 변해 보호 시간 동안 유지(BeginHarden·PlayHarden), 둔화 해제 때 공기 파동(PlayWhirl)
/// 같은 연출이 한 프레임에 여러 번 불려도 겹쳐 번쩍이지 않게 짧은 간격을 둔다. 판정·수치는 건드리지 않는다.
/// </summary>
public sealed class TraitFeedbackPlayer : MonoBehaviour
{
    // 같은 연출을 다시 띄울 수 있는 최소 간격(초). 여러 적을 한 번에 맞혀도 한두 번만 보이게 한다 (연출 파라미터)
    private const float ProcInterval = 0.06f;
    private const float DrainInterval = 0.12f;
    private const float AbsorbInterval = 0.45f;
    private const float PulseInterval = 0.2f;
    // 몸에서 피어오르는 연출을 띄우는 높이(발밑 기준, m)
    private const float ChestHeight = 1f;
    // 띄운 연출을 지우는 시간(초). 모든 연출 프리팹은 이보다 짧게 끝난다
    private const float SpawnLifetime = 3f;
    // 흑철로 서서히 변하는 시간과 원래대로 돌아오는 시간(초). 회피 모션 안에 다 변하도록 짧게 둔다 (연출 파라미터)
    private const float HardenFadeIn = 0.35f;
    private const float HardenFadeOut = 0.2f;
    // 회피가 끝났다는 알림을 못 받아도 흑철로 남아 있지 않게 하는 최대 시간(초)
    private const float HardenSafety = 3f;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int MetallicId = Shader.PropertyToID("_Metallic");
    private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

    [Tooltip("이 캐릭터의 특성 연출 색 (직업 색)")]
    [SerializeField] private Color _color = Color.white;
    [Tooltip("강화가 터진 적중 지점에 띄우는 섬광 (흰색 프리팹)")]
    [SerializeField] private GameObject _procPrefab;
    [Tooltip("맞은 적에게서 캐릭터로 빨려 오는 빛 줄기 (BloodDrainVfx, 흰색 프리팹)")]
    [SerializeField] private GameObject _drainPrefab;
    [Tooltip("회복할 때 몸에서 피어오르는 기운 (흰색 프리팹)")]
    [SerializeField] private GameObject _absorbPrefab;
    [Tooltip("대기시간이 줄거나 초기화될 때 발밑에서 퍼지는 고리 (흰색 프리팹)")]
    [SerializeField] private GameObject _pulsePrefab;

    [Header("상태 버프형 (B)")]
    [Tooltip("이동 속도 버프 오라 (발밑 반딧불이, TraitSpeedAura). 켜져 있는 동안 하나만 유지한다")]
    [SerializeField] private TraitSpeedAura _speedAuraPrefab;
    [Tooltip("회피 중 서서히 변해 보호 시간 동안 유지하는 흑철 재질. 몸·무기(URP Lit)의 색·금속성·매끄러움을 이 재질 값으로 옮긴다 (파티클 없이 재질만 바꾼다)")]
    [SerializeField] private Material _steelMaterial;
    [Tooltip("둔화가 풀리는 순간 사방으로 퍼지는 공기 파동 (직업 색을 곱하지 않는다)")]
    [SerializeField] private GameObject _whirlPrefab;

    private float _nextProc;
    private float _nextDrain;
    private float _nextAbsorb;
    private float _nextPulse;
    private TraitSpeedAura _speedAura;
    private readonly System.Collections.Generic.Dictionary<object, float> _speedSources = new();
    // 흑철로 변하는 렌더러와 원래 재질 값. 변하는 정도(_steelWeight)에 따라 MaterialPropertyBlock으로 섞는다
    private struct SteelTarget
    {
        public Renderer Renderer;
        public Color BaseColor;
        public float Metallic;
        public float Smoothness;
    }

    private readonly System.Collections.Generic.List<SteelTarget> _steelTargets = new();
    private MaterialPropertyBlock _steelBlock;
    private bool _steelActive;
    private float _steelWeight;
    private float _steelEndTime;

    public Color Color => _color;

    /// <summary>이동 속도 버프 오라의 세기(0~1)를 정한다. 여러 특성이 켜면 가장 센 값을 쓰고, 모두 0이면 서서히 사라진다.</summary>
    public void SetSpeedAura(object source, float intensity)
    {
        if (_speedAuraPrefab == null || source == null)
        {
            return;
        }

        if (intensity > 0f)
        {
            _speedSources[source] = intensity;
        }
        else
        {
            _speedSources.Remove(source);
        }

        float strongest = 0f;
        foreach (float value in _speedSources.Values)
        {
            strongest = Mathf.Max(strongest, value);
        }

        if (_speedAura == null)
        {
            if (strongest <= 0f)
            {
                return;
            }

            _speedAura = Instantiate(_speedAuraPrefab, transform.position, Quaternion.identity);
            _speedAura.Init(transform, _color);
        }

        _speedAura.SetIntensity(strongest);
    }

    /// <summary>몸이 서서히 흑철로 변하기 시작한다 (회피 시작). PlayHarden이 끝나는 시각을 정할 때까지 흑철로 남는다.</summary>
    public void BeginHarden()
    {
        if (_steelMaterial == null)
        {
            return;
        }

        CollectSteelTargets();
        _steelActive = true;
        _steelEndTime = Time.time + HardenSafety;
    }

    /// <summary>지금부터 seconds 동안 흑철을 유지하고, 그 뒤 원래대로 돌아간다 (회피 끝). 아직 변하지 않았으면 여기서부터 변한다.</summary>
    public void PlayHarden(float seconds)
    {
        if (_steelMaterial == null)
        {
            return;
        }

        CollectSteelTargets();
        _steelActive = true;
        _steelEndTime = Time.time + Mathf.Max(0.1f, seconds);
    }

    private void CollectSteelTargets()
    {
        if (_steelTargets.Count > 0)
        {
            return;
        }

        foreach (Renderer body in GetComponentsInChildren<Renderer>(false))
        {
            // 캐릭터 몸·무기(URP Lit)만. 이펙트 렌더러(파티클·빛 껍질 등)는 건드리지 않는다
            Material material = body.sharedMaterial;
            if ((body is not SkinnedMeshRenderer && body is not MeshRenderer) || material == null
                || !material.HasProperty(BaseColorId) || !material.HasProperty(MetallicId)
                || body.GetComponentInParent<ParticleSystem>() != null || body.GetComponentInParent<TraitSpeedAura>() != null)
            {
                continue;
            }

            _steelTargets.Add(new SteelTarget
            {
                Renderer = body,
                BaseColor = material.GetColor(BaseColorId),
                Metallic = material.GetFloat(MetallicId),
                Smoothness = material.HasProperty(SmoothnessId) ? material.GetFloat(SmoothnessId) : 0.5f,
            });
        }
    }

    private void Update()
    {
        if (_steelTargets.Count == 0)
        {
            return;
        }

        if (_steelActive && Time.time >= _steelEndTime)
        {
            _steelActive = false;
        }

        float target = _steelActive ? 1f : 0f;
        float speed = 1f / (_steelActive ? HardenFadeIn : HardenFadeOut);
        _steelWeight = Mathf.MoveTowards(_steelWeight, target, speed * Time.deltaTime);
        if (_steelWeight <= 0f && !_steelActive)
        {
            RestoreSteel();
            return;
        }

        ApplySteel(Mathf.SmoothStep(0f, 1f, _steelWeight));
    }

    private void ApplySteel(float weight)
    {
        _steelBlock ??= new MaterialPropertyBlock();
        Color steelColor = _steelMaterial.GetColor(BaseColorId);
        float steelMetallic = _steelMaterial.GetFloat(MetallicId);
        float steelSmoothness = _steelMaterial.GetFloat(SmoothnessId);
        foreach (SteelTarget target in _steelTargets)
        {
            if (target.Renderer == null)
            {
                continue;
            }

            target.Renderer.GetPropertyBlock(_steelBlock);
            _steelBlock.SetColor(BaseColorId, Color.Lerp(target.BaseColor, steelColor, weight));
            _steelBlock.SetFloat(MetallicId, Mathf.Lerp(target.Metallic, steelMetallic, weight));
            _steelBlock.SetFloat(SmoothnessId, Mathf.Lerp(target.Smoothness, steelSmoothness, weight));
            target.Renderer.SetPropertyBlock(_steelBlock);
        }
    }

    private void RestoreSteel()
    {
        foreach (SteelTarget target in _steelTargets)
        {
            if (target.Renderer != null)
            {
                target.Renderer.SetPropertyBlock(null);
            }
        }

        _steelTargets.Clear();
        _steelActive = false;
        _steelWeight = 0f;
    }

    public void PlayWhirl()
    {
        if (_whirlPrefab != null)
        {
            // 공기 파동은 바람색(흰 빛)이라 직업 색을 곱하지 않는다. 자리에 남아 사방으로 퍼진다
            Spawn(_whirlPrefab, transform.position, null, false);
        }
    }

    private void OnDisable()
    {
        RestoreSteel();
        // 캐릭터가 꺼지면(조종 전환·사망) 남은 오라를 정리한다. 다시 켜지면 특성이 상태를 다시 알린다
        if (_speedAura != null)
        {
            Destroy(_speedAura.gameObject);
            _speedAura = null;
        }

        _speedSources.Clear();
    }

    public void PlayProc(Vector3 point)
    {
        if (_procPrefab == null || Time.time < _nextProc)
        {
            return;
        }

        _nextProc = Time.time + ProcInterval;
        Spawn(_procPrefab, point, null);
    }

    /// <summary>회복 연출. source가 있으면 그 자리에서 빛 줄기를 끌어오고, 없으면 몸의 회복 기운만 띄운다.</summary>
    public void PlayHeal(Vector3? source)
    {
        if (source.HasValue && _drainPrefab != null && Time.time >= _nextDrain)
        {
            _nextDrain = Time.time + DrainInterval;
            GameObject drain = Spawn(_drainPrefab, source.Value, null);
            if (drain != null && drain.TryGetComponent(out BloodDrainVfx vfx))
            {
                vfx.Play(transform);
            }
        }

        if (_absorbPrefab != null && Time.time >= _nextAbsorb)
        {
            _nextAbsorb = Time.time + AbsorbInterval;
            Spawn(_absorbPrefab, transform.position + Vector3.up * ChestHeight, transform);
        }
    }

    public void PlayPulse()
    {
        if (_pulsePrefab == null || Time.time < _nextPulse)
        {
            return;
        }

        _nextPulse = Time.time + PulseInterval;
        Spawn(_pulsePrefab, transform.position, transform);
    }

    private GameObject Spawn(GameObject prefab, Vector3 position, Transform parent, bool tint = true)
    {
        GameObject instance = Instantiate(prefab, position, Quaternion.identity, parent);
        Destroy(instance, SpawnLifetime);
        if (!tint)
        {
            return instance;
        }

        foreach (ParticleSystem system in instance.GetComponentsInChildren<ParticleSystem>(true))
        {
            ParticleSystem.MainModule main = system.main;
            ParticleSystem.MinMaxGradient start = main.startColor;
            start.color *= _color;
            start.colorMin *= _color;
            start.colorMax *= _color;
            main.startColor = start;
        }

        return instance;
    }
}
