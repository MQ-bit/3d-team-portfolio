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
    private const float GhostHoldSeconds = 0.35f;   // 줄어든 부분이 그대로 머무는 시간
    private const float GhostSpeed = 0.5f;          // 그 뒤 따라 줄어드는 속도 (초당 비율)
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
    private float _ghostHoldUntil;
    private float _lastFill = -1f;
    private float _nextRefreshTime;
    private GameObject _current;
    private ClassResource _resource;
    private MageOrbMana _mana;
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
            _ghostHoldUntil = 0f;
            _refill.Reset();
        }

        if (_lastFill >= 0f && ratio < _lastFill - 0.002f)
        {
            _ghostHoldUntil = now + GhostHoldSeconds;
            _percentShownAt = now;
        }

        _lastFill = ratio;
        UpdatePercent(now, ratio);
        float shown = _fill.fillAmount;
        // 차오를 때와 줄어들 때 같은 속도·곡선
        _fill.fillAmount = ratio < shown ? UI_OrbRefill.SmoothFall(shown, ratio) : UI_OrbRefill.SmoothRise(shown, ratio);
        _refill.Update(shown, _surfaceColor);
        _ghost.fillAmount = UI_OrbRefill.DrainGhost(_ghost.fillAmount, _fill.fillAmount, _ghostHoldUntil, now, GhostSpeed);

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
        return _mana != null ? _mana.ManaRatio : _resource != null ? _resource.Ratio : 1f;
    }

    private void ApplyClass(GameObject player)
    {
        player.TryGetComponent(out _resource);
        player.TryGetComponent(out _mana);
        Sprite liquid = _berserkerLiquid;
        _liquidTint = BerserkerLiquidTint;
        Color back = BerserkerBack;
        ClassType classType = ClassType.Berserker;
        if (player.TryGetComponent(out RogueHatred _))
        {
            liquid = _rogueLiquid;
            _liquidTint = Color.white;
            back = RogueBack;
            classType = ClassType.Crossbow;
        }
        else if (player.TryGetComponent(out MageOrbMana _))
        {
            liquid = _mageLiquid;
            _liquidTint = Color.white;
            back = MageBack;
            classType = ClassType.Mage;
        }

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

// 구슬 액체의 입체 연출: 원근 타원 수면(평소에도 은은하게, 앞 가장자리가 밝다) + 차오를 때 수면 아래로 스며드는 빛 + 물결 선
internal sealed class UI_OrbRefill
{
    // 연출 값 (게임플레이 수치 아님)
    private const float SurfaceTilt = 0.17f;      // 수면 타원 높이 = 폭 × 이 값 (위에서 비스듬히 내려다본 느낌)
    private const float DepthGlowHeight = 26f;    // 수면 아래 빛 띠 높이(px)
    private const float FadeSpeed = 2.2f;         // 차오름이 멈춘 뒤 연출이 사라지는 속도 (작을수록 오래 남는다)
    private const float RestingSurface = 0.5f;    // 차오르지 않을 때도 남는 수면 타원 불투명도

    private static Sprite _surfaceSprite;
    private static Sprite _discSprite;
    private static Sprite _depthSprite;
    private readonly Image _fill;
    private readonly Image _depth;
    private readonly Image _disc;
    private readonly Image _surface;
    private float _opacity;

    // 물결 윗선 (UI_OrbLiquid 셰이더): 높이 대비 진폭, 평소엔 잔잔하고 차오르거나 출렁일 때 커진다
    private const float WaveRestAmp = 0.015f;     // 구슬 높이 164 기준 약 2.5px
    private const float WaveMotionAmp = 0.03f;
    private const float WaveRestSpeed = 2.2f;
    private const float WaveMotionSpeed = 5f;
    private static readonly int LevelId = Shader.PropertyToID("_Level");
    private static readonly int AmpId = Shader.PropertyToID("_Amp");
    private static readonly int PhaseId = Shader.PropertyToID("_Phase");
    private static Shader _waveShader;
    private readonly List<(Image Layer, Material Material)> _waves = new();
    private float _wavePhase;

    public UI_OrbRefill(Image fill)
    {
        _fill = fill;
        AddWaveLayer(fill);
        _surfaceSprite ??= UI_StarShine.DrawSprite(64, SurfacePixel);
        _discSprite ??= UI_StarShine.DrawSprite(128, DiscPixel);
        _depthSprite ??= UI_StarShine.DrawSprite(64, DepthPixel);
        Transform parent = fill.transform.parent;
        _depth = UIKit.CreateImage("RefillDepthGlow", parent, _depthSprite, Color.clear);
        _disc = UIKit.CreateImage("RefillSurfaceDisc", parent, _discSprite, Color.clear);
        _surface = UIKit.CreateImage("RecoverySurface", parent, _surfaceSprite, Color.clear);
        UIKit.Place(_depth.rectTransform, new Vector2(0.5f, 0f), Vector2.zero, Vector2.zero);
        _depth.rectTransform.pivot = new Vector2(0.5f, 1f);   // 수면에서 아래로 늘어진다
        UIKit.Place(_disc.rectTransform, new Vector2(0.5f, 0f), Vector2.zero, Vector2.zero);
        UIKit.Place(_surface.rectTransform, new Vector2(0.5f, 0f), Vector2.zero, Vector2.zero);
    }

    public static float SmoothRise(float shown, float target)
    {
        const float response = 8f;
        const float snapThreshold = 0.0005f;
        float blend = 1f - Mathf.Exp(-response * Time.unscaledDeltaTime);
        return target - shown > snapThreshold ? Mathf.Lerp(shown, target, blend) : target;
    }

    // 줄어들 때: 차오를 때(SmoothRise)와 같은 속도·곡선으로 부드럽게 내려간다
    public static float SmoothFall(float shown, float target)
    {
        const float response = 8f;
        const float snapThreshold = 0.0005f;
        float blend = 1f - Mathf.Exp(-response * Time.unscaledDeltaTime);
        return shown - target > snapThreshold ? Mathf.Lerp(shown, target, blend) : target;
    }

    // 잔상층: 멈춰 있다가 천천히 출발해 빨라지고, 채움에 가까워지면 느려지며 닿는다 (일정 속도로 내려가지 않게)
    public static float DrainGhost(float ghost, float fill, float holdUntil, float now, float speed)
    {
        if (ghost <= fill || now < holdUntil)
        {
            return Mathf.Max(ghost, fill);
        }

        float rampUp = Mathf.Clamp01((now - holdUntil) / 0.3f);
        float slowDown = Mathf.Clamp((ghost - fill) / 0.1f, 0.15f, 1f);
        return Mathf.MoveTowards(ghost, fill, speed * 1.5f * rampUp * rampUp * slowDown * Time.unscaledDeltaTime);
    }

    public void Reset()
    {
        _opacity = 0f;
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

        // shortcut: 구슬 층마다 재질을 하나 만들고 씬이 바뀌어도 지우지 않는다(구슬 2개 × 층 2개), 구슬이 많아지면 정리한다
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

    private void UpdateWaves(float motion, float deltaTime)
    {
        _wavePhase += Mathf.Lerp(WaveRestSpeed, WaveMotionSpeed, motion) * deltaTime;
        float amp = Mathf.Lerp(WaveRestAmp, WaveMotionAmp, motion);
        foreach ((Image layer, Material material) in _waves)
        {
            if (layer == null)
            {
                continue;
            }

            material.SetFloat(LevelId, layer.fillAmount);
            material.SetFloat(AmpId, amp);
            material.SetFloat(PhaseId, _wavePhase);
        }
    }

    public void Update(float previousFill, Color tint)
    {
        float fill = _fill.fillAmount;
        float deltaTime = Time.unscaledDeltaTime;
        // 차오를 때와 줄어들 때를 똑같이 다룬다: 움직이는 빠르기만큼 수면 빛·물결이 켜진다
        float moveSpeed = Mathf.Abs(fill - previousFill) / Mathf.Max(deltaTime, 0.0001f);
        float target = Mathf.Clamp01(moveSpeed * 16f);
        // 움직일 때는 빨리 켜지고, 멈추면 천천히 사라진다
        _opacity = Mathf.MoveTowards(_opacity, target, (target > _opacity ? 8f : FadeSpeed) * deltaTime);

        float edgeFade = Mathf.Clamp01(Mathf.Min(fill, 1f - fill) / 0.08f);
        float chord = Chord(fill);
        float phase = Time.unscaledTime * 7f;
        float motion = _opacity * edgeFade;
        UpdateWaves(Mathf.Clamp01(motion), deltaTime);
        Rect rect = _fill.rectTransform.rect;
        float surfaceY = rect.height * fill + Mathf.Sin(phase * 1.4f) * 0.7f * motion;
        float width = rect.width * chord * 0.86f;
        // 흰빛을 조금만 섞어 액체색에 가까운 수면 색 (흰빛이 많으면 이질적이다)
        var light = Color.Lerp(tint, Color.white, 0.15f);

        // 원근 타원 수면: 평소에도 은은하게 보이고(입체감), 차오르는 동안 더 또렷해지며 살짝 흔들린다
        _disc.rectTransform.anchoredPosition = new Vector2(0f, surfaceY);
        _disc.rectTransform.sizeDelta = new Vector2(width, width * SurfaceTilt * (1f + 0.08f * Mathf.Cos(phase) * motion));
        _disc.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(phase) * 2f * motion);
        var discColor = Color.Lerp(tint, Color.white, 0.08f);
        discColor.a = Mathf.Lerp(RestingSurface, 0.9f, _opacity) * edgeFade;
        _disc.color = discColor;

        // 수면 아래 빛: 띠 아래쪽 폭이 구슬 밖으로 나가지 않게 두 높이의 좁은 쪽 폭을 쓴다
        float depthBottom = fill - DepthGlowHeight / Mathf.Max(rect.height, 1f);
        float depthWidth = rect.width * Mathf.Min(chord, Chord(Mathf.Max(0f, depthBottom))) * 0.9f;
        _depth.rectTransform.anchoredPosition = new Vector2(0f, surfaceY);
        _depth.rectTransform.sizeDelta = new Vector2(depthWidth, DepthGlowHeight);
        Color depthColor = light;
        depthColor.a = _opacity * edgeFade * 0.55f;   // 차오를 때만
        _depth.color = depthColor;

        // 앞 가장자리 물결 선
        _surface.rectTransform.anchoredPosition = new Vector2(0f, surfaceY - width * SurfaceTilt * 0.42f);
        _surface.rectTransform.sizeDelta = new Vector2(width * 0.92f, 5f + Mathf.Cos(phase) * 0.8f * motion);
        _surface.rectTransform.localRotation = _disc.rectTransform.localRotation;
        Color color = light;
        color.a = _opacity * edgeFade * 0.6f;         // 차오를 때만
        _surface.color = color;
    }

    // 구슬(원) 안에서 높이 fill(0~1)일 때 가로 폭 비율
    private static float Chord(float fill)
    {
        float normalizedHeight = 2f * fill - 1f;
        return Mathf.Sqrt(Mathf.Max(0f, 1f - normalizedHeight * normalizedHeight));
    }

    // 원근 타원 수면: 안쪽은 옅게 비치고, 앞(아래) 가장자리가 가장 밝고, 뒤(위) 가장자리는 어둡게 비친다
    private static Color DiscPixel(float x, float y)
    {
        float r = Mathf.Sqrt(x * x + y * y);
        if (r >= 1f)
        {
            return Color.clear;
        }

        float rim = Mathf.Clamp01((r - 0.72f) / 0.28f);
        rim = rim * rim * (3f - 2f * rim) * Mathf.Clamp01(1f - (r - 0.92f) / 0.08f);
        float front = Mathf.Clamp01(0.5f - 0.5f * y);           // 아래쪽(앞)일수록 1
        // 윗면은 뒤쪽(빈 공간 위)까지 액체로 보이도록 불투명하게 채운다. 옅으면 앞 가장자리만 보여 반만 찬 것처럼 보인다
        float face = 0.62f + 0.16f * front;
        float shine = Mathf.Exp(-((x + 0.35f) * (x + 0.35f) * 6f + (y - 0.25f) * (y - 0.25f) * 14f)) * 0.5f;   // 왼쪽 위 반사광
        float alpha = Mathf.Max(face + shine, rim * Mathf.Lerp(0.35f, 1f, front));
        return new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
    }

    // 수면 아래로 스며드는 빛: 위(수면)에서 가장 밝고 아래로 사라지며, 양옆도 부드럽게 사라진다
    private static Color DepthPixel(float x, float y)
    {
        float down = Mathf.Clamp01(0.5f + 0.5f * y);             // 위쪽(수면)이 1
        float side = Mathf.Clamp01(1f - x * x);
        return new Color(1f, 1f, 1f, down * down * side);
    }

    private static Color SurfacePixel(float x, float y)
    {
        float ripple = Mathf.Sin(x * Mathf.PI) * 0.36f;
        float distance = Mathf.Abs(y - ripple);
        float crest = Mathf.Clamp01(1f - distance * 3.6f);
        float glow = Mathf.Clamp01(1f - distance * 1.5f) * 0.35f;
        return new Color(1f, 1f, 1f, Mathf.Max(crest, glow) * (1f - x * x));
    }
}
