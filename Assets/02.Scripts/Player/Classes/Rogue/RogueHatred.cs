using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 쌍석궁 패시브 증오(MG19): 기본 공격 볼트가 맞힐 때마다 중첩이 쌓이고, 중첩당 기본 공격 피해와 이동 속도가 오른다.
/// 마지막 적중 뒤 ResetSeconds가 지나면 모두 사라진다. 같은 캐릭터의 ICombatEvents.HitLanded만 구독하므로 플레이어·동료가 같은 코드를 쓴다.
/// 중첩을 얻는 것은 기본 공격(Basic 슬롯)뿐이다. 우클릭은 GainFromHeavy가 0이 아닐 때만, 벽·스킬(Q·E·R)·도약은 얻지 못한다.
/// 표시(10칸 게이지)는 Stacks·MaxStacks·StacksChanged를 읽는 UI가 맡는다.
/// </summary>
[RequireComponent(typeof(PlayerMovement), typeof(CombatEvents))]
public class RogueHatred : MonoBehaviour
{
    private const string StackPerHitKey = "StackPerHit";
    private const string MaxStacksPerAttackKey = "MaxStacksPerAttack";
    private const string MaxStacksKey = "MaxStacks";
    private const string DamageBonusKey = "DamageBonusPerStack";
    private const string MoveBonusKey = "MoveBonusPerStack";
    private const string ResetSecondsKey = "ResetSeconds";
    private const string GainFromHeavyKey = "GainFromHeavy";

    [SerializeField] private PassiveData _passive;

    private PlayerMovement _movement;
    private ICombatEvents _combatEvents;
    private ITraitRunner _traits;   // 없으면 특성이 바꾼 수치 없이 데이터 값을 쓴다
    private int _stackPerHit;
    private int _maxStacksPerAttack;
    private int _maxStacks;
    private float _damageBonus;
    private float _moveBonus;
    private float _resetSeconds;
    private int _gainFromHeavy;

    private int _stacks;
    private float _lastHitTime;
    private int _lastAttackId;
    private int _gainedInAttack;

    /// <summary>현재 중첩 수.</summary>
    public int Stacks => _stacks;

    public int MaxStacks => _maxStacks;

    /// <summary>최대 중첩인지. 끓어오르는 증오 같은 최대 중첩 조건 특성이 읽는다.</summary>
    public bool IsMaxed => _maxStacks > 0 && _stacks >= _maxStacks;

    /// <summary>기본 공격 피해에 곱할 배율 (중첩이 없으면 1).</summary>
    public float DamageMultiplier => 1f + _stacks * _damageBonus;

    /// <summary>중첩 하나당 이동 속도 증가 비율 (특성 반영: 추격자의 증오).</summary>
    public float MoveBonusPerStack => _traits != null ? _traits.Stats.Resolve(SkillSlot.Passive, MoveBonusKey, _moveBonus) : _moveBonus;

    /// <summary>지금 증오가 거는 이동 속도 배율 (중첩이 없으면 1).</summary>
    public float MoveMultiplier => 1f + _stacks * MoveBonusPerStack;

    /// <summary>중첩 수가 바뀔 때마다 (증가·초기화 모두).</summary>
    public event Action StacksChanged;

    private void Awake()
    {
        _movement = GetComponent<PlayerMovement>();
        _combatEvents = GetComponent<ICombatEvents>();
        TryGetComponent(out _traits);

        if (_passive == null)
        {
            Debug.LogError("RogueHatred: _passive(Passive_Hatred)가 비어 있어 증오를 끈다.", this);
            enabled = false;
            return;
        }

        _stackPerHit = Mathf.RoundToInt(_passive.Get(StackPerHitKey));
        _maxStacksPerAttack = Mathf.RoundToInt(_passive.Get(MaxStacksPerAttackKey));
        _maxStacks = Mathf.RoundToInt(_passive.Get(MaxStacksKey));
        _damageBonus = _passive.Get(DamageBonusKey);
        _moveBonus = _passive.Get(MoveBonusKey);
        _resetSeconds = _passive.Get(ResetSecondsKey);
        _gainFromHeavy = Mathf.RoundToInt(_passive.Get(GainFromHeavyKey));
    }

    private void OnEnable()
    {
        _combatEvents.HitLanded += OnHitLanded;
        if (_traits != null)
            _traits.Changed += ApplyMoveSpeed;
    }

    private void OnDisable()
    {
        _combatEvents.HitLanded -= OnHitLanded;
        if (_traits != null)
            _traits.Changed -= ApplyMoveSpeed;

        SetStacks(0);
    }

    // 특성을 켜고 끌 때 이미 쌓인 중첩의 이동 배율을 새 수치로 다시 건다
    private void ApplyMoveSpeed()
    {
        if (_stacks > 0)
            _movement.SetSpeedScale(this, MoveMultiplier);
    }

    private void Update()
    {
        if (_stacks > 0 && Time.time - _lastHitTime >= _resetSeconds)
            SetStacks(0);
    }

    private void OnHitLanded(HitReport report)
    {
        DamageInfo info = report.Info;
        int gain = info.Slot == SkillSlot.Basic ? _stackPerHit
                 : info.Slot == SkillSlot.Heavy ? _gainFromHeavy
                 : 0;
        if (gain <= 0)
            return;

        // 한 판정(AttackId)이 여러 Collider·대상에 맞아도 MaxStacksPerAttack까지만 쌓는다
        if (info.AttackId != _lastAttackId)
        {
            _lastAttackId = info.AttackId;
            _gainedInAttack = 0;
        }

        gain = Mathf.Min(gain, _maxStacksPerAttack - _gainedInAttack);
        if (gain <= 0)
            return;

        _gainedInAttack += gain;
        _lastHitTime = Time.time;   // 최대 중첩에서도 시간은 갱신한다
        SetStacks(Mathf.Min(_stacks + gain, _maxStacks));
    }

    private void SetStacks(int value)
    {
        if (value == _stacks)
            return;

        _stacks = value;
        if (_stacks > 0)
        {
            // 다른 이동 배율(공격 중 감속 등)과 곱해지므로 owner를 this로 따로 건다
            _movement.SetSpeedScale(this, MoveMultiplier);
        }
        else
        {
            _movement.ClearSpeedScale(this);
            _lastAttackId = 0;
        }

        StacksChanged?.Invoke();
    }
}
