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

    private Color _liquidTint = Color.white;
    private UI_OrbRefill _refill;
    private Image _ghost;
    private float _ghostHoldUntil;
    private float _lastFill = -1f;
    private float _nextRefreshTime;
    private GameObject _current;
    private ClassResource _resource;
    private MageOrbMana _mana;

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
        }

        _lastFill = ratio;
        float shown = _fill.fillAmount;
        _fill.fillAmount = UI_OrbRefill.SmoothRise(shown, ratio);
        _refill.Update(shown, RingColor);
        if (_ghost.fillAmount < _fill.fillAmount)
        {
            _ghost.fillAmount = _fill.fillAmount;
        }
        else if (now >= _ghostHoldUntil)
        {
            _ghost.fillAmount = Mathf.MoveTowards(_ghost.fillAmount, _fill.fillAmount, GhostSpeed * Time.unscaledDeltaTime);
        }

        // 마나가 숨 쉬듯 아주 조금 밝아졌다 어두워진다
        float breath = 1f - BreathDepth * (0.5f + 0.5f * Mathf.Sin(now * BreathSpeed));
        _fill.color = new Color(_liquidTint.r * breath, _liquidTint.g * breath, _liquidTint.b * breath, 1f);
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

internal sealed class UI_OrbRefill
{
    private static Sprite _surfaceSprite;
    private readonly Image _fill;
    private readonly Image _surface;
    private float _opacity;

    public UI_OrbRefill(Image fill)
    {
        _fill = fill;
        _surfaceSprite ??= UI_StarShine.DrawSprite(64, SurfacePixel);
        _surface = UIKit.CreateImage("RecoverySurface", fill.transform.parent, _surfaceSprite, Color.clear);
        UIKit.Place(_surface.rectTransform, new Vector2(0.5f, 0f), Vector2.zero, Vector2.zero);
    }

    public static float SmoothRise(float shown, float target)
    {
        const float response = 8f;
        const float snapThreshold = 0.0005f;
        float blend = 1f - Mathf.Exp(-response * Time.unscaledDeltaTime);
        return target - shown > snapThreshold ? Mathf.Lerp(shown, target, blend) : target;
    }

    public void Reset()
    {
        _opacity = 0f;
    }

    public void Update(float previousFill, Color tint)
    {
        float fill = _fill.fillAmount;
        float deltaTime = Time.unscaledDeltaTime;
        float riseSpeed = (fill - previousFill) / Mathf.Max(deltaTime, 0.0001f);
        _opacity = Mathf.MoveTowards(_opacity, Mathf.Clamp01(riseSpeed * 12f), 5f * deltaTime);

        float edgeFade = Mathf.Clamp01(Mathf.Min(fill, 1f - fill) / 0.08f);
        float normalizedHeight = 2f * fill - 1f;
        float chord = Mathf.Sqrt(Mathf.Max(0f, 1f - normalizedHeight * normalizedHeight));
        float phase = Time.unscaledTime * 7f;
        float motion = _opacity * edgeFade;
        Rect rect = _fill.rectTransform.rect;
        _surface.rectTransform.anchoredPosition = new Vector2(0f, rect.height * fill + Mathf.Sin(phase * 1.4f) * 0.7f * motion);
        _surface.rectTransform.sizeDelta = new Vector2(rect.width * chord * 0.83f, 5f + Mathf.Cos(phase) * 0.8f * motion);
        _surface.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(phase) * 2.5f * motion);
        var color = Color.Lerp(tint, Color.white, 0.35f);
        color.a = motion * 0.52f;
        _surface.color = color;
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
