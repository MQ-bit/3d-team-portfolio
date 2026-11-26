using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 특성 구매 규칙 (ITraitBook). 효과는 ITraitRunner가 적용한다.
/// 11/23 특성 개편: 칸(스킬 슬롯)마다 특성은 하나만 켜진다.
/// - 그 칸의 스킬이 해금돼 있으면, 칸의 특성 중 하나를 골라 산다. 가격은 칸마다 한 번이다.
/// - 산 칸은 그 칸의 다른 특성으로 언제든 무료로 바꾼다 (TrySelect). 예전의 기본 → 추가 → 궁극기 단계(Tier)는 쓰지 않는다.
/// 가격은 같은 캐릭터의 ILeveling에서 낸다 (레벨업 특성 포인트, 11/26 뼈 재화에서 되돌림). ILeveling이 없으면 살 수 없다.
/// </summary>
public class TraitBook : MonoBehaviour, ITraitBook
{
    private const int NoChoice = -1;

    // shortcut: 직업 특성 목록은 ClassStatsData.Traits에 두는 것이 맞지만 그 에셋은 다른 담당이라 여기서 받는다.
    // ClassStatsData에 목록이 채워지면 이 칸을 지우고 그쪽을 읽는다.
    [Tooltip("이 캐릭터가 배울 수 있는 특성 전부")]
    [SerializeField] private TraitData[] _traits;

    // 칸마다 지금 켜진 특성. 들어 있으면 그 칸은 산 것이다
    private readonly Dictionary<SkillSlot, TraitData> _active = new();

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

    // 합류한 파티원은 파티 공용 레벨(조종 중인 쪽이 들고 있는 ILeveling)의 특성 포인트를 쓴다 (11/26 뼈 지갑 → 경험치).
    // 파티 밖(시험 씬 등)이면 자기 몸의 ILeveling. PlayerSpawner가 만든 뒤에 붙이므로 처음 쓸 때 찾는다
    private ILeveling Leveling
    {
        get
        {
            if (Party.TryGetMember(gameObject, out _) && Party.HasPlayer && Party.Player.Leveling != null)
            {
                return Party.Player.Leveling;
            }

            if (_leveling == null)
            {
                _leveling = GetComponent<ILeveling>();
            }

            return _leveling;
        }
    }

    /// <summary>이 칸의 특성을 이미 샀는지.</summary>
    public bool IsOwned(SkillSlot slot) => _active.ContainsKey(slot);

    public bool CanLearn(TraitData trait)
    {
        if (trait == null || !Contains(trait) || IsOwned(trait.Slot))
        {
            return false;
        }

        if (_skillBook != null && !_skillBook.IsUnlocked(trait.Slot))
        {
            return false;
        }

        return Leveling != null && Leveling.TraitPoints >= PriceOf(trait);
    }

    /// <summary>그 칸 특성의 가격 (칸마다 한 번). 특성 포인트(TraitData.Cost).</summary>
    public int PriceOf(TraitData trait)
    {
        if (trait == null)
        {
            return 0;
        }

        return trait.Cost;
    }

    public bool TryLearn(TraitData trait)
    {
        if (!CanLearn(trait) || !Leveling.TrySpendTraitPoints(PriceOf(trait)))
        {
            return false;
        }

        _active[trait.Slot] = trait;
        _runner?.Activate(trait);
        Changed?.Invoke();
        return true;
    }

    /// <summary>값을 내지 않고 받을 수 있는지 (임시 증강, 11/26): 이 몸의 특성이고, 그 칸을 아직 안 골랐고, 스킬이 열려 있다.</summary>
    public bool CanGrant(TraitData trait)
    {
        return trait != null && Contains(trait) && !IsOwned(trait.Slot) && (_skillBook == null || _skillBook.IsUnlocked(trait.Slot));
    }

    /// <summary>값을 내지 않고 배운다 (레벨업 증강). 받을 수 없으면 false.</summary>
    public bool TryGrant(TraitData trait)
    {
        if (!CanGrant(trait))
        {
            return false;
        }

        _active[trait.Slot] = trait;
        _runner?.Activate(trait);
        Changed?.Invoke();
        return true;
    }

    /// <summary>산 칸의 특성은 모두 고를 수 있으므로 배운 것으로 본다.</summary>
    public bool IsLearned(TraitData trait)
    {
        return trait != null && Contains(trait) && IsOwned(trait.Slot);
    }

    public bool IsActive(TraitData trait)
    {
        return trait != null && _active.TryGetValue(trait.Slot, out TraitData active) && active == trait;
    }

    /// <summary>켜진 특성의 ChoiceIndex. 아직 안 샀으면 -1.</summary>
    public int GetActiveChoice(SkillSlot slot)
    {
        return _active.TryGetValue(slot, out TraitData active) ? active.ChoiceIndex : NoChoice;
    }

    /// <summary>산 칸은 언제든 무료로 바꿀 수 있다. 이미 시작한 시전은 시전 때의 특성을 끝까지 쓴다 (SkillCastContext).</summary>
    public bool CanChangeChoice(SkillSlot slot)
    {
        return IsOwned(slot);
    }

    /// <summary>산 칸에서 켜진 특성을 trait로 바꾼다 (무료).</summary>
    public bool TrySelect(TraitData trait)
    {
        if (trait == null || !Contains(trait) || !_active.TryGetValue(trait.Slot, out TraitData current) || current == trait)
        {
            return false;
        }

        _runner?.Deactivate(current);
        _active[trait.Slot] = trait;
        _runner?.Activate(trait);
        Changed?.Invoke();
        return true;
    }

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
