using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 플레이어·동료·적·부서지는 소품이 함께 쓰는 체력 (HJ03). 다른 코드는 이 클래스가 아니라 IHealth에 의존한다.
    /// 담당은 김호준(HJ03). Common 폴더에 있지만 수정은 담당자와 상의한다.
    ///
    /// 설정
    /// - 플레이어·동료: Team = Player, Kind = Character. 시작할 때 Init(직업 MaxHp), 레벨업은 SetMaxHp.
    /// - 적: Team = Enemy, Kind = Character. 풀에서 꺼낼 때 EnemyController가 Init을 부른다.
    /// - 부서지는 소품: Team = Enemy(플레이어 공격을 받음), Kind = Prop. 보상 코드는 Kind로 거른다.
    ///
    /// 받는 피해 계산 순서
    /// 거부(죽음·같은 팀) → 연계 배율 → 피해 수정자(등록 순서대로) → 시간 무적이면 0 → 음수는 0 → 남은 체력만큼 깎음.
    /// 무적으로 0이 되어도 Accepted이고 Damaged가 발생한다 (IHealth 규칙: FinalAmount 0이면 숫자·경직 생략).
    ///
    /// 생사
    /// - 사망은 목숨 하나당 정확히 한 번 Died로 알린다. 죽은 뒤에는 피해·회복이 모두 거부된다.
    /// - 되살리는 방법은 Revive(리스폰·구출) 또는 Init(적 재사용)뿐이다. 되살아나면 Revived.
    /// - Revived는 IHealth에 없어 이 클래스로 받아야 한다 (IHealth 추가는 송재현 확인 대기).
    ///
    /// 게임 이벤트(GameEvents.CompanionDowned, RaiseEnemyKilled 등)는 여기서 올리지 않는다.
    /// 각 주인 코드(동료, 적 DeadState)가 Died를 받아 올린다.
    /// </summary>
    [DisallowMultipleComponent]
    public class Health : MonoBehaviour, IHealth, IDamageGate
    {
        [SerializeField] private Team _team = Team.Enemy;
        [SerializeField] private TargetKind _kind = TargetKind.Character;
        [Tooltip("Init을 부르기 전까지 쓰는 최대 체력. 플레이어·동료는 직업 데이터로, 적은 풀에서 꺼낼 때 Init으로 덮어쓴다.")]
        [SerializeField, Min(1f)] private float _maxHp = 100f;
        [Tooltip("연계 배율(CombatRulesData)을 읽는다. 비어 있으면 연계 배율 1")]
        [SerializeField] private GameConfig _config;

        private readonly List<IDamageModifier> _modifiers = new List<IDamageModifier>();
        private IComboTracker _comboTracker;
        private float _current;
        private float _invulnerableUntil = float.NegativeInfinity;
        // 되살아날 때마다 1 증가한다. 이벤트 처리 중에 부활·재사용이 끼어들었는지 알아내는 데 쓴다
        private int _life;

        public event Action<DamageInfo, DamageResult> Damaged;
        public event Action<float> Healed;
        public event Action<float, float> Changed;
        public event Action Died;
        /// <summary>Revive 또는 죽은 상태에서 Init으로 되살아났을 때. IHealth에는 없다.</summary>
        public event Action Revived;

        public Team Team => _team;
        public TargetKind Kind => _kind;
        public bool IsAlive => _current > 0f;
        public float Current => _current;
        public float Max => _maxHp;
        public float Ratio => _maxHp > 0f ? _current / _maxHp : 0f;
        /// <summary>SetInvulnerable로 건 시간 무적 중인지. 피해 수정자로 건 무적은 포함하지 않는다.</summary>
        public bool IsInvulnerable => Time.time < _invulnerableUntil;

        private void Awake()
        {
            _comboTracker = GetComponent<IComboTracker>();
            _maxHp = SanitizeMaxHp(_maxHp);
            _current = _maxHp;
        }

        /// <summary>
        /// 최대 체력을 정하고 가득 채운다. 시간 무적도 지운다. 죽어 있었다면 되살리고 Revived를 보낸다.
        /// 시작할 때와 적을 풀에서 꺼낼 때 쓴다. 피해 수정자는 등록한 쪽이 직접 빼므로 건드리지 않는다.
        /// </summary>
        public void Init(float maxHp)
        {
            bool wasDead = !IsAlive;
            _maxHp = SanitizeMaxHp(maxHp);
            _current = _maxHp;
            _invulnerableUntil = float.NegativeInfinity;
            _life++;

            if (wasDead)
                Revived?.Invoke();
            Changed?.Invoke(_current, _maxHp);
        }

        /// <summary>
        /// 죽은 대상을 최대 체력의 hpRatio만큼으로 되살린다 (리스폰·구출). 살아 있으면 아무것도 하지 않고 false.
        /// 되살린 직후 잠깐 무적이 필요하면 이어서 SetInvulnerable을 부른다.
        /// </summary>
        public bool Revive(float hpRatio = 1f)
        {
            if (IsAlive)
                return false;

            float ratio = hpRatio > 0f ? Mathf.Min(hpRatio, 1f) : 1f;
            _current = Mathf.Max(1f, _maxHp * ratio);
            _life++;

            Revived?.Invoke();
            Changed?.Invoke(_current, _maxHp);
            return true;
        }

        /// <summary>지금부터 seconds초 동안 받는 피해를 0으로 만든다. 이미 더 긴 무적이 있으면 그쪽을 유지한다.</summary>
        public void SetInvulnerable(float seconds)
        {
            if (!(seconds > 0f))
                return;

            _invulnerableUntil = Mathf.Max(_invulnerableUntil, Time.time + seconds);
        }

        public void ClearInvulnerable()
        {
            _invulnerableUntil = float.NegativeInfinity;
        }

        /// <summary>
        /// 무적·수정자를 무시하고 즉시 죽인다 (낙사, 기믹, 디버그). 공격 정보가 없어 Damaged는 보내지 않는다.
        /// 이미 죽었으면 false.
        /// </summary>
        public bool Kill()
        {
            if (!IsAlive)
                return false;

            int life = _life;
            _current = 0f;
            Changed?.Invoke(_current, _maxHp);
            if (life == _life)
                Died?.Invoke();

            return true;
        }

        /// <summary>회피 무적, 시전 중 피해 감소 등. 같은 수정자는 한 번만 등록된다. 등록한 쪽이 끝날 때 RemoveModifier를 부른다.</summary>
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

            // TODO(HJ03): Register를 Health가 부르는 게 맞는지 송재현 확인. 다른 곳에서도 배율을 곱하면 두 번 적용된다
            // 연계는 파티원(플레이어·구출한 동료)이 때린 것만 센다. 가시 함정처럼 편만 플레이어로 넣는 피해는 연계 인원에 넣지 않는다
            int comboCount = _comboTracker != null && IsPartyAttacker(info.Attacker)
                ? Mathf.Max(1, _comboTracker.Register(info.Attacker))
                : 1;
            float amount = info.Amount * GetComboMultiplier(comboCount);
            for (int i = 0; i < _modifiers.Count; i++)
            {
                amount = _modifiers[i].Modify(in info, amount);
            }

            if (IsInvulnerable)
                amount = 0f;
            // 음수가 회복이 되거나 NaN이 체력을 망가뜨리지 않게 한다
            if (!(amount > 0f))
                amount = 0f;

            float applied = Mathf.Min(amount, _current);
            _current -= applied;
            bool isKilled = _current <= 0f;
            var result = new DamageResult(amount, applied, comboCount, isKilled);

            // 이벤트 처리 중에 누가 Revive·Init을 부르면 이 목숨의 사망 알림은 건너뛴다 (사망은 목숨당 한 번)
            int life = _life;
            if (applied > 0f)
                Changed?.Invoke(_current, _maxHp);
            Damaged?.Invoke(info, result);
            if (isKilled && life == _life)
                Died?.Invoke();

            return result;
        }

        public float Heal(float amount)
        {
            if (!IsAlive || !(amount > 0f))
                return 0f;

            float healed = Mathf.Min(amount, _maxHp - _current);
            if (healed <= 0f)
                return 0f;

            _current += healed;
            Healed?.Invoke(healed);
            Changed?.Invoke(_current, _maxHp);
            return healed;
        }

        /// <summary>레벨업 등. 살아 있으면 현재 체력 비율을 유지하고, 죽어 있으면 0으로 둔다.</summary>
        public void SetMaxHp(float maxHp)
        {
            float ratio = Ratio;
            _maxHp = SanitizeMaxHp(maxHp);
            if (IsAlive)
                _current = Mathf.Clamp(_maxHp * ratio, 1f, _maxHp);
            Changed?.Invoke(_current, _maxHp);
        }

        // 파티 목록(최대 3명)을 직접 돈다
        private static bool IsPartyAttacker(GameObject attacker)
        {
            if (attacker == null)
            {
                return false;
            }

            IReadOnlyList<PartyMember> members = Party.Members;
            for (int i = 0; i < members.Count; i++)
            {
                GameObject member = members[i].Object;
                if (member != null && (member == attacker || attacker.transform.IsChildOf(member.transform)))
                {
                    return true;
                }
            }

            return false;
        }

        private float GetComboMultiplier(int comboCount)
        {
            if (_config == null || _config.CombatRules == null)
                return 1f;

            return _config.CombatRules.GetComboMultiplier(comboCount);
        }

        // 0 이하·NaN·무한대 최대 체력은 1로 막는다 (0이면 태어나자마자 죽은 상태가 된다)
        private float SanitizeMaxHp(float maxHp)
        {
            if (maxHp >= 1f && !float.IsInfinity(maxHp))
                return maxHp;

            Debug.LogWarning($"[Health] {name}: 최대 체력 {maxHp}은 쓸 수 없어 1로 둡니다.", this);
            return 1f;
        }
    }
}
