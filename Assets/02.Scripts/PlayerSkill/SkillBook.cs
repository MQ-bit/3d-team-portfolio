using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 레벨 기반 스킬북 (ISkillBook). Q·E·R은 SkillRulesData의 레벨에 자동 해금된다.
/// 11/26: 레벨에 따른 스킬 피해 자동 성장은 뺐다. 11/27: 해금된 Q·E·R은 레벨업 보상으로 스킬마다 랭크를 올려(TryRankUp, 1부터 한 단계씩,
/// 상한 없음) 그 스킬의 피해만 키운다 (GetDamageMultiplier). 랭크는 이 캐릭터 몸에 저장한다.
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

    // 슬롯마다 지금 랭크 (없으면 1). Q·E·R만 오른다
    private readonly Dictionary<SkillSlot, int> _ranks = new();

    /// <summary>그 스킬 피해에 곱하는 랭크(스킬 레벨) 배율. 규칙이 없으면 1.</summary>
    public float GetDamageMultiplier(SkillSlot slot) => GetDamageMultiplier(slot, GetRank(slot));

    /// <summary>그 랭크일 때의 피해 배율 (보상 카드가 올리기 전후를 보여 줄 때 쓴다).</summary>
    public float GetDamageMultiplier(SkillSlot slot, int rank) => _rules != null && IsRankSlot(slot) ? _rules.GetRankDamageMultiplier(rank) : 1f;

    /// <summary>랭크를 올릴 수 있는 스킬인지: 해금된 Q·E·R (랭크 상한은 없다).</summary>
    public bool CanRankUp(SkillSlot slot) => IsRankSlot(slot) && IsUnlocked(slot);

    private static bool IsRankSlot(SkillSlot slot) => slot == SkillSlot.Q || slot == SkillSlot.E || slot == SkillSlot.R;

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
        return _ranks.TryGetValue(slot, out int rank) ? rank : 1;
    }

    /// <summary>Q·E 선택 해금은 폐지됐다 (레벨에 자동 해금).</summary>
    public bool TryLearnFirstSkill(SkillSlot qOrE)
    {
        return false;
    }

    /// <summary>해금된 Q·E·R의 랭크를 한 단계 올린다. 해금 전이거나 최대 랭크면 올리지 않고 false (이전 단계를 건너뛰지 못한다).</summary>
    public bool TryRankUp(SkillSlot slot)
    {
        if (!CanRankUp(slot))
        {
            return false;
        }

        int rank = GetRank(slot) + 1;
        _ranks[slot] = rank;
        GameEvents.RaiseSkillRankChanged(slot, rank);
        Changed?.Invoke();
        return true;
    }
}
