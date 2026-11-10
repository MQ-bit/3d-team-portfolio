using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 플레이어·동료·적이 함께 쓰는 체력 (HJ03). 다른 코드는 이 클래스가 아니라 IHealth에 의존한다.
    /// 위치는 팀 합의 전까지 Enemy 폴더에 두고, Common으로 옮겨도 코드가 바뀌지 않도록 네임스페이스는 BoneBreaker로 둔다.
    /// </summary>
    public class Health : MonoBehaviour, IHealth
    {
        [SerializeField] private Team _team = Team.Enemy;
        [SerializeField] private TargetKind _kind = TargetKind.Character;
        [Tooltip("Init을 부르지 않는 대상(플레이어·더미)이 쓰는 최대 체력. 적은 풀에서 꺼낼 때 Init으로 덮어쓴다.")]
        [SerializeField] private float _maxHp = 100f;
        [Tooltip("연계 배율(CombatRulesData)을 읽는다. 비어 있으면 연계 배율 1")]
        [SerializeField] private GameConfig _config;

        private readonly List<IDamageModifier> _modifiers = new List<IDamageModifier>();
        private IComboTracker _comboTracker;
        private float _current;

        public event Action<DamageInfo, DamageResult> Damaged;
        public event Action<float> Healed;
        public event Action<float, float> Changed;
        public event Action Died;

        public Team Team => _team;
        public TargetKind Kind => _kind;
        public bool IsAlive => _current > 0f;
        public float Current => _current;
        public float Max => _maxHp;
        public float Ratio => _maxHp > 0f ? _current / _maxHp : 0f;

        private void Awake()
        {
            _comboTracker = GetComponent<IComboTracker>();
            _maxHp = Mathf.Max(1f, _maxHp);
            _current = _maxHp;
        }

        /// <summary>풀에서 꺼낼 때 최대 체력을 정하고 가득 채운다. 수정자는 건드리지 않는다.</summary>
        public void Init(float maxHp)
        {
            _maxHp = Mathf.Max(1f, maxHp);
            _current = _maxHp;
            Changed?.Invoke(_current, _maxHp);
        }

        public void AddModifier(IDamageModifier modifier)
        {
            if (modifier != null && !_modifiers.Contains(modifier))
                _modifiers.Add(modifier);
        }

        public void RemoveModifier(IDamageModifier modifier)
        {
            _modifiers.Remove(modifier);
        }

        public DamageResult TakeDamage(in DamageInfo info)
        {
            if (!IsAlive || info.AttackerTeam == _team)
                return DamageResult.Rejected;

            int comboCount = _comboTracker != null ? Mathf.Max(1, _comboTracker.Register(info.Attacker)) : 1;
            float amount = info.Amount * GetComboMultiplier(comboCount);
            for (int i = 0; i < _modifiers.Count; i++)
            {
                amount = _modifiers[i].Modify(in info, amount);
            }

            // 수정자가 음수를 돌려줘도 피해가 회복이 되지 않게 한다
            amount = Mathf.Max(0f, amount);
            float applied = Mathf.Min(amount, _current);
            _current -= applied;
            bool isKilled = _current <= 0f;

            var result = new DamageResult(amount, applied, comboCount, isKilled);
            Damaged?.Invoke(info, result);
            if (applied > 0f)
                Changed?.Invoke(_current, _maxHp);
            if (isKilled)
                Died?.Invoke();

            return result;
        }

        public float Heal(float amount)
        {
            if (!IsAlive || amount <= 0f)
                return 0f;

            float healed = Mathf.Min(amount, _maxHp - _current);
            if (healed <= 0f)
                return 0f;

            _current += healed;
            Healed?.Invoke(healed);
            Changed?.Invoke(_current, _maxHp);
            return healed;
        }

        public void SetMaxHp(float maxHp)
        {
            float ratio = Ratio;
            _maxHp = Mathf.Max(1f, maxHp);
            if (IsAlive)
                _current = Mathf.Max(1f, _maxHp * ratio);
            Changed?.Invoke(_current, _maxHp);
        }

        private float GetComboMultiplier(int comboCount)
        {
            if (_config == null || _config.CombatRules == null)
                return 1f;

            return _config.CombatRules.GetComboMultiplier(comboCount);
        }
    }
}
