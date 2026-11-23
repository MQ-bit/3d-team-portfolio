using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 특성 구매 규칙 (ITraitBook, 직업별 기획서 5장). 효과는 ITraitRunner가 적용한다.
/// - 기본 특성: 그 스킬이 해금돼 있으면 배운다.
/// - 추가 특성: 같은 스킬의 기본 특성을 배운 뒤에 배운다.
/// - Q·E 추가 특성(ChoiceIndex 0/1): 한 번 사면 두 선택지가 모두 열리고, 산 쪽이 적용된다. 이후 TrySelectChoice로 무료로 바꾼다.
/// - 궁극기 특성: R이 해금된 뒤 원하는 순서로 배운다.
/// 포인트는 같은 캐릭터의 ILeveling에서 쓴다. ILeveling이 없으면 포인트가 없어 배울 수 없다.
/// </summary>
public class TraitBook : MonoBehaviour, ITraitBook
{
    private const int NoChoice = -1;

    // shortcut: 직업 특성 목록은 ClassStatsData.Traits에 두는 것이 맞지만 그 에셋은 다른 담당이라 여기서 받는다.
    // ClassStatsData에 목록이 채워지면 이 칸을 지우고 그쪽을 읽는다.
    [Tooltip("이 캐릭터가 배울 수 있는 특성 전부")]
    [SerializeField] private TraitData[] _traits;

    private readonly HashSet<TraitData> _learned = new();
    private readonly Dictionary<SkillSlot, int> _choices = new();

    private ITraitRunner _runner;
    private ISkillBook _skillBook;
    private ILeveling _leveling;

    public event Action Changed;

    public IReadOnlyList<TraitData> Traits => _traits ?? Array.Empty<TraitData>();

    private void Awake()
    {
        _runner = GetComponent<ITraitRunner>();
        _skillBook = GetComponent<ISkillBook>();
    }

    // PlayerSpawner가 만든 뒤에 PlayerLeveling을 붙이므로 Awake에서 찾으면 놓친다. 처음 쓸 때 찾는다
    private ILeveling Leveling
    {
        get
        {
            if (_leveling == null)
            {
                _leveling = GetComponent<ILeveling>();
            }

            return _leveling;
        }
    }

    public bool CanLearn(TraitData trait)
    {
        if (trait == null || !Contains(trait) || IsLearned(trait))
        {
            return false;
        }

        if (_skillBook != null && !_skillBook.IsUnlocked(trait.Slot))
        {
            return false;
        }

        if (trait.Tier == TraitTier.Extra && !HasLearnedBasic(trait.Slot))
        {
            return false;
        }

        return Leveling != null && Leveling.TraitPoints >= PriceOf(trait);
    }

    /// <summary>특성 가격. 뼈 지갑이면 뼈(BoneEconomyData, 11/23 성장 개편), 예전 레벨이면 포인트(TraitData.Cost).</summary>
    public int PriceOf(TraitData trait)
    {
        if (trait == null)
        {
            return 0;
        }

        return Leveling is BoneWallet wallet ? wallet.GetTraitCost(trait.Tier) : trait.Cost;
    }

    public bool TryLearn(TraitData trait)
    {
        if (!CanLearn(trait) || !Leveling.TrySpendTraitPoints(PriceOf(trait)))
        {
            return false;
        }

        if (IsChoice(trait))
        {
            _choices[trait.Slot] = trait.ChoiceIndex;
        }
        else
        {
            _learned.Add(trait);
        }

        _runner?.Activate(trait);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Q·E 추가 특성은 한쪽을 사면 두 선택지 모두 배운 것으로 본다.</summary>
    public bool IsLearned(TraitData trait)
    {
        if (trait == null)
        {
            return false;
        }

        return IsChoice(trait) ? _choices.ContainsKey(trait.Slot) : _learned.Contains(trait);
    }

    public bool IsActive(TraitData trait)
    {
        if (trait == null)
        {
            return false;
        }

        return IsChoice(trait)
            ? _choices.TryGetValue(trait.Slot, out int choice) && choice == trait.ChoiceIndex
            : _learned.Contains(trait);
    }

    public int GetActiveChoice(SkillSlot slot)
    {
        return _choices.TryGetValue(slot, out int choice) ? choice : NoChoice;
    }

    /// <summary>
    /// 선택지를 산 뒤에는 언제든 바꿀 수 있다 (11/11 확정: 스킬 트리 화면에서 무료로, 여는 동안 게임 정지).
    /// 이미 시작한 시전은 시전 때의 선택지를 끝까지 쓴다 (SkillCastContext가 시전 순간의 특성을 고정한다).
    /// </summary>
    public bool CanChangeChoice(SkillSlot slot)
    {
        return _choices.ContainsKey(slot);
    }

    public bool TrySelectChoice(SkillSlot slot, int choice)
    {
        if (!_choices.TryGetValue(slot, out int current) || current == choice)
        {
            return false;
        }

        TraitData next = FindChoice(slot, choice);
        if (next == null)
        {
            return false;
        }

        _runner?.Deactivate(FindChoice(slot, current));
        _choices[slot] = choice;
        _runner?.Activate(next);
        Changed?.Invoke();
        return true;
    }

    // Q·E 추가 특성의 선택지인지
    private static bool IsChoice(TraitData trait)
    {
        return trait.Tier == TraitTier.Extra && trait.ChoiceIndex >= 0;
    }

    private bool Contains(TraitData trait)
    {
        return _traits != null && Array.IndexOf(_traits, trait) >= 0;
    }

    // 이 슬롯의 기본 특성을 배웠는지. 기본 특성이 없는 슬롯은 조건 없이 통과한다
    private bool HasLearnedBasic(SkillSlot slot)
    {
        bool hasBasic = false;
        foreach (TraitData trait in Traits)
        {
            if (trait == null || trait.Slot != slot || trait.Tier != TraitTier.Basic)
            {
                continue;
            }

            hasBasic = true;
            if (_learned.Contains(trait))
            {
                return true;
            }
        }

        return !hasBasic;
    }

    private TraitData FindChoice(SkillSlot slot, int choice)
    {
        foreach (TraitData trait in Traits)
        {
            if (trait != null && trait.Slot == slot && IsChoice(trait) && trait.ChoiceIndex == choice)
            {
                return trait;
            }
        }

        return null;
    }
}
