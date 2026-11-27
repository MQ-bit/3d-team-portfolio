using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 특성 구매 규칙 (ITraitBook). 효과는 ITraitRunner가 적용한다.
/// 11/27: 특성 포인트는 쓰지 않는다. 레벨업 카드에서 무료로 고르고, 같은 스킬의 특성 사이에 순서·우선순위는 없다.
/// 11/27: 특성마다 따로 배우고 배운 특성은 모두 켜진다 (한 칸에 여러 개 가능, ITraitRunner가 칸별 목록으로 적용한다).
/// 스킬이 해금된 칸의 아직 안 배운 특성만 배울 수 있다. 예전의 "칸마다 하나·무료 교체" 규칙은 쓰지 않는다.
/// </summary>
public class TraitBook : MonoBehaviour, ITraitBook
{
    private const int NoChoice = -1;

    // shortcut: 직업 특성 목록은 ClassStatsData.Traits에 두는 것이 맞지만 그 에셋은 다른 담당이라 여기서 받는다.
    // ClassStatsData에 목록이 채워지면 이 칸을 지우고 그쪽을 읽는다.
    [Tooltip("이 캐릭터가 배울 수 있는 특성 전부")]
    [SerializeField] private TraitData[] _traits;

    // 배운(= 켜진) 특성 전부
    private readonly HashSet<TraitData> _learned = new();

    private ITraitRunner _runner;
    private ISkillBook _skillBook;

    public event Action Changed;

    public IReadOnlyList<TraitData> Traits => _traits ?? Array.Empty<TraitData>();

    private void Awake()
    {
        _runner = GetComponent<ITraitRunner>();
        _skillBook = GetComponent<ISkillBook>();
    }

    /// <summary>이 칸의 특성을 하나라도 배웠는지.</summary>
    public bool IsOwned(SkillSlot slot)
    {
        foreach (TraitData trait in _learned)
        {
            if (trait.Slot == slot)
            {
                return true;
            }
        }

        return false;
    }

    public bool CanLearn(TraitData trait)
    {
        if (trait == null || !Contains(trait) || _learned.Contains(trait))
        {
            return false;
        }

        if (_skillBook != null && !_skillBook.IsUnlocked(trait.Slot))
        {
            return false;
        }

        return true;
    }

    /// <summary>특성 포인트는 더 쓰지 않는다 (11/27). UI_TraitBar 호환용으로 항상 0을 돌려준다.</summary>
    public int PriceOf(TraitData trait) => 0;

    public bool TryLearn(TraitData trait)
    {
        if (!CanLearn(trait))
        {
            return false;
        }

        _learned.Add(trait);
        _runner?.Activate(trait);
        Changed?.Invoke();
        return true;
    }

    /// <summary>배운 특성은 늘 켜져 있으므로 배움 = 켜짐이다.</summary>
    public bool IsLearned(TraitData trait) => trait != null && _learned.Contains(trait);

    public bool IsActive(TraitData trait) => IsLearned(trait);

    /// <summary>그 칸에서 배운 특성 중 하나의 ChoiceIndex (예전 호환). 아직 없으면 -1.</summary>
    public int GetActiveChoice(SkillSlot slot)
    {
        foreach (TraitData trait in _learned)
        {
            if (trait.Slot == slot)
            {
                return trait.ChoiceIndex;
            }
        }

        return NoChoice;
    }

    /// <summary>배운 특성은 모두 켜져 있어 바꿀 것이 없다.</summary>
    public bool CanChangeChoice(SkillSlot slot) => false;

    /// <summary>예전 "칸 안에서 바꾸기" 호출은 이제 그 특성을 배우는 것과 같다.</summary>
    public bool TrySelect(TraitData trait) => TryLearn(trait);

    /// <summary>ChoiceIndex로 고르는 예전 방식. 같은 칸에서 ChoiceIndex가 같은 특성을 켠다.</summary>
    public bool TrySelectChoice(SkillSlot slot, int choice)
    {
        foreach (TraitData trait in Traits)
        {
            if (trait != null && trait.Slot == slot && trait.ChoiceIndex == choice)
            {
                return TrySelect(trait);
            }
        }

        return false;
    }

    private bool Contains(TraitData trait)
    {
        return _traits != null && Array.IndexOf(_traits, trait) >= 0;
    }
}
