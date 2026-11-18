using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD 스킬 칸 하나: 아이콘, 쿨타임 오버레이(위에서부터 시계 반대 방향으로 줄어듦), 남은 초,
/// 테두리를 따라 차오르는 쿨타임 게이지(위에서부터 시계 방향으로 채워지고, 다 차면 반짝이며 사라짐).
/// UI_SkillBar가 아이콘과 쿨타임 출처를 넣어 준다.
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

    private SkillCooldowns _cooldowns;
    private Color _ringColor;
    private bool _wasCooling;
    private float _readyFlashEndTime;

    public SkillSlot Slot => _slot;

    /// <summary>지금 보여 주는 스킬 아이콘 (특성 아이콘이 없을 때 대신 쓴다).</summary>
    public Sprite Icon => _icon != null ? _icon.sprite : null;

    private void Awake()
    {
        if (_cooldownRing != null)
        {
            _ringColor = _cooldownRing.color;
            _cooldownRing.enabled = false;
        }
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

        if (_cooldownFill != null)
        {
            _cooldownFill.fillAmount = isCooling ? remaining / duration : 0f;
        }

        RefreshRing(isCooling, isCooling ? 1f - remaining / duration : 1f);

        if (_cooldownText == null)
        {
            return;
        }

        _cooldownText.gameObject.SetActive(isCooling);
        if (isCooling)
        {
            _cooldownText.text = remaining < DecimalThreshold
                ? remaining.ToString("0.0")
                : Mathf.CeilToInt(remaining).ToString();
        }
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
