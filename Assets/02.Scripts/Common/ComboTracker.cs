using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 연계 공격 판정 (JH17). 적에 붙어, 연계 인정 시간(CombatRulesData.ComboWindowSeconds) 안에
    /// 이 적을 때린 서로 다른 공격자 수를 센다. Health.TakeDamage가 맞을 때마다 Register를 부르고,
    /// 돌려준 수로 연계 배율(CombatRulesData.GetComboMultiplier: 1명 1배, 2명 1.5배, 3명 2배)을 곱한다.
    /// 공격자는 DamageInfo.Attacker(시전자) 기준이라 투사체·지속 범위 스킬도 쏜 사람으로 센다.
    /// 2명 이상이 함께 때린 타격마다 GameEvents.ComboHit(인원 수)를 올린다 (강조 연출 JU26, 결과 화면 JH40).
    /// 같은 Health 오브젝트에 붙인다 (Health가 Awake에서 찾는다). 풀에서 다시 꺼내면(OnEnable) 기록을 비운다.
    /// </summary>
    [DisallowMultipleComponent]
    public class ComboTracker : MonoBehaviour, IComboTracker
    {
        // 파티는 최대 3명이다. 칸이 모자라면 가장 오래된 기록을 덮어쓴다
        private const int MaxAttackers = 4;

        [Tooltip("연계 인정 시간(CombatRulesData.ComboWindowSeconds)을 읽는다")]
        [SerializeField] private GameConfig _config;

        /// <summary>연계 규칙 (표시가 배율을 읽는다). 연결이 비어 있으면 null.</summary>
        public CombatRulesData Rules => _config != null ? _config.CombatRules : null;

        private readonly GameObject[] _attackers = new GameObject[MaxAttackers];
        private readonly float[] _lastHitTimes = new float[MaxAttackers];

        private void Awake()
        {
            if (_config == null || _config.CombatRules == null)
            {
                Debug.LogError($"[ComboTracker] {name}: GameConfig(CombatRules)가 연결되지 않아 연계가 계산되지 않습니다.", this);
            }
        }

        private void OnEnable()
        {
            Clear();
        }

        /// <summary>attacker의 타격을 기록하고, 연계 인정 시간 안에 이 적을 때린 서로 다른 공격자 수(1 이상)를 돌려준다.</summary>
        public int Register(GameObject attacker)
        {
            CombatRulesData rules = _config != null ? _config.CombatRules : null;
            if (rules == null || attacker == null)
            {
                return 1;
            }

            float now = Time.time;
            float window = rules.ComboWindowSeconds;
            int slot = -1;
            int oldest = 0;
            for (int i = 0; i < MaxAttackers; i++)
            {
                // 시간이 지났거나 파괴된 공격자는 지운다 (Unity의 == null은 파괴된 오브젝트도 잡는다)
                if (_attackers[i] != null && now - _lastHitTimes[i] > window)
                {
                    _attackers[i] = null;
                }

                if (_attackers[i] == attacker)
                {
                    slot = i;
                }

                if (_lastHitTimes[i] < _lastHitTimes[oldest])
                {
                    oldest = i;
                }
            }

            if (slot < 0)
            {
                slot = FindEmpty();
                if (slot < 0)
                {
                    slot = oldest;
                }
            }

            _attackers[slot] = attacker;
            _lastHitTimes[slot] = now;

            int count = CountAttackers();
            if (count >= 2)
            {
                GameEvents.RaiseComboHit(count);
            }

            return count;
        }

        /// <summary>
        /// 지금 attacker가 때리면 함께 세어질 다른 공격자 수 (연계 인정 시간 안). 기록은 바꾸지 않는다 (표시용 조회).
        /// remaining01: 그중 가장 늦게 끝나는 기록의 남은 시간 비율 (1 = 방금 맞음, 0 = 곧 끝남).
        /// </summary>
        public int CountOthers(GameObject attacker, out float remaining01)
        {
            remaining01 = 0f;
            CombatRulesData rules = _config != null ? _config.CombatRules : null;
            if (rules == null || rules.ComboWindowSeconds <= 0f)
            {
                return 0;
            }

            float now = Time.time;
            float window = rules.ComboWindowSeconds;
            int count = 0;
            for (int i = 0; i < MaxAttackers; i++)
            {
                if (_attackers[i] == null || _attackers[i] == attacker)
                {
                    continue;
                }

                float left = window - (now - _lastHitTimes[i]);
                if (left <= 0f)
                {
                    continue;
                }

                count++;
                remaining01 = Mathf.Max(remaining01, left / window);
            }

            return count;
        }

        private int FindEmpty()
        {
            for (int i = 0; i < MaxAttackers; i++)
            {
                if (_attackers[i] == null)
                {
                    return i;
                }
            }

            return -1;
        }

        private int CountAttackers()
        {
            int count = 0;
            for (int i = 0; i < MaxAttackers; i++)
            {
                if (_attackers[i] != null)
                {
                    count++;
                }
            }

            return count;
        }

        private void Clear()
        {
            for (int i = 0; i < MaxAttackers; i++)
            {
                _attackers[i] = null;
                _lastHitTimes[i] = float.NegativeInfinity;
            }
        }
    }
}
