using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 레벨 기반 스킬북 (ISkillBook). Q·E·R은 SkillRulesData의 레벨에 자동 해금되고, 랭크는 없다(항상 1, 11/13 폐지).
/// 해금 뒤에는 레벨에 따라 피해만 오른다 (DamageMultiplier, PlayerSkill이 시전 때 곱한다).
/// 레벨은 같은 캐릭터의 ILeveling에서 읽고, 없으면(동료) 플레이어의 레벨을 따른다. 어디에도 없으면 1레벨이다.
/// 11/23 성장 개편: 판에 뼈 지갑(BoneWallet.Current)이 있으면 레벨 대신 지갑에서 뼈로 산 스킬만 열리고, 피해 성장은 없다(1배).
/// 동료도 같은 지갑을 보므로 플레이어가 연 스킬을 함께 쓴다. 지갑이 없는 시험 씬은 예전 레벨 규칙대로 돈다.
/// </summary>
public class SkillBook : MonoBehaviour, ISkillBook
{
    [Tooltip("비어 있으면 모든 스킬을 해금하고 피해 성장은 없다")]
    [SerializeField] private SkillRulesData _rules;

    private ILeveling _leveling;
    private int _lastLevel;
    private int _lastUnlockVersion;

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
    public float DamageMultiplier => BoneWallet.Current != null ? 1f : _rules != null ? _rules.GetDamageMultiplier(Level) : 1f;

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
        int unlockVersion = BoneWallet.Current != null ? BoneWallet.Current.UnlockVersion : 0;
        if (level == _lastLevel && unlockVersion == _lastUnlockVersion)
        {
            return;
        }

        _lastLevel = level;
        _lastUnlockVersion = unlockVersion;
        Changed?.Invoke();
    }

    public bool IsUnlocked(SkillSlot slot)
    {
        if (slot == SkillSlot.None)
        {
            return false;
        }

        if (BoneWallet.Current != null)
        {
            return BoneWallet.Current.IsUnlocked(slot);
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
