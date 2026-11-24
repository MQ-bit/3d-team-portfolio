using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 마법사의 마나: 둘레를 도는 마법 구슬(최대 MaxOrbs개). Q·E·R은 쿨타임 없이 SkillData의 OrbCost만큼 구슬을 쓴다.
/// 비어 있는 구슬은 하나씩 차례로 OrbRechargeSeconds마다 다시 생긴다 (이 회복 시간이 곧 쿨타임이다).
/// ISkillResource라서 SkillCooldowns가 OrbCost가 있는 슬롯을 여기에 맡기고, UI·동료 AI는 따로 고칠 필요가 없다.
/// 보이는 구슬 수 = 남은 구슬 + 이번 시전이 쓰려고 잡아 둔 구슬. 잡아 둔 구슬은 스킬이 날려 보내거나(TakeReserved)
/// 마법을 풀어 낼 때(ConsumeReserved) 사라진다. 풀어 내기 전에 끊기면(준비 중 피격 등) 돌려받는다(RefundReserved).
/// 수치는 _data(Mage_ArcaneOrbs)에서 읽는다.
/// </summary>
public class MageOrbMana : MonoBehaviour, ISkillResource
{
    [Tooltip("MaxOrbs·OrbRechargeSeconds를 읽을 구슬 데이터 (Mage_ArcaneOrbs)")]
    [SerializeField] private SkillData _data;
    [Tooltip("마나로 쓰는 둘레 구슬들 (MageOrbLaunch와 같은 구슬)")]
    [SerializeField] private Transform[] _orbs;

    private readonly List<Transform> _reserved = new();
    private readonly HashSet<Transform> _visible = new();
    private int _count;
    private float _progress;

    public event Action Changed;

    public string CostKey => SkillKeys.OrbCost;
    public int Count => _count;
    /// <summary>지금 시전이 쓰려고 잡아 둔 구슬 수 (아직 날려 보내지 않은 것).</summary>
    public int ReservedCount => _reserved.Count;
    public int Max => Mathf.Min(_orbs != null ? _orbs.Length : 0, Mathf.RoundToInt(Get(SkillKeys.MaxOrbs, 3f)));
    public float RechargeSeconds => Mathf.Max(0.01f, Get(SkillKeys.OrbRechargeSeconds, 5f));

    private void Awake()
    {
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
        if (_count >= Max)
        {
            _progress = 0f;
            return;
        }

        Recharge(Time.deltaTime);
    }

    public int GetUses(int cost)
    {
        return cost <= 0 ? 1 : _count / cost;
    }

    public float GetRemaining(int cost)
    {
        return _count >= cost ? 0f : Mathf.Max(0f, (cost - _count) * RechargeSeconds - _progress);
    }

    public float GetDuration(int cost)
    {
        return Mathf.Max(1, cost) * RechargeSeconds;
    }

    public void Spend(int cost)
    {
        int spent = Mathf.Min(cost, _count);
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
        if (seconds <= 0f || _count >= Max)
        {
            return 0f;
        }

        float untilFull = (Max - _count) * RechargeSeconds - _progress;
        float amount = Mathf.Min(seconds, untilFull);
        Recharge(amount);
        return amount;
    }

    public void Refill()
    {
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

    private void Recharge(float seconds)
    {
        _progress += seconds;
        bool gained = false;
        while (_progress >= RechargeSeconds && _count < Max)
        {
            _progress -= RechargeSeconds;
            _count++;
            ShowOne();
            gained = true;
        }

        if (_count >= Max)
        {
            _progress = 0f;
        }

        if (gained)
        {
            Changed?.Invoke();
        }
    }

    // 숨어 있는 구슬 하나를 다시 보이게 한다
    private void ShowOne()
    {
        foreach (Transform orb in _orbs)
        {
            if (orb != null && _visible.Add(orb))
            {
                SetVisible(orb, true);
                return;
            }
        }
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
