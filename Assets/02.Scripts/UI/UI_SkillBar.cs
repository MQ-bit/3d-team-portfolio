using BoneBreaker;
using UnityEngine;

/// <summary>
/// HUD 스킬 바: 조작 중인 캐릭터의 직업 데이터(ClassStatsData)에서 칸마다 아이콘을 넣고, 그 캐릭터의 SkillCooldowns를 각 칸에 연결한다.
/// Tab으로 조작 캐릭터가 바뀌면 아이콘과 쿨타임 출처도 그 캐릭터로 바뀐다.
/// 조작 중인 캐릭터를 못 찾으면 _classStats와 조작 중인 PlayerSkill의 SkillCooldowns를 쓴다 (HUD는 프리팹이라 플레이어를 직접 참조할 수 없음).
/// </summary>
public class UI_SkillBar : MonoBehaviour
{
    // 조작 캐릭터를 다시 확인하는 간격
    private const float SearchInterval = 0.25f;

    [Tooltip("조작 중인 캐릭터를 못 찾을 때 보여 줄 직업")]
    [SerializeField] private ClassStatsData _classStats;
    [Tooltip("직업별 데이터. 조작 중인 캐릭터의 직업과 같은 것으로 아이콘을 바꾼다.")]
    [SerializeField] private ClassStatsData[] _classes;
    [SerializeField] private SkillCooldowns _cooldowns;
    [SerializeField] private UI_SkillSlot[] _slots;

    private GameObject _current;
    private float _nextSearchTime;

    private void Start()
    {
        if (_cooldowns == null)
        {
            var controlled = PlayerSkill.FindControlled();
            _cooldowns = controlled != null ? controlled.Cooldowns : null;
        }

        Show(_classStats, _cooldowns);
        FollowControlled();
    }

    private void Update()
    {
        FollowControlled();
    }

    // 조작 캐릭터가 바뀌었으면 그 캐릭터의 아이콘과 쿨타임으로 바꾼다.
    // 조작 캐릭터는 Party의 플레이어다 (조종 전환은 PartyControl이 Party의 플레이어 표시를 옮긴다). Party에는 이벤트가 없어서 주기적으로 다시 읽는다.
    private void FollowControlled()
    {
        if (Time.unscaledTime < _nextSearchTime)
        {
            return;
        }

        _nextSearchTime = Time.unscaledTime + SearchInterval;
        if (Party.HasPlayer && Party.Player.Object != null)
        {
            PartyMember player = Party.Player;
            if (player.Object != _current)
            {
                _current = player.Object;
                Show(FindClass(player.Class), player.Object.GetComponent<SkillCooldowns>());
            }

            return;
        }

        // Party에 플레이어가 아직 없으면(등록 전) 키 입력을 읽는 PlayerSkill을 대신 쓴다
        var controlled = PlayerSkill.FindControlled();
        if (controlled != null && controlled.gameObject != _current)
        {
            _current = controlled.gameObject;
            Show(FindClass(controlled.ClassType), controlled.Cooldowns);
        }
    }

    private void Show(ClassStatsData classStats, SkillCooldowns cooldowns)
    {
        foreach (UI_SkillSlot slot in _slots)
        {
            slot.SetIcon(GetIcon(classStats, slot.Slot));
            slot.SetSkillName(GetName(classStats, slot.Slot));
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

    private static string GetName(ClassStatsData classStats, SkillSlot slot)
    {
        if (classStats == null)
        {
            return null;
        }

        if (slot == SkillSlot.Passive)
        {
            return classStats.Passive != null ? classStats.Passive.DisplayName : null;
        }

        SkillData skill = classStats.GetSkill(slot);
        return skill != null ? skill.DisplayName : null;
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
