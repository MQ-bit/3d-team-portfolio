using BoneBreaker;
using UnityEngine;

/// <summary>
/// HUD 스킬 바: 직업 데이터(ClassStatsData)에서 칸마다 아이콘을 넣고, 플레이어의 SkillCooldowns를 각 칸에 연결한다.
/// 쿨타임 출처를 비워 두면 씬에서 SkillCooldowns를 찾는다 (HUD는 프리팹이라 플레이어를 직접 참조할 수 없음).
/// </summary>
public class UI_SkillBar : MonoBehaviour
{
    [SerializeField] private ClassStatsData _classStats;
    [SerializeField] private SkillCooldowns _cooldowns;
    [SerializeField] private UI_SkillSlot[] _slots;

    private void Start()
    {
        if (_cooldowns == null)
        {
            _cooldowns = FindFirstObjectByType<SkillCooldowns>();
        }

        foreach (UI_SkillSlot slot in _slots)
        {
            slot.SetIcon(GetIcon(slot.Slot));
            slot.Bind(_cooldowns);
        }
    }

    private Sprite GetIcon(SkillSlot slot)
    {
        if (_classStats == null)
        {
            return null;
        }

        if (slot == SkillSlot.Passive)
        {
            return _classStats.Passive != null ? _classStats.Passive.Icon : null;
        }

        SkillData skill = _classStats.GetSkill(slot);
        return skill != null ? skill.Icon : null;
    }
}
