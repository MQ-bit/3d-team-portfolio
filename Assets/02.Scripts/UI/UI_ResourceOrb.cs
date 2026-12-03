using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD 오른쪽 자원 구슬: 나중에 스킬 코스트로 쓸 마나 같은 자원을 액체 구슬로 보여 준다.
/// 조종 중인 직업에 맞춰 액체 색이 바뀐다 (광전사 검붉은 주황, 쌍석궁 청록, 마법사 보라).
/// 모양은 왼쪽 체력 구슬(UI_PlayerHealth)과 같고, 채움이 줄면 줄어든 만큼 옅은 층이 잠깐 남았다가 따라 줄어든다.
/// 채움은 조종 캐릭터의 자원을 읽는다: 광전사·쌍석궁은 ClassResource(ResourceData), 마법사는 마나(MageOrbMana).
/// 자원 컴포넌트가 없으면 가득 찬 것으로 그린다.
/// 링(UI_HealthRing, 자원 모드)은 이 구슬의 Fill·Ghost·RingColor를 그대로 읽는다.
/// </summary>
public class UI_ResourceOrb : MonoBehaviour
{
    private const float RefreshInterval = 0.25f;

    // ---- 연출 파라미터 (게임플레이 수치 아님)
    private const float BreathSpeed = 1.2f;
    private const float BreathDepth = 0.06f;
    // 자원이 줄면 남은 %를 체력 구슬(UI_PlayerHealth)과 같은 방식으로 잠깐 띄운다
    private const float PercentHoldSeconds = 1.2f;
    private const float PercentFadeSeconds = 0.5f;
    private const float PercentPopSeconds = 0.18f;
    private const float PercentPopScale = 1.3f;

    [SerializeField] private Image _fill;
    [SerializeField] private Image _back;
    [SerializeField] private Sprite _berserkerLiquid;
    [SerializeField] private Sprite _rogueLiquid;
    [SerializeField] private Sprite _mageLiquid;

    // 직업별 색: 구슬 바닥, 링 채움
    // 광전사 분노는 검붉은 주황 (11/29 develop의 호박색에서 되돌림)
    private static readonly Color BerserkerBack = new(0.074f, 0.019f, 0.023f, 0.95f);
    private static readonly Color BerserkerLiquidTint = new(0.96f, 0.85f, 0.91f);
    private static readonly Color RogueBack = new(0.01f, 0.07f, 0.06f, 0.95f);
    private static readonly Color MageBack = new(0.035f, 0.012f, 0.07f, 0.95f);
    private static readonly Color BerserkerRing = new(0.54f, 0.19f, 0.12f);
    private static readonly Color RogueRing = new(0.10f, 0.70f, 0.55f);
    private static readonly Color MageRing = new(0.40f, 0.16f, 0.66f);
    private static readonly Color BerserkerSurface = new(0.80f, 0.36f, 0.13f);   // 광전사 액체 주황에 맞춘 수면 색
    private Color _surfaceColor = BerserkerSurface;

    private Color _liquidTint = Color.white;
    private UI_OrbRefill _refill;
    private Image _ghost;
    private float _lastFill = -1f;
    private float _nextRefreshTime;
    private GameObject _current;
    private IClassResource _resource;
    private Text _percent;
    private float _percentShownAt = -100f;

    /// <summary>지금 채움 비율 0~1 (자원 컴포넌트가 없으면 1).</summary>
    public float Ratio { get; private set; } = 1f;

    public Image Fill => _fill;
    public Image Ghost => _ghost;
    public Color RingColor { get; private set; } = BerserkerRing;

    internal static Color GetRingColor(ClassType classType) => classType switch
    {
        ClassType.Crossbow => RogueRing,
        ClassType.Mage => MageRing,
        _ => BerserkerRing,
    };

    private void Awake()
    {
        if (_fill == null)
        {
            return;
        }

        // 채움 바로 뒤에 같은 모양의 옅은 층을 깔아, 줄어든 만큼이 잠깐 남았다가 따라 줄어든다
        _ghost = Instantiate(_fill, _fill.transform.parent);
        _ghost.name = "Ghost";
        _ghost.color = new Color(1f, 1f, 1f, 0.55f);
        _ghost.transform.SetAsFirstSibling();

        _refill = new UI_OrbRefill(_fill);
        _refill.AddWaveLayer(_ghost);

        _percent = UIKit.CreateText("SpendPercent", transform, string.Empty, 24, Color.white, FontStyle.Bold);
        _percent.alignment = TextAnchor.MiddleCenter;
        _percent.raycastTarget = false;
        _percent.horizontalOverflow = HorizontalWrapMode.Overflow;
        RectTransform percentRect = _percent.rectTransform;
        percentRect.anchorMin = percentRect.anchorMax = new Vector2(0.5f, 0.5f);
        percentRect.sizeDelta = new Vector2(140f, 40f);
        percentRect.anchoredPosition = Vector2.zero;
        Outline outline = _percent.gameObject.AddComponent<Outline>();
        outline.effectColor = UI_PlayerHealth.PercentOutlineColor;
        outline.effectDistance = new Vector2(1.5f, -1.5f);
        _percent.color = Color.clear;
    }

    private void OnDestroy() => _refill?.Dispose();

    private void OnEnable()
    {
        _nextRefreshTime = 0f;
    }

    private void Update()
    {
        if (_fill == null || Time.unscaledTime < _nextRefreshTime)
        {
            return;
        }

        _nextRefreshTime = Time.unscaledTime + RefreshInterval;
        var movement = PlayerMovement.FindControlled();
        GameObject controlled = movement != null ? movement.gameObject : null;
        if (controlled != null && controlled != _current)
        {
            _current = controlled;
            ApplyClass(controlled);
            _lastFill = -1f;
        }
    }

    private void LateUpdate()
    {
        if (_fill == null || _ghost == null)
        {
            return;
        }

        float now = Time.unscaledTime;
        Ratio = ReadRatio();
        float ratio = Mathf.Clamp01(Ratio);
        if (_lastFill < 0f)
        {
            _fill.fillAmount = _ghost.fillAmount = ratio;
            _refill.Reset();
        }

        if (_lastFill >= 0f && ratio < _lastFill - 0.002f)
        {
            _percentShownAt = now;
        }

        _lastFill = ratio;
        UpdatePercent(now, ratio);
        float shown = _fill.fillAmount;
        // 차오를 때와 줄어들 때 같은 속도·곡선
        _fill.fillAmount = UI_OrbRefill.SmoothTo(shown, ratio);
        // 자원은 잔상을 남기지 않는다: 계속 차오르는 중에 쓰면 잔상이 수면 위에 따로 떠 보인다 (액체가 부드럽게 내려가는 것으로 충분)
        _ghost.fillAmount = _fill.fillAmount;
        _refill.Update(shown, _surfaceColor);

        // 마나가 숨 쉬듯 아주 조금 밝아졌다 어두워진다
        float breath = 1f - BreathDepth * (0.5f + 0.5f * Mathf.Sin(now * BreathSpeed));
        _fill.color = new Color(_liquidTint.r * breath, _liquidTint.g * breath, _liquidTint.b * breath, 1f);
    }

    // 줄어든 순간 남은 %가 커졌다 돌아오고, 잠시 보인 뒤 흐려진다 (글자색은 체력 구슬·레벨 글자와 같다)
    private void UpdatePercent(float now, float ratio)
    {
        float age = now - _percentShownAt;
        float visible = 1f - Mathf.Clamp01((age - PercentHoldSeconds) / PercentFadeSeconds);
        if (visible <= 0f)
        {
            _percent.color = Color.clear;
            return;
        }

        _percent.text = $"{ratio * 100f:0.0}%";
        float pop = Mathf.Clamp01(age / PercentPopSeconds);
        _percent.rectTransform.localScale = Vector3.one * Mathf.Lerp(PercentPopScale, 1f, pop * pop * (3f - 2f * pop));
        Color color = UI_PlayerHealth.PercentColor;
        color.a = visible;
        _percent.color = color;
    }

    private float ReadRatio()
    {
        return _resource is Object alive && alive ? _resource.Ratio : 1f;
    }

    private void ApplyClass(GameObject player)
    {
        _resource = player.GetComponent<IClassResource>();
        // 직업은 붙어 있는 컴포넌트 종류가 아니라 직업 데이터(ClassStatsData)에서 읽는다
        ClassType classType = player.TryGetComponent(out PlayerMovement movement) && movement.ClassStats != null
            ? movement.ClassStats.ClassType
            : ClassType.Berserker;
        Sprite liquid = classType switch
        {
            ClassType.Crossbow => _rogueLiquid,
            ClassType.Mage => _mageLiquid,
            _ => _berserkerLiquid,
        };
        Color back = classType switch
        {
            ClassType.Crossbow => RogueBack,
            ClassType.Mage => MageBack,
            _ => BerserkerBack,
        };
        _liquidTint = classType == ClassType.Berserker ? BerserkerLiquidTint : Color.white;

        RingColor = GetRingColor(classType);
        // 광전사 링 색은 액체(주황)보다 훨씬 어두워서 수면은 액체색에 맞춘 값을 쓴다
        _surfaceColor = classType == ClassType.Berserker ? BerserkerSurface : RingColor;
        if (_back != null)
        {
            _back.color = back;
        }

        if (liquid != null)
        {
            _fill.sprite = liquid;
            if (_ghost != null)
            {
                _ghost.sprite = liquid;
                _ghost.color = new Color(_liquidTint.r, _liquidTint.g, _liquidTint.b, 0.55f);
            }
        }
    }
}

// 구슬 액체의 입체 연출: 물결을 타는 원근 타원 수면, 소용돌이 무늬, 몸통 음영, 윗선의 밝은 선 (모두 UI_OrbLiquid 셰이더가 그린다)
internal sealed class UI_OrbRefill
{
    // 연출 값 (게임플레이 수치 아님)
    private const float SurfaceTilt = 0.17f;      // 수면 타원 높이 = 폭 × 이 값 (위에서 비스듬히 내려다본 느낌)
    private const float RestingSurface = 0.5f;    // 출렁이지 않을 때도 남는 수면 빛 세기

    private readonly Image _fill;

    // 물결 윗선 (UI_OrbLiquid 셰이더): 높이 대비 진폭. 값이 바뀌면 크게 출렁이고, 멈춘 뒤 서서히 잔잔해진다
    private const float WaveRestAmp = 0.012f;     // 구슬 높이 164 기준 약 2px
    private const float WaveMotionAmp = 0.045f;   // 약 7px
    private const float SloshDecay = 1.6f;        // 출렁임이 줄어드는 빠르기 (1/초, 약 2초 뒤 거의 잔잔)
    private const float SloshPerChange = 20f;     // 한 번에 바뀐 양(비율)당 출렁임. 5%면 최대로 출렁인다
    private const float SloshIgnoredChange = 0.005f;   // 이보다 작은 변화(자원 회복 틱 등)는 출렁이지 않는다
    private const float SmoothResponse = 8f;      // 표시 값이 목표를 따라가는 빠르기 (SmoothTo)
    private float _slosh;
    private float _lastSpeed;
    private const float WaveRestSpeed = 2.2f;
    private const float WaveMotionSpeed = 5f;
    private static readonly int LevelId = Shader.PropertyToID("_Level");
    private static readonly int AmpId = Shader.PropertyToID("_Amp");
    private static readonly int PhaseId = Shader.PropertyToID("_Phase");
    private static readonly int SurfaceSizeId = Shader.PropertyToID("_SurfaceSize");
    private static readonly int SurfaceColorId = Shader.PropertyToID("_SurfaceColor");
    private static readonly int SurfaceGlowId = Shader.PropertyToID("_SurfaceGlow");
    private static Shader _waveShader;
    private readonly List<(Image Layer, Material Material)> _waves = new();
    private float _wavePhase;

    public UI_OrbRefill(Image fill)
    {
        _fill = fill;
        AddWaveLayer(fill);
    }

    /// <summary>표시 값을 목표로 부드럽게 옮긴다. 차오를 때와 줄어들 때 같은 속도·곡선이고, 거의 닿으면 맞춘다.</summary>
    public static float SmoothTo(float shown, float target)
    {
        const float snapThreshold = 0.0005f;
        float blend = 1f - Mathf.Exp(-SmoothResponse * Time.unscaledDeltaTime);
        return Mathf.Abs(target - shown) > snapThreshold ? Mathf.Lerp(shown, target, blend) : target;
    }

    public void Reset()
    {
        _slosh = 0f;
        _lastSpeed = 0f;
    }

    /// <summary>만든 재질을 지운다. 구슬을 가진 컴포넌트의 OnDestroy에서 부른다 (HUD를 다시 만들 때 재질이 쌓이지 않게).</summary>
    public void Dispose()
    {
        foreach ((Image _, Material material) in _waves)
        {
            if (material != null)
            {
                UnityEngine.Object.Destroy(material);
            }
        }

        _waves.Clear();
    }

    /// <summary>
    /// 액체 층(채움·잔상)의 윗선을 반듯한 가로선 대신 물결로 그린다. Filled 대신 셰이더가 fillAmount 높이에서 자른다.
    /// fillAmount는 그대로 써도 된다 (링이 그 값을 읽는다). 셰이더가 없으면 원래 Filled 방식 그대로 둔다.
    /// </summary>
    public void AddWaveLayer(Image layer)
    {
        if (_waveShader == null)
        {
            _waveShader = Resources.Load<Shader>("UI_OrbLiquid");
        }

        if (_waveShader == null || layer == null)
        {
            return;
        }

        // 구슬 층마다 재질을 하나 만든다. Dispose에서 지운다
        var material = new Material(_waveShader) { name = "OrbLiquidWave" };
        // 원래 재질(HUD_OrbLiquidDetail)의 액체 질감 값을 이어받는다
        Material original = layer.material;
        if (original != null && original.HasProperty("_LiquidDetail"))
        {
            material.SetFloat("_LiquidDetail", original.GetFloat("_LiquidDetail"));
            material.SetVector("_LiquidPatternScale", original.GetVector("_LiquidPatternScale"));
        }

        layer.type = Image.Type.Simple;
        layer.material = material;
        _waves.Add((layer, material));
    }

    // 수면 빛도 셰이더가 물결 윗선을 따라 그린다 (따로 띄운 이미지는 물결과 어긋나 보였다)
    private void UpdateWaves(float eased, float deltaTime, Vector4 surfaceSize, Color surfaceColor, float surfaceGlow)
    {
        _wavePhase += Mathf.Lerp(WaveRestSpeed, WaveMotionSpeed, eased) * deltaTime;
        float amp = Mathf.Lerp(WaveRestAmp, WaveMotionAmp, eased);
        foreach ((Image layer, Material material) in _waves)
        {
            if (layer == null)
            {
                continue;
            }

            material.SetFloat(LevelId, layer.fillAmount);
            material.SetFloat(AmpId, amp);
            material.SetFloat(PhaseId, _wavePhase);
            material.SetVector(SurfaceSizeId, surfaceSize);
            material.SetColor(SurfaceColorId, surfaceColor);
            material.SetFloat(SurfaceGlowId, surfaceGlow);
        }
    }

    public void Update(float previousFill, Color tint)
    {
        float fill = _fill.fillAmount;
        float deltaTime = Time.unscaledDeltaTime;
        // 출렁임은 값이 "새로" 바뀐 순간에 한 번 튕긴다. 표시 값은 SmoothTo로 따라가므로 처음 프레임의 속도는 바뀐 양 × SmoothResponse다.
        // 그래서 속도가 늘어난 만큼을 새로 바뀐 양으로 본다. 꾸준한 자연 회복은 속도가 일정해 튕기지 않는다
        float speed = Mathf.Abs(fill - previousFill) / Mathf.Max(deltaTime, 0.0001f);
        float newChange = Mathf.Max(0f, speed - _lastSpeed) / SmoothResponse;
        _lastSpeed = speed;
        float kick = Mathf.Max(0f, newChange - SloshIgnoredChange) * SloshPerChange;
        // 튕기면 바로 커지고, 이후 지수적으로 줄어 크게 흔들리다 점점 잔잔해진다
        _slosh = Mathf.Clamp01(_slosh * Mathf.Exp(-SloshDecay * deltaTime) + kick);
        float eased = _slosh * _slosh * (3f - 2f * _slosh);

        // 수면 빛도 물결과 같은 값으로 함께 잦아든다. 평소에도 은은하게 보이고, 출렁이는 동안 더 또렷해지며 윗선이 밝게 빛난다
        float edgeFade = Mathf.Clamp01(Mathf.Min(fill, 1f - fill) / 0.08f);
        var surfaceColor = Color.Lerp(tint, Color.white, 0.08f);
        surfaceColor.a = Mathf.Lerp(RestingSurface, 0.9f, eased) * edgeFade;
        // 타원 폭은 그 높이의 액체 폭 전체(구슬 벽까지). 좁으면 양옆에 평평한 어깨가 남아 판처럼 보인다
        float halfWidth = Chord(fill) * 0.5f;
        float halfHeight = halfWidth * SurfaceTilt * edgeFade;
        // 구 중심에서 h만큼 위의 수평 원을 기울여 보면 중심이 h × cos(기울기)로 보인다. 이 높이에 두어야 타원이 구슬 윤곽에 접하고 벽 밖으로 삐져나가지 않는다
        float height = fill - 0.5f;
        float centerOffset = height * (Mathf.Sqrt(1f - SurfaceTilt * SurfaceTilt) - 1f);
        UpdateWaves(eased, deltaTime, new Vector4(halfWidth, halfHeight, centerOffset, 0f), surfaceColor, eased * edgeFade * 0.6f);
    }

    // 구슬(원) 안에서 높이 fill(0~1)일 때 가로 폭 비율
    private static float Chord(float fill)
    {
        float normalizedHeight = 2f * fill - 1f;
        return Mathf.Sqrt(Mathf.Max(0f, 1f - normalizedHeight * normalizedHeight));
    }
}
