using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD 스킬 칸 하나: 아이콘, 쿨타임 오버레이(위에서부터 시계 반대 방향으로 줄어듦), 남은 초,
/// 테두리를 따라 차오르는 쿨타임 게이지(위에서부터 시계 방향으로 채워지고, 다 차면 반짝이며 사라짐).
/// UI_SkillBar가 아이콘과 쿨타임 출처를 넣어 준다.
/// 11/23 개선 (코드로 덧붙임, 프리팹 그대로): 키 이름을 키캡 모양 판에 올리고(LMB → 좌클릭 등 한국어),
/// 충전이 여럿인 칸(회피 2회 등)은 오른쪽 아래에 남은 충전 수를 보여 준다. 충전이 남아 있으면 쿨타임이 돌아도 쓸 수 있으므로
/// 어둡게 덮지 않고 테두리 게이지만 채운다. 다 써서 못 쓸 때만 덮고 아이콘을 어둡게 한다. 다시 쓸 수 있게 되면 칸 뒤가 금색으로 번쩍인다.
/// 패시브 칸은 같은 자리에 중첩 수를 보여 준다 (광전사 투지, 쌍석궁 증오. 최대면 밝게). 중첩이 없는 패시브(메이지 여세)는 띄우지 않는다.
/// </summary>
public class UI_SkillSlot : MonoBehaviour
{
    // 남은 시간이 이보다 짧으면 소수점 한 자리로 표시한다
    private const float DecimalThreshold = 1f;
    // 쿨타임이 끝난 순간 게이지가 반짝이는 연출 (실제 시간 초, 가장 커졌을 때의 배율)
    private const float ReadyFlashSeconds = 0.35f;
    private const float ReadyFlashScale = 1.18f;

    [SerializeField] private SkillSlot _slot;
    [SerializeField] private Image _icon;
    [SerializeField] private Image _cooldownFill;
    [Tooltip("쿨타임이 흐른 만큼 테두리를 따라 차오르는 원형 게이지 (Image Type = Filled, Radial 360. 없으면 비워 둠)")]
    [SerializeField] private Image _cooldownRing;
    [SerializeField] private Text _cooldownText;
    [Tooltip("패시브처럼 꺼진 상태를 어둡게 덮는 오브젝트 (없으면 비워 둠)")]
    [SerializeField] private GameObject _inactiveOverlay;

    // 키캡·충전 표시·준비 빛 (연출 값)
    private const int CooldownFontSize = 26;
    private const int KeyFontSize = 15;
    private const float KeyCapPadding = 16f;
    private const float KeyCapHeight = 22f;
    private const float ChargeBadgeSize = 26f;
    private const float ReadyGlowScale = 1.9f;
    private const float BlockedIconBrightness = 0.45f;

    private SkillCooldowns _cooldowns;
    private System.Func<int> _stacks;      // 패시브 중첩 (없으면 null)
    private System.Func<int> _maxStacks;
    private Text _chargeText;
    private Image _chargeBadge;
    private Image _readyGlow;
    private Color _ringColor;
    private bool _wasCooling;
    private float _readyFlashEndTime;

    public SkillSlot Slot => _slot;

    /// <summary>지금 캐릭터의 이 칸 스킬 이름 (예: 대지 베기). UI_SkillBar가 넣는다. 특성 설명에 키를 붙일 때 쓴다.</summary>
    public string SkillName { get; private set; }

    public void SetSkillName(string skillName) => SkillName = skillName;

    /// <summary>지금 보여 주는 스킬 아이콘 (특성 아이콘이 없을 때 대신 쓴다).</summary>
    public Sprite Icon => _icon != null ? _icon.sprite : null;

    private void Awake()
    {
        if (_cooldownRing != null)
        {
            _ringColor = _cooldownRing.color;
            _cooldownRing.enabled = false;
        }

        if (_cooldownText != null)
        {
            _cooldownText.fontSize = CooldownFontSize;
            _cooldownText.fontStyle = FontStyle.Bold;
        }
    }

    // 테마는 다른 화면이 Awake에서 넣으므로 Start에서 꾸민다
    private void Start()
    {
        BuildReadyGlow();
        BuildKeyCap();
        BuildChargeBadge();
    }

    private void BuildReadyGlow()
    {
        var rect = (RectTransform)transform;
        _readyGlow = UIKit.CreateImage("ReadyGlow", rect, UIKit.SoftGlow, Color.clear);
        _readyGlow.rectTransform.SetAsFirstSibling();
        _readyGlow.rectTransform.sizeDelta = rect.rect.size * ReadyGlowScale;
    }

    // 키 글자 뒤에 어두운 키캡 판 + 테두리
    private void BuildKeyCap()
    {
        Transform keyTransform = transform.Find("Key");
        if (keyTransform == null || !keyTransform.TryGetComponent(out Text key))
        {
            return;
        }

        UIThemeData theme = UIKit.Theme;
        key.text = KeyLabel(_slot, key.text);
        key.fontSize = KeyFontSize;
        key.fontStyle = FontStyle.Bold;
        key.color = theme.Text;

        var keyRect = (RectTransform)keyTransform;
        Image cap = UIKit.CreateImage("KeyCap", keyRect.parent, theme.Panel, new Color(0.06f, 0.05f, 0.06f, 0.92f));
        RectTransform capRect = cap.rectTransform;
        capRect.anchorMin = keyRect.anchorMin;
        capRect.anchorMax = keyRect.anchorMax;
        capRect.pivot = keyRect.pivot;
        capRect.anchoredPosition = keyRect.anchoredPosition;
        capRect.sizeDelta = new Vector2(key.preferredWidth + KeyCapPadding, KeyCapHeight);
        capRect.SetSiblingIndex(keyRect.GetSiblingIndex());
        if (theme.Frame != null)
        {
            Image capFrame = UIKit.CreateImage("KeyCapFrame", capRect, theme.Frame, new Color(theme.Accent.r, theme.Accent.g, theme.Accent.b, 0.55f));
            UIKit.Stretch(capFrame.rectTransform, -2f);
        }
    }

    // 오른쪽 아래 남은 충전 수 (충전이 여럿인 칸만)
    private void BuildChargeBadge()
    {
        UIThemeData theme = UIKit.Theme;
        _chargeBadge = UIKit.CreateImage("Charges", transform, theme.Circle, new Color(0.06f, 0.05f, 0.06f, 0.95f));
        RectTransform rect = _chargeBadge.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
        rect.sizeDelta = Vector2.one * ChargeBadgeSize;
        rect.anchoredPosition = new Vector2(-6f, 10f);
        _chargeText = UIKit.CreateText("Count", rect, "2", KeyFontSize + 1, theme.Accent, FontStyle.Bold);
        UIKit.Stretch(_chargeText.rectTransform);
        _chargeBadge.gameObject.SetActive(false);
    }

    private static string KeyLabel(SkillSlot slot, string fallback)
    {
        string name = KeyName(slot);
        return string.IsNullOrEmpty(name) ? fallback : name;
    }

    /// <summary>칸의 키 이름 (좌클릭·우클릭·Space·Q·E·R·패시브). 키캡과 특성 설명이 같은 이름을 쓴다.</summary>
    public static string KeyName(SkillSlot slot)
    {
        return slot switch
        {
            SkillSlot.Basic => "좌클릭",
            SkillSlot.Heavy => "우클릭",
            SkillSlot.Dodge => "Space",
            SkillSlot.Q => "Q",
            SkillSlot.E => "E",
            SkillSlot.R => "R",
            SkillSlot.Passive => "패시브",
            _ => null,
        };
    }

    private void Update()
    {
        RefreshCooldown();
    }

    public void SetIcon(Sprite icon)
    {
        if (_icon == null)
        {
            return;
        }

        _icon.sprite = icon;
        _icon.color = icon != null ? Color.white : Color.clear;
    }

    public void Bind(SkillCooldowns cooldowns)
    {
        _cooldowns = cooldowns;
        BindStacks(cooldowns);
        // 다른 캐릭터로 바뀐 것은 쿨타임이 끝난 것이 아니므로 반짝이지 않는다
        _wasCooling = false;
        _readyFlashEndTime = 0f;
        RefreshCooldown();
    }

    /// <summary>패시브 활성화 표시. false면 어둡게 덮는다.</summary>
    public void SetActive(bool isActive)
    {
        if (_inactiveOverlay != null)
        {
            _inactiveOverlay.SetActive(!isActive);
        }
    }

    private void RefreshCooldown()
    {
        float remaining = _cooldowns != null ? _cooldowns.GetRemaining(_slot) : 0f;
        float duration = _cooldowns != null ? _cooldowns.GetDuration(_slot) : 0f;
        bool isCooling = remaining > 0f && duration > 0f;
        int maxCharges = _cooldowns != null ? _cooldowns.GetMaxCharges(_slot) : 1;
        int charges = _cooldowns != null ? _cooldowns.GetCharges(_slot) : 0;
        // 충전이 남아 있으면 쿨타임이 돌아도 지금 쓸 수 있다 → 덮지 않는다
        bool blocked = isCooling && (maxCharges <= 1 || charges <= 0);

        if (_cooldownFill != null)
        {
            _cooldownFill.fillAmount = blocked ? remaining / duration : 0f;
        }

        if (_icon != null && _icon.sprite != null)
        {
            float brightness = blocked ? BlockedIconBrightness : 1f;
            _icon.color = new Color(brightness, brightness, brightness, 1f);
        }

        RefreshCharges(maxCharges, charges);
        RefreshRing(isCooling, isCooling ? 1f - remaining / duration : 1f);
        RefreshReadyGlow();

        if (_cooldownText == null)
        {
            return;
        }

        _cooldownText.gameObject.SetActive(blocked);
        if (blocked)
        {
            _cooldownText.text = remaining < DecimalThreshold
                ? remaining.ToString("0.0")
                : Mathf.CeilToInt(remaining).ToString();
        }
    }

    // 패시브 칸이면 그 캐릭터의 중첩 패시브를 찾아 둔다 (캐릭터가 바뀔 때만)
    private void BindStacks(SkillCooldowns cooldowns)
    {
        _stacks = null;
        _maxStacks = null;
        if (_slot != SkillSlot.Passive || cooldowns == null)
        {
            return;
        }

        if (cooldowns.TryGetComponent(out BerserkerFury fury))
        {
            _stacks = () => fury.Stacks;
            _maxStacks = () => fury.MaxStacks;
        }
        else if (cooldowns.TryGetComponent(out RogueHatred hatred))
        {
            _stacks = () => hatred.Stacks;
            _maxStacks = () => hatred.MaxStacks;
        }
    }

    private void RefreshCharges(int maxCharges, int charges)
    {
        if (_chargeBadge == null)
        {
            return;
        }

        if (_stacks != null)
        {
            if (!_chargeBadge.gameObject.activeSelf)
            {
                _chargeBadge.gameObject.SetActive(true);
            }

            int stacks = _stacks();
            bool full = stacks >= _maxStacks();
            _chargeText.text = stacks.ToString();
            _chargeText.color = full ? Color.white : stacks > 0 ? UIKit.Theme.Accent : UIKit.Theme.SubText;
            _chargeBadge.color = full ? new Color(0.55f, 0.18f, 0.1f, 0.95f) : new Color(0.06f, 0.05f, 0.06f, 0.95f);
            return;
        }

        bool show = maxCharges > 1;
        if (_chargeBadge.gameObject.activeSelf != show)
        {
            _chargeBadge.gameObject.SetActive(show);
        }

        if (show)
        {
            _chargeText.text = charges.ToString();
            _chargeText.color = charges > 0 ? UIKit.Theme.Accent : UIKit.Theme.SubText;
        }
    }

    // 다시 쓸 수 있게 된 순간 칸 뒤가 금색으로 번쩍이고 사라진다 (테두리 게이지 반짝임과 같은 시간)
    private void RefreshReadyGlow()
    {
        if (_readyGlow == null)
        {
            return;
        }

        float flashLeft = Mathf.Clamp01((_readyFlashEndTime - Time.unscaledTime) / ReadyFlashSeconds);
        Color accent = UIKit.Theme.Accent;
        _readyGlow.color = new Color(accent.r, accent.g, accent.b, 0.8f * flashLeft);
    }

    // 쿨타임 중에는 흐른 비율만큼 채우고, 끝난 순간에는 가득 찬 채로 살짝 커지며 사라진다
    private void RefreshRing(bool isCooling, float progress)
    {
        if (_cooldownRing == null)
        {
            return;
        }

        if (_wasCooling && !isCooling)
        {
            _readyFlashEndTime = Time.unscaledTime + ReadyFlashSeconds;
        }

        _wasCooling = isCooling;

        if (isCooling)
        {
            _readyFlashEndTime = 0f;
            Show(progress, _ringColor, 1f);
            return;
        }

        float flashLeft = (_readyFlashEndTime - Time.unscaledTime) / ReadyFlashSeconds;
        if (flashLeft <= 0f)
        {
            _cooldownRing.enabled = false;
            return;
        }

        var flash = Color.Lerp(_ringColor, Color.white, flashLeft);
        flash.a = _ringColor.a * flashLeft;
        Show(1f, flash, Mathf.Lerp(ReadyFlashScale, 1f, flashLeft));
    }

    private void Show(float fill, Color color, float scale)
    {
        _cooldownRing.enabled = true;
        _cooldownRing.fillAmount = fill;
        _cooldownRing.color = color;
        _cooldownRing.rectTransform.localScale = Vector3.one * scale;
    }
}
