using BoneBreaker;
using UnityEngine;

/// <summary>
/// Q·E·R의 해금 레벨과 레벨당 스킬 피해 성장 (직업별 기획서 6장, 11/13 랭크 폐지 이후 규칙).
/// shortcut: 공용 LevelTableData에는 아직 예전 랭크·스킬 포인트 규칙만 있어서 스킬 쪽에 따로 둔다.
/// LevelTableData에 같은 항목이 생기면 이 에셋을 지우고 그쪽을 읽는다.
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Skill Rules", fileName = "SkillRules")]
public class SkillRulesData : ScriptableObject
{
    [Tooltip("Q가 자동 해금되는 레벨 (가안)")]
    [SerializeField, Min(1)] private int _qUnlockLevel = 1;
    [Tooltip("E가 자동 해금되는 레벨 (가안)")]
    [SerializeField, Min(1)] private int _eUnlockLevel = 1;
    [Tooltip("R이 자동 해금되는 레벨")]
    [SerializeField, Min(1)] private int _rUnlockLevel = 1;
    [Tooltip("레벨당 Q·E·R 피해 증가 (Lv. 1 기준, 가안)")]
    [SerializeField, Min(0f)] private float _skillDamagePerLevel;

    /// <summary>슬롯이 해금되는 레벨. Q·E·R이 아니면 1 (처음부터 쓴다).</summary>
    public int GetUnlockLevel(SkillSlot slot)
    {
        return slot switch
        {
            SkillSlot.Q => _qUnlockLevel,
            SkillSlot.E => _eUnlockLevel,
            SkillSlot.R => _rUnlockLevel,
            _ => 1
        };
    }

    /// <summary>Q·E·R 피해에 곱하는 배율: 1 + 성장률 × (레벨 − 1).</summary>
    public float GetDamageMultiplier(int level)
    {
        return 1f + _skillDamagePerLevel * (Mathf.Max(level, 1) - 1);
    }
}
