using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 슬롯별 쿨타임·충전 관리 (ISkillCooldowns). 쿨타임 길이는 SkillData의 "Cooldown" 값에 특성 수정을 적용한 값이다.
/// 충전 수는 "Charges" 값이며 없으면 1이다. 등록하지 않은 슬롯은 무시한다.
/// 같은 오브젝트에 ISkillResource(예: 마법사의 마법 구슬)가 있으면, SkillData에 그 비용 키가 있는 슬롯은 쿨타임 대신 자원으로 막는다:
/// 남은 시간은 비용만큼 모일 때까지의 시간, 충전 수는 지금 쓸 수 있는 횟수, 시전하면 비용을 쓰고, 쿨 감소는 회복을 앞당긴다.
/// </summary>
public class SkillCooldowns : MonoBehaviour, ISkillCooldowns
{
    private const string CooldownKey = "Cooldown";
    private const string ChargesKey = "Charges";

    private sealed class SlotState
    {
        public SkillData Data;
        public float Remaining;
        public int Charges;
        // 지난 프레임에 충전이 가득 차 회복이 멈춰 있었는지 (최대 충전이 늘었을 때 즉시 충전되지 않게)
        public bool WasFull;
        public float ReducedThisCast;
        public readonly Dictionary<string, float> ReducedByKey = new();
        public readonly Dictionary<object, float> RateMultipliers = new();
    }

    private readonly Dictionary<SkillSlot, SlotState> _slots = new();

    private ISkillBook _skillBook;
    private ITraitRunner _traitRunner;
    private ISkillResource _resource;
    private ClassResource _classResource;
    private PlayerMovement _movement;

    public event Action<SkillSlot> CooldownChanged;

    private void Awake()
    {
        _skillBook = GetComponent<ISkillBook>();
        _traitRunner = GetComponent<ITraitRunner>();
        _resource = GetComponent<ISkillResource>();
        _classResource = GetComponent<ClassResource>();
        _movement = GetComponent<PlayerMovement>();
    }

    private void OnEnable()
    {
        DebugManager.Changed += OnDebugSettingsChanged;
        if (_resource != null)
        {
            _resource.Changed += OnResourceChanged;
        }
    }

    private void OnDisable()
    {
        DebugManager.Changed -= OnDebugSettingsChanged;
        if (_resource != null)
        {
            _resource.Changed -= OnResourceChanged;
        }
    }

    private void Update()
    {
        foreach (KeyValuePair<SkillSlot, SlotState> pair in _slots)
        {
            SlotState state = pair.Value;
            if (UsesResource(pair.Key, state, out _, out _))
            {
                continue;
            }

            int maxCharges = GetMaxCharges(pair.Key, state);
            if (state.Charges >= maxCharges)
            {
                // 특성을 바꿔 최대 충전이 줄면 넘치는 충전을 버린다 (켜고 끄며 충전을 쌓지 못하게)
                state.Charges = maxCharges;
                state.Remaining = 0f;
                state.WasFull = true;
                continue;
            }

            // 가득 차 회복이 멈춰 있던 슬롯의 최대 충전이 늘면, 새 충전은 즉시가 아니라 회복 시간을 처음부터 채워 얻는다
            if (state.Remaining <= 0f && state.WasFull)
            {
                state.Remaining = GetDuration(pair.Key, state);
            }

            state.WasFull = false;
            state.Remaining -= Time.deltaTime * GetRate(state);
            if (state.Remaining <= 0f)
            {
                GainCharge(pair.Key, state);
            }
        }
    }

    /// <summary>슬롯에 스킬을 연결하고 충전을 가득 채운다.</summary>
    public void Register(SkillSlot slot, SkillData data)
    {
        if (data == null)
        {
            _slots.Remove(slot);
            return;
        }

        var state = new SlotState { Data = data };
        state.Charges = GetMaxCharges(slot, state);
        _slots[slot] = state;
        CooldownChanged?.Invoke(slot);
    }

    /// <summary>현재 쿨타임 전체 길이 (UI 진행률 계산용).</summary>
    public float GetDuration(SkillSlot slot)
    {
        if (!_slots.TryGetValue(slot, out SlotState state))
        {
            return 0f;
        }

        return UsesResource(slot, state, out int cost, out int manaCost) ? _resource.GetDuration(cost, manaCost) : GetDuration(slot, state);
    }

    public float GetRemaining(SkillSlot slot)
    {
        if (!_slots.TryGetValue(slot, out SlotState state))
        {
            return 0f;
        }

        return UsesResource(slot, state, out int cost, out int manaCost) ? _resource.GetRemaining(cost, manaCost) : Mathf.Max(0f, state.Remaining);
    }

    /// <summary>최대 충전 수 (특성 반영). 자원을 쓰는 칸·등록 안 된 칸은 1. HUD가 충전 수를 보여 줄지 정한다.</summary>
    public int GetMaxCharges(SkillSlot slot)
    {
        if (!_slots.TryGetValue(slot, out SlotState state) || UsesResource(slot, state, out _, out _))
        {
            return 1;
        }

        return GetMaxCharges(slot, state);
    }

    public int GetCharges(SkillSlot slot)
    {
        if (!_slots.TryGetValue(slot, out SlotState state))
        {
            return 0;
        }

        return UsesResource(slot, state, out int cost, out int manaCost) ? _resource.GetUses(cost, manaCost) : state.Charges;
    }

    public string ResourceName => _classResource != null ? _classResource.DisplayName : "마나";

    public bool HasEnoughClassResource(SkillSlot slot)
    {
        return _classResource == null || _classResource.CanAfford(_classResource.GetCost(slot, GetRank(slot)));
    }

    public void GetResourceShortage(SkillSlot slot, out bool lacksMana, out bool lacksOrbs)
    {
        lacksMana = !HasEnoughClassResource(slot);
        lacksOrbs = false;
        if (_slots.TryGetValue(slot, out SlotState state) && UsesResource(slot, state, out int cost, out int manaCost))
        {
            lacksOrbs = _resource.GetUses(cost, 0) == 0;
            lacksMana |= _resource.GetUses(0, manaCost) == 0;
        }
    }

    public bool TrySpendClassResource(SkillSlot slot)
    {
        return _classResource == null || _classResource.TrySpend(_classResource.GetCost(slot, GetRank(slot)));
    }

    public void StartCooldown(SkillSlot slot)
    {
        if (!_slots.TryGetValue(slot, out SlotState state))
        {
            return;
        }

        state.ReducedThisCast = 0f;
        state.ReducedByKey.Clear();
        // 자원(마법 구슬)은 쿨타임이 아니라 스킬을 쓰는 재료라서 쿨타임 적용을 꺼도 항상 쓴다 (구슬 연출도 이 소모에 맞춰 돈다)
        if (UsesResource(slot, state, out int cost, out int manaCost))
        {
            _resource.Spend(cost, manaCost);
            return;
        }

        // 개발 중 DebugManager에서 쿨타임 적용을 끄면 쿨타임과 충전을 소모하지 않는다 (출시 빌드에서는 항상 적용)
        if (!DebugManager.ApplyCooldown)
        {
            return;
        }

        if (state.Charges > 0)
        {
            state.Charges--;
        }

        // 다른 충전이 이미 회복 중이면 그 진행을 유지한다
        if (state.Remaining <= 0f && state.Charges < GetMaxCharges(slot, state))
        {
            state.Remaining = GetDuration(slot, state);
        }

        state.ReducedThisCast = 0f;
        state.ReducedByKey.Clear();
        CooldownChanged?.Invoke(slot);
    }

    public float Reduce(SkillSlot slot, float seconds, string capKey = null, float capPerCast = 0f)
    {
        if (!_slots.TryGetValue(slot, out SlotState state) || seconds <= 0f)
        {
            return 0f;
        }

        bool usesResource = UsesResource(slot, state, out int cost, out int manaCost);
        float remaining = usesResource ? _resource.GetRemaining(cost, manaCost) : state.Remaining;
        if (remaining <= 0f)
        {
            return 0f;
        }

        float amount = Mathf.Min(seconds, remaining);

        float slotCap = state.Data.MaxReductionPerCast;
        if (slotCap > 0f)
        {
            amount = Mathf.Min(amount, slotCap - state.ReducedThisCast);
        }

        float keyReduced = 0f;
        if (capKey != null && capPerCast > 0f)
        {
            state.ReducedByKey.TryGetValue(capKey, out keyReduced);
            amount = Mathf.Min(amount, capPerCast - keyReduced);
        }

        if (amount <= 0f)
        {
            return 0f;
        }

        // 자원 슬롯은 구슬 회복을 앞당긴다 (예: 여세의 R 쿨 감소가 구슬 회복으로 이어진다)
        if (usesResource)
        {
            amount = _resource.Advance(amount);
            state.ReducedThisCast += amount;
            if (capKey != null)
            {
                state.ReducedByKey[capKey] = keyReduced + amount;
            }

            return amount;
        }

        state.Remaining -= amount;
        state.ReducedThisCast += amount;
        if (capKey != null)
        {
            state.ReducedByKey[capKey] = keyReduced + amount;
        }

        if (state.Remaining <= 0f)
        {
            GainCharge(slot, state);
        }
        else
        {
            CooldownChanged?.Invoke(slot);
        }

        return amount;
    }

    public void ResetCooldown(SkillSlot slot)
    {
        if (!_slots.TryGetValue(slot, out SlotState state))
        {
            return;
        }

        if (UsesResource(slot, state, out _, out _))
        {
            _resource.Refill();
            return;
        }

        state.Charges = GetMaxCharges(slot, state);
        state.Remaining = 0f;
        CooldownChanged?.Invoke(slot);
    }

    public void SetRateMultiplier(SkillSlot slot, object source, float multiplier)
    {
        if (!_slots.TryGetValue(slot, out SlotState state) || source == null)
        {
            return;
        }

        if (Mathf.Approximately(multiplier, 1f))
        {
            state.RateMultipliers.Remove(source);
        }
        else
        {
            state.RateMultipliers[source] = multiplier;
        }
    }

    // 쿨타임 적용을 끈 순간 돌고 있던 쿨타임이 남아 스킬이 막히지 않게 모두 채운다
    private void OnDebugSettingsChanged()
    {
        if (DebugManager.ApplyCooldown)
        {
            return;
        }

        foreach (KeyValuePair<SkillSlot, SlotState> pair in _slots)
        {
            // 자원 슬롯은 쿨타임이 아니라서 채우지 않는다
            if (!UsesResource(pair.Key, pair.Value, out _, out _))
            {
                ResetCooldown(pair.Key);
            }
        }
    }

    // 비용 키가 있는 슬롯은 자원으로 막는다. 비용에도 특성 수정이 적용된다
    public int AvailableOrbCount => _resource is MageOrbMana mage ? mage.Count : 0;

    public int GetOrbCost(SkillSlot slot)
    {
        return _slots.TryGetValue(slot, out SlotState state) && UsesResource(slot, state, out int cost, out _) ? cost : 0;
    }

    internal float GetResourceCost(SkillSlot slot)
    {
        if (_slots.TryGetValue(slot, out SlotState state) && UsesResource(slot, state, out _, out int manaCost))
        {
            return manaCost;
        }

        return _classResource != null ? _classResource.GetCost(slot, GetRank(slot)) : 0f;
    }

    public bool UsesResource(SkillSlot slot)
    {
        return _slots.TryGetValue(slot, out SlotState state) && UsesResource(slot, state, out _, out _);
    }

    private bool UsesResource(SkillSlot slot, SlotState state, out int cost, out int manaCost)
    {
        cost = 0;
        manaCost = 0;
        if (_resource == null || state.Data == null || !state.Data.Has(_resource.CostKey))
        {
            return false;
        }

        int rank = GetRank(slot);
        StatSnapshot stats = GetStats();
        float baseValue = state.Data.Get(_resource.CostKey, rank);
        cost = Mathf.Max(0, Mathf.RoundToInt(stats.Resolve(slot, _resource.CostKey, baseValue)));
        float baseMana = state.Data.Get(SkillKeys.ManaCost, rank);
        manaCost = Mathf.Max(0, Mathf.RoundToInt(stats.Resolve(slot, SkillKeys.ManaCost, baseMana)));
        return true;
    }

    private void OnResourceChanged()
    {
        foreach (KeyValuePair<SkillSlot, SlotState> pair in _slots)
        {
            if (UsesResource(pair.Key, pair.Value, out _, out _))
            {
                CooldownChanged?.Invoke(pair.Key);
            }
        }
    }

    private void GainCharge(SkillSlot slot, SlotState state)
    {
        state.Charges++;
        state.Remaining = state.Charges < GetMaxCharges(slot, state) ? GetDuration(slot, state) : 0f;
        CooldownChanged?.Invoke(slot);
    }

    private float GetDuration(SkillSlot slot, SlotState state)
    {
        float baseValue = state.Data.Get(CooldownKey, GetRank(slot));
        float duration = Mathf.Max(0f, GetStats().Resolve(slot, CooldownKey, baseValue));
        if (HeroUpgrades.Current != null && _movement != null && _movement.ClassStats != null
            && _resource is not MageOrbMana && IsProgressionSlot(slot))
        {
            duration *= 1f - HeroUpgrades.Current.Bonus(_movement.ClassStats.ClassType, HeroUpgrade.SkillRecovery);
        }

        return duration;
    }

    // 능력치 강화(스킬 대기 단축)가 걸리는 칸: Q·E·R
    private static readonly SkillSlot[] ProgressionSlots = { SkillSlot.Q, SkillSlot.E, SkillSlot.R };

    private static bool IsProgressionSlot(SkillSlot slot) => slot == SkillSlot.Q || slot == SkillSlot.E || slot == SkillSlot.R;

    internal void ScaleRunningSkillCooldowns(float factor)
    {
        if (_resource is MageOrbMana)
        {
            return;
        }

        foreach (SkillSlot slot in ProgressionSlots)
        {
            if (_slots.TryGetValue(slot, out SlotState state) && state.Remaining > 0f
                && !UsesResource(slot, state, out _, out _))
            {
                state.Remaining *= factor;
                CooldownChanged?.Invoke(slot);
            }
        }
    }

    private int GetMaxCharges(SkillSlot slot, SlotState state)
    {
        float baseValue = state.Data.Get(ChargesKey, GetRank(slot), 1f);
        return Mathf.Max(1, Mathf.RoundToInt(GetStats().Resolve(slot, ChargesKey, baseValue)));
    }

    private static float GetRate(SlotState state)
    {
        float rate = 1f;
        foreach (float multiplier in state.RateMultipliers.Values)
        {
            rate *= multiplier;
        }

        return rate;
    }

    private int GetRank(SkillSlot slot)
    {
        return _skillBook != null ? _skillBook.GetRank(slot) : 1;
    }

    private StatSnapshot GetStats()
    {
        return _traitRunner != null ? _traitRunner.Stats : StatSnapshot.Empty;
    }
}
