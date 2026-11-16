using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 슬롯별 쿨타임·충전 관리 (ISkillCooldowns). 쿨타임 길이는 SkillData의 "Cooldown" 값에 특성 수정을 적용한 값이다.
/// 충전 수는 "Charges" 값이며 없으면 1이다. 등록하지 않은 슬롯은 무시한다.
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
        public float ReducedThisCast;
        public readonly Dictionary<string, float> ReducedByKey = new();
        public readonly Dictionary<object, float> RateMultipliers = new();
    }

    private readonly Dictionary<SkillSlot, SlotState> _slots = new();

    private ISkillBook _skillBook;
    private ITraitRunner _traitRunner;

    public event Action<SkillSlot> CooldownChanged;

    private void Awake()
    {
        _skillBook = GetComponent<ISkillBook>();
        _traitRunner = GetComponent<ITraitRunner>();
    }

    private void OnEnable()
    {
        DebugManager.Changed += OnDebugSettingsChanged;
    }

    private void OnDisable()
    {
        DebugManager.Changed -= OnDebugSettingsChanged;
    }

    private void Update()
    {
        foreach (KeyValuePair<SkillSlot, SlotState> pair in _slots)
        {
            SlotState state = pair.Value;
            int maxCharges = GetMaxCharges(pair.Key, state);
            if (state.Charges >= maxCharges)
            {
                state.Remaining = 0f;
                continue;
            }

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
        return _slots.TryGetValue(slot, out SlotState state) ? GetDuration(slot, state) : 0f;
    }

    public float GetRemaining(SkillSlot slot)
    {
        return _slots.TryGetValue(slot, out SlotState state) ? Mathf.Max(0f, state.Remaining) : 0f;
    }

    public int GetCharges(SkillSlot slot)
    {
        return _slots.TryGetValue(slot, out SlotState state) ? state.Charges : 0;
    }

    public void StartCooldown(SkillSlot slot)
    {
        // 개발 중 DebugManager에서 쿨타임 적용을 끄면 쿨타임과 충전을 소모하지 않는다 (출시 빌드에서는 항상 적용)
        if (!DebugManager.ApplyCooldown)
        {
            return;
        }

        if (!_slots.TryGetValue(slot, out SlotState state))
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
        if (!_slots.TryGetValue(slot, out SlotState state) || seconds <= 0f || state.Remaining <= 0f)
        {
            return 0f;
        }

        float amount = Mathf.Min(seconds, state.Remaining);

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

        foreach (SkillSlot slot in _slots.Keys)
        {
            ResetCooldown(slot);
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
        return Mathf.Max(0f, GetStats().Resolve(slot, CooldownKey, baseValue));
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
