using BoneBreaker;
using UnityEngine;

/// <summary>
/// HUD 스킬 바: 조작 중인 캐릭터의 직업 데이터(ClassStatsData)에서 칸마다 아이콘을 넣고, 그 캐릭터의 SkillCooldowns를 각 칸에 연결한다.
/// Tab으로 조작 캐릭터가 바뀌면 아이콘과 쿨타임 출처도 그 캐릭터로 바뀐다.
/// 조작 중인 캐릭터를 못 찾으면 _classStats와 씬의 첫 SkillCooldowns를 쓴다 (HUD는 프리팹이라 플레이어를 직접 참조할 수 없음).
/// </summary>
public class UI_SkillBar : MonoBehaviour
{
    // 조작 캐릭터를 못 찾았을 때 다시 찾는 간격
    private const float SearchInterval = 0.25f;

    [Tooltip("조작 중인 캐릭터를 못 찾을 때 보여 줄 직업")]
    [SerializeField] private ClassStatsData _classStats;
    [Tooltip("직업별 데이터. 조작 중인 캐릭터의 직업과 같은 것으로 아이콘을 바꾼다.")]
    [SerializeField] private ClassStatsData[] _classes;
    [SerializeField] private SkillCooldowns _cooldowns;
    [SerializeField] private UI_SkillSlot[] _slots;

    private PlayerSkill _current;
    private float _nextSearchTime;

    private void Start()
    {
        if (_cooldowns == null)
        {
            _cooldowns = FindFirstObjectByType<SkillCooldowns>();
        }

        Show(_classStats, _cooldowns);
        FollowControlled();
    }

    private void Update()
    {
        FollowControlled();
    }

    // 조작 캐릭터가 바뀌었으면 그 캐릭터의 아이콘과 쿨타임으로 바꾼다
    private void FollowControlled()
    {
        if ((_current != null && _current.IsControlled) || Time.unscaledTime < _nextSearchTime)
        {
            return;
        }

        var controlled = PlayerSkill.FindControlled();
        if (controlled == null)
        {
            _nextSearchTime = Time.unscaledTime + SearchInterval;
            return;
        }

        _current = controlled;
        Show(FindClass(controlled.ClassType), controlled.Cooldowns);
    }

    private void Show(ClassStatsData classStats, SkillCooldowns cooldowns)
    {
        foreach (UI_SkillSlot slot in _slots)
        {
            slot.SetIcon(GetIcon(classStats, slot.Slot));
            slot.Bind(cooldowns);
        }
    }

    private ClassStatsData FindClass(ClassType classType)
    {
        if (_classes != null)
        {
            foreach (ClassStatsData classStats in _classes)
            {
                if (classStats != null && classStats.ClassType == classType)
                {
                    return classStats;
                }
            }
        }

        return _classStats;
    }

    private static Sprite GetIcon(ClassStatsData classStats, SkillSlot slot)
    {
        if (classStats == null)
        {
            return null;
        }

        if (slot == SkillSlot.Passive)
        {
            return classStats.Passive != null ? classStats.Passive.Icon : null;
        }

        SkillData skill = classStats.GetSkill(slot);
        return skill != null ? skill.Icon : null;
    }
}
