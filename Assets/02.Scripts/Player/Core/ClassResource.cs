using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사·쌍석궁의 자원(오른쪽 마나 구슬): 현재 값을 들고 초당 회복량만큼 차오른다. 수치는 ResourceData에서 읽는다.
/// 스킬 코스트는 슬롯별로 GetCost로 읽고, 시전하는 쪽이 CanAfford로 확인한 뒤 TrySpend로 쓴다.
/// 입력에 의존하지 않아 동료(AI)도 같은 코드를 쓴다. 마법사는 MageOrbMana를 쓰므로 붙이지 않는다.
/// </summary>
public class ClassResource : MonoBehaviour, IClassResource
{
    [SerializeField] private ResourceData _data;

    private float _current;

    /// <summary>값이 바뀔 때마다 (UI용).</summary>
    public event Action Changed;

    public string DisplayName => _data != null ? _data.DisplayName : "자원";
    public float Current => _current;
    public float Max => _data != null ? _data.Max + UpgradeBonus(HeroUpgrade.ResourceCapacity) : 0f;
    public float RegenPerSecond => _data != null ? _data.RegenPerSecond + UpgradeBonus(HeroUpgrade.ResourceRecovery) : 0f;
    public float Ratio => Max > 0f ? Mathf.Clamp01(_current / Max) : 0f;

    private void Awake()
    {
        if (_data == null)
        {
            Debug.LogWarning("ClassResource: 자원 데이터(_data)가 비어 있어 자원을 쓰지 않는다.", this);
            enabled = false;
            return;
        }

        _current = Max;
    }

    private void Update()
    {
        float max = Max;
        float regen = RegenPerSecond;
        if (_current >= max || regen <= 0f)
        {
            return;
        }

        _current = Mathf.Min(max, _current + regen * Time.deltaTime);
        Changed?.Invoke();
    }

    private float UpgradeBonus(HeroUpgrade upgrade)
    {
        return HeroUpgrades.CurrentBonus(_data.ClassType, upgrade);
    }

    /// <summary>슬롯·랭크의 코스트 (없으면 0).</summary>
    public float GetCost(SkillSlot slot, int rank)
    {
        return _data != null ? _data.GetCost(slot, rank) : 0f;
    }

    public bool CanAfford(float cost)
    {
        return cost <= _current;
    }

    /// <summary>amount만큼 채운다 (최대치까지). 실제로 채운 양을 돌려준다. 11/28: 최대 자원 증강으로 늘어난 만큼 채울 때 쓴다.</summary>
    public float Restore(float amount)
    {
        if (!(amount > 0f))
        {
            return 0f;
        }

        float restored = Mathf.Min(amount, Max - _current);
        if (restored <= 0f)
        {
            return 0f;
        }

        _current += restored;
        Changed?.Invoke();
        return restored;
    }

    /// <summary>코스트만큼 쓴다. 모자라면 쓰지 않고 false.</summary>
    public bool TrySpend(float cost)
    {
        if (cost > _current)
        {
            return false;
        }

        if (cost > 0f)
        {
            _current -= cost;
            Changed?.Invoke();
        }

        return true;
    }
}
