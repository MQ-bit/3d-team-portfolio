using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 레벨 기반 스킬북 (ISkillBook). Q·E·R은 SkillRulesData의 레벨에 자동 해금되고, 랭크는 없다(항상 1, 11/13 폐지).
/// 해금 뒤에는 레벨에 따라 피해만 오른다 (DamageMultiplier, PlayerSkill이 시전 때 곱한다).
/// 레벨은 같은 캐릭터의 ILeveling에서 읽고, 없으면(동료) 플레이어의 레벨을 따른다. 어디에도 없으면 1레벨이다.
/// 11/26: 11/23의 뼈 재화(뼈로 스킬 구매)를 되돌려 다시 레벨 규칙만 쓴다.
/// </summary>
public class SkillBook : MonoBehaviour, ISkillBook
{
    [Tooltip("비어 있으면 모든 스킬을 해금하고 피해 성장은 없다")]
    [SerializeField] private SkillRulesData _rules;

    private ILeveling _leveling;
    private int _lastLevel;

    public event Action Changed;

    public int Level
    {
        get
        {
            // PlayerSpawner가 Instantiate 이후에 PlayerLeveling을 붙이므로 나중에 다시 찾는다.
            if (_leveling == null)
            {
                _leveling = GetComponent<ILeveling>();
            }

            if (_leveling != null)
            {
                return _leveling.Level;
            }

            // 동료는 플레이어 레벨을 따른다 (11/13 확정)
            ILeveling player = Party.HasPlayer ? Party.Player.Leveling : null;
            return player != null ? player.Level : 1;
        }
    }

    /// <summary>Q·E·R 피해에 곱하는 레벨 배율.</summary>
    public float DamageMultiplier => _rules != null ? _rules.GetDamageMultiplier(Level) : 1f;

    /// <summary>슬롯이 해금되는 레벨 (UI 표시용). 규칙이 없으면 1.</summary>
    public int GetUnlockLevel(SkillSlot slot) => _rules != null ? _rules.GetUnlockLevel(slot) : 1;

    private void Awake()
    {
        _leveling = GetComponent<ILeveling>();
        _lastLevel = Level;
    }

    // 레벨이 바뀌면 해금이 바뀔 수 있다. 동료는 플레이어의 레벨 이벤트를 구독할 수 없어서(조종 전환으로 바뀐다) 값을 비교한다
    private void Update()
    {
        int level = Level;
        if (level == _lastLevel)
        {
            return;
        }

        _lastLevel = level;
        Changed?.Invoke();
    }

    public bool IsUnlocked(SkillSlot slot)
    {
        if (slot == SkillSlot.None)
        {
            return false;
        }

        return _rules == null || Level >= _rules.GetUnlockLevel(slot);
    }

    public int GetRank(SkillSlot slot)
    {
        return 1;
    }

    /// <summary>Q·E 선택 해금은 폐지됐다 (레벨에 자동 해금).</summary>
    public bool TryLearnFirstSkill(SkillSlot qOrE)
    {
        return false;
    }

    /// <summary>랭크는 폐지됐다.</summary>
    public bool TryRankUp(SkillSlot slot)
    {
        return false;
    }
}
