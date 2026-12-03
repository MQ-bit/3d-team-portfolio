using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// Q·E·R은 쿨타임 없이 SkillData의 OrbCost만큼 구슬을, ManaCost만큼 마나를 쓴다.
/// 구슬은 하나씩 차례로 OrbRechargeSeconds마다 다시 생기고 마나는 별도로 연속 회복한다.
/// ISkillResource라서 SkillCooldowns가 OrbCost가 있는 슬롯을 여기에 맡기고, UI·동료 AI는 따로 고칠 필요가 없다.
/// 보이는 구슬 수 = 남은 구슬 + 이번 시전이 쓰려고 잡아 둔 구슬. 잡아 둔 구슬은 스킬이 날려 보내거나(TakeReserved)
/// 마법을 풀어 낼 때(ConsumeReserved) 사라진다. 풀어 내기 전에 끊기면(준비 중 피격 등) 돌려받는다(RefundReserved).
/// 수치는 _data(Mage_ArcaneOrbs)에서 읽는다.
/// </summary>
public class MageOrbMana : MonoBehaviour, ISkillResource, IClassResource
{
    [Tooltip("MaxOrbs·OrbRechargeSeconds를 읽을 구슬 데이터 (Mage_ArcaneOrbs)")]
    [SerializeField] private SkillData _data;
    [Tooltip("마나로 쓰는 둘레 구슬들 (MageOrbLaunch와 같은 구슬)")]
    [SerializeField] private Transform[] _orbs;

    private readonly List<Transform> _reserved = new();
    private readonly HashSet<Transform> _visible = new();
    private int _count;
    private float _progress;
    private float _mana;
    // 구슬 회복 시간에 곱하는 배율 (특성 "샘솟는 구슬" 등). 출처마다 하나씩, 모두 곱한다
    private readonly Dictionary<object, float> _rechargeScales = new();
    private float _rechargeScale = 1f;

    public event Action Changed;

    /// <summary>구슬 하나가 다시 생긴 순간 (그 구슬). 특성 연출이 쓴다.</summary>
    public event Action<Transform> OrbRecharged;

    public string CostKey => SkillKeys.OrbCost;
    internal SkillData PassiveDisplay => _data;
    public int Count => _count;
    /// <summary>지금 시전이 쓰려고 잡아 둔 구슬 수 (아직 날려 보내지 않은 것).</summary>
    public int ReservedCount => _reserved.Count;
    public int Max => Mathf.Min(_orbs != null ? _orbs.Length : 0, Mathf.RoundToInt(Get(SkillKeys.MaxOrbs, 3f)));
    public float RechargeSeconds => Mathf.Max(0.01f, Get(SkillKeys.OrbRechargeSeconds, 5f) * (1f - UpgradeBonus(HeroUpgrade.SkillRecovery)) * _rechargeScale);

    /// <summary>구슬 회복 시간 배율을 정한다 (0.8 = 20% 빨리). 1이면 그 출처의 배율을 지운다.</summary>
    public void SetRechargeScale(object source, float scale)
    {
        if (source == null)
        {
            return;
        }

        if (Mathf.Approximately(scale, 1f))
        {
            _rechargeScales.Remove(source);
        }
        else
        {
            _rechargeScales[source] = Mathf.Max(0.01f, scale);
        }

        _rechargeScale = 1f;
        foreach (float value in _rechargeScales.Values)
        {
            _rechargeScale *= value;
        }

        Changed?.Invoke();
    }

    public float MaxMana => Mathf.Max(1f, Get(SkillKeys.MaxMana, 100f) + UpgradeBonus(HeroUpgrade.ResourceCapacity));
    public float ManaRatio => _mana / MaxMana;

    // IClassResource: 화면은 마나를 다른 직업의 자원과 같은 값으로 읽는다 (Max는 구슬 개수라 이름이 겹쳐 명시적으로 구현한다)
    string IClassResource.DisplayName => "마나";
    float IClassResource.Current => _mana;
    float IClassResource.Max => MaxMana;
    float IClassResource.Ratio => ManaRatio;
    float IClassResource.RegenPerSecond => ManaRegenPerSecond;
    internal float ManaRegenPerSecond => Mathf.Max(0.01f, Get(SkillKeys.ManaRegenPerSecond, 5f) + UpgradeBonus(HeroUpgrade.ResourceRecovery));
    private int OrbCapacity => Max - _reserved.Count;

    private static float UpgradeBonus(HeroUpgrade upgrade) => HeroUpgrades.CurrentBonus(ClassType.Mage, upgrade);

    private void Awake()
    {
        _mana = MaxMana;
        _count = Max;
        _visible.Clear();
        for (int i = 0; i < _count; i++)
        {
            _visible.Add(_orbs[i]);
        }
    }

    private void OnEnable()
    {
        ApplyVisibility();
    }

    // 꺼지면서 끊긴 시전이 잡아 둔 구슬은 아직 마법을 풀어 내기 전이므로 돌려준다
    private void OnDisable()
    {
        RefundReserved();
    }

    private void Update()
    {
        Advance(Time.deltaTime);
    }

    public int GetUses(int cost, int manaCost)
    {
        int orbUses = cost > 0 ? _count / cost : int.MaxValue;
        int manaUses = manaCost > 0 ? Mathf.FloorToInt(_mana / manaCost) : int.MaxValue;
        return cost == 0 && manaCost == 0 ? 1 : Mathf.Min(orbUses, manaUses);
    }

    public float GetRemaining(int cost, int manaCost = 0)
    {
        float orbWait = _count >= cost ? 0f : (cost - _count) * RechargeSeconds - _progress;
        float manaWait = Mathf.Max(0f, manaCost - _mana) / ManaRegenPerSecond;
        return Mathf.Max(orbWait, manaWait);
    }

    public float GetDuration(int cost, int manaCost)
    {
        return Mathf.Max(cost * RechargeSeconds, manaCost / ManaRegenPerSecond);
    }

    public void Spend(int cost, int manaCost)
    {
        if (GetUses(cost, manaCost) == 0)
        {
            return;
        }

        _mana -= manaCost;
        int spent = cost;
        _count -= spent;
        // 쓸 구슬을 잡아 둔다: 마법을 풀어 낼 때까지는 보이고, 그 뒤에 사라진다
        foreach (Transform orb in _orbs)
        {
            if (spent <= 0)
            {
                break;
            }

            if (orb != null && _visible.Contains(orb) && !_reserved.Contains(orb))
            {
                _reserved.Add(orb);
                spent--;
            }
        }

        Changed?.Invoke();
    }

    public float Advance(float seconds)
    {
        if (seconds <= 0f)
        {
            return 0f;
        }

        float orbTime = Mathf.Max(0f, (OrbCapacity - _count) * RechargeSeconds - _progress);
        float manaTime = (MaxMana - _mana) / ManaRegenPerSecond;
        float amount = Mathf.Min(seconds, Mathf.Max(orbTime, manaTime));
        int previousMana = Mathf.FloorToInt(_mana);
        _mana = Mathf.MoveTowards(_mana, MaxMana, amount * ManaRegenPerSecond);
        if (Recharge(amount) || Mathf.FloorToInt(_mana) != previousMana)
        {
            Changed?.Invoke();
        }

        return amount;
    }

    /// <summary>마나를 amount만큼 채운다 (최대 마나까지, 구슬은 그대로). 실제로 채운 양을 돌려준다. 11/28 (송재현): 최대 마나 증강으로 늘어난 만큼 채울 때 쓴다.</summary>
    public float RestoreMana(float amount)
    {
        float restored = amount > 0f ? Mathf.Min(amount, MaxMana - _mana) : 0f;
        if (restored <= 0f)
        {
            return 0f;
        }

        _mana += restored;
        Changed?.Invoke();
        return restored;
    }

    public void Refill()
    {
        _mana = MaxMana;
        _reserved.Clear();
        _count = Max;
        _progress = 0f;
        _visible.Clear();
        for (int i = 0; i < _count; i++)
        {
            _visible.Add(_orbs[i]);
        }

        ApplyVisibility();
        Changed?.Invoke();
    }

    /// <summary>이번 시전이 잡아 둔 구슬 하나를 꺼내 숨긴다 (스킬이 그 자리에서 복제본을 날려 보낸다). 없으면 null.</summary>
    public Transform TakeReserved()
    {
        if (_reserved.Count == 0)
        {
            return null;
        }

        Transform orb = _reserved[0];
        _reserved.RemoveAt(0);
        Hide(orb);
        return orb;
    }

    /// <summary>
    /// 마법을 풀어 내기 전에 끊긴 시전(준비 중 피격·붙잡힘·사망)의 구슬을 돌려준다.
    /// 잡아 둔 구슬은 아직 보이는 채라 그대로 다시 쓸 수 있는 구슬이 된다.
    /// </summary>
    public void RefundReserved()
    {
        if (_reserved.Count == 0)
        {
            return;
        }

        _count = Mathf.Min(Max, _count + _reserved.Count);
        _reserved.Clear();
        if (_count >= Max)
        {
            _progress = 0f;
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// TakeReserved로 꺼냈지만 마법을 풀어 내기 전에 끊긴 구슬 하나를 돌려준다 (구슬을 모으던 중 사망·붙잡힘 등).
    /// 다시 보이게 하고 쓸 수 있는 구슬로 센다.
    /// </summary>
    public void Refund(Transform orb)
    {
        if (orb == null || _count >= Max)
        {
            return;
        }

        _count++;
        if (_visible.Add(orb))
        {
            SetVisible(orb, true);
        }
        else
        {
            // 날아가는 동안 회복으로 그 자리가 이미 다시 보이면 숨은 다른 구슬을 보인다
            ShowOne();
        }

        if (_count >= Max)
        {
            _progress = 0f;
        }

        Changed?.Invoke();
    }

    /// <summary>잡아 둔 구슬을 모두 마법에 써서 숨긴다 (마법을 풀어 낼 때, 시전이 끝나거나 끊길 때).</summary>
    public void ConsumeReserved()
    {
        foreach (Transform orb in _reserved)
        {
            Hide(orb);
        }

        _reserved.Clear();
    }

    private bool Recharge(float seconds)
    {
        _progress += seconds;
        bool gained = false;
        while (_progress >= RechargeSeconds && _count < OrbCapacity)
        {
            _progress -= RechargeSeconds;
            _count++;
            Transform shown = ShowOne();
            if (shown != null)
            {
                OrbRecharged?.Invoke(shown);
            }

            gained = true;
        }

        if (_count >= OrbCapacity)
        {
            _progress = 0f;
        }

        return gained;
    }

    // 숨어 있는 구슬 하나를 다시 보이게 한다 (보이게 한 구슬, 없으면 null)
    private Transform ShowOne()
    {
        foreach (Transform orb in _orbs)
        {
            if (orb != null && _visible.Add(orb))
            {
                SetVisible(orb, true);
                return orb;
            }
        }

        return null;
    }

    private void Hide(Transform orb)
    {
        if (orb != null && _visible.Remove(orb))
        {
            SetVisible(orb, false);
        }
    }

    private void ApplyVisibility()
    {
        if (_orbs == null)
        {
            return;
        }

        foreach (Transform orb in _orbs)
        {
            SetVisible(orb, orb != null && _visible.Contains(orb));
        }
    }

    private float Get(string key, float fallback)
    {
        return _data != null ? _data.Get(key, 1, fallback) : fallback;
    }

    private static void SetVisible(Transform orb, bool visible)
    {
        if (orb == null)
        {
            return;
        }

        foreach (Renderer target in orb.GetComponentsInChildren<Renderer>(true))
        {
            target.enabled = visible;
        }
    }
}
