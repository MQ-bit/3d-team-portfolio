using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD 스킬 칸 하나: 아이콘, 쿨타임 오버레이(위에서부터 시계 반대 방향으로 줄어듦), 남은 초.
/// UI_SkillBar가 아이콘과 쿨타임 출처를 넣어 준다.
/// </summary>
public class UI_SkillSlot : MonoBehaviour
{
    // 남은 시간이 이보다 짧으면 소수점 한 자리로 표시한다
    private const float DecimalThreshold = 1f;

    [SerializeField] private SkillSlot _slot;
    [SerializeField] private Image _icon;
    [SerializeField] private Image _cooldownFill;
    [SerializeField] private Text _cooldownText;
    [Tooltip("패시브처럼 꺼진 상태를 어둡게 덮는 오브젝트 (없으면 비워 둠)")]
    [SerializeField] private GameObject _inactiveOverlay;

    private SkillCooldowns _cooldowns;

    public SkillSlot Slot => _slot;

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
}
