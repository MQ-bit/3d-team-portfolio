using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 패시브 투지(MG16): 평타·우클릭 적중으로 중첩을 쌓는다. 수치는 PassiveData에서 읽는다.
/// 중첩당 평타 피해 증가, 최대 중첩이면 우클릭 범위 증가. 입력에 의존하지 않아 동료(AI)도 같은 코드를 쓴다.
/// 표시(UI)는 없고 Stacks·StacksChanged만 노출한다.
/// </summary>
[RequireComponent(typeof(CombatEvents))]
public class BerserkerFury : MonoBehaviour
{
    [SerializeField] private PassiveData _passive;

    private ICombatEvents _combatEvents;
    private int _stackPerHit;
    private int _maxStacksPerAttack;
    private int _maxStacks;
    private float _damageBonusPerStack;
    private float _resetSeconds;
    private float _heavyRangeBonusAtMax;

    private int _stacks;
    private float _lastHitTime;
    private int _castId = -1;   // 현재 세고 있는 시전
    private int _castStacks;    // 그 시전에서 이미 얻은 중첩

    /// <summary>현재 중첩 수.</summary>
    public int Stacks => _stacks;

    public int MaxStacks => _maxStacks;

    /// <summary>중첩 수가 바뀔 때마다 (UI용).</summary>
    public event Action StacksChanged;

    /// <summary>평타 피해에 곱하는 배율 (1 + 중첩 × 중첩당 보너스).</summary>
    public float DamageMultiplier => 1f + _stacks * _damageBonusPerStack;

    /// <summary>우클릭 범위(본 타격·충격파)에 곱하는 배율. 최대 중첩일 때만 증가한다.</summary>
    public float HeavyRangeMultiplier => _maxStacks > 0 && _stacks >= _maxStacks ? 1f + _heavyRangeBonusAtMax : 1f;

    private void Awake()
    {
        if (_passive == null)
        {
            Debug.LogWarning("BerserkerFury: 패시브 데이터(_passive)가 비어 있어 투지를 쓰지 않는다.", this);
            enabled = false;
            return;
        }

        _combatEvents = GetComponent<ICombatEvents>();
        _stackPerHit = Mathf.RoundToInt(_passive.Get("StackPerHit", 1f));
        _maxStacksPerAttack = Mathf.RoundToInt(_passive.Get("MaxStacksPerAttack"));
        _maxStacks = Mathf.RoundToInt(_passive.Get("MaxStacks"));
        _damageBonusPerStack = _passive.Get("DamageBonusPerStack");
        _resetSeconds = _passive.Get("ResetSeconds");
        _heavyRangeBonusAtMax = _passive.Get("HeavyRangeBonusAtMax");
    }

    private void OnEnable()
    {
        _combatEvents.HitLanded += OnHitLanded;
    }

    private void OnDisable()
    {
        if (_combatEvents != null)
            _combatEvents.HitLanded -= OnHitLanded;

        SetStacks(0);
        _castId = -1;
    }

    private void Update()
    {
        if (_stacks > 0 && Time.time - _lastHitTime >= _resetSeconds)
            SetStacks(0);
    }

    private void OnHitLanded(HitReport report)
    {
        // 추가 타격(광폭화·격발하는 투지)은 같은 적에게 한 번 더 들어가는 것이라 세지 않는다: 적 1명당 1중첩
        if (SkillDamage.IsDealingBonus)
            return;

        // Q·E·R은 스킬 담당 작업이라 세지 않는다. E 소용돌이 틱은 슬롯이 E라 여기서 걸러진다
        SkillSlot slot = report.Info.Slot;
        if (slot != SkillSlot.Basic && slot != SkillSlot.Heavy)
            return;

        // 피해 없는 타격(무적 등)은 세지 않는다
        if (report.Info.Amount <= 0f || report.Result.FinalAmount <= 0f)
            return;

        // 한 번의 시전당 상한. 같은 적은 BerserkerAttack이 AttackId당 한 번만 Deal하므로 중복 중첩은 없다
        if (report.Info.CastId != _castId)
        {
            _castId = report.Info.CastId;
            _castStacks = 0;
        }

        // 상한에 걸려 중첩이 늘지 않아도 적중이므로 초기화 시간은 새로 센다
        _lastHitTime = Time.time;
        if (_castStacks >= _maxStacksPerAttack)
            return;

        _castStacks++;
        SetStacks(Mathf.Min(_stacks + _stackPerHit, _maxStacks));
    }

    private void SetStacks(int value)
    {
        if (_stacks == value)
            return;

        _stacks = value;
        StacksChanged?.Invoke();
    }
}
