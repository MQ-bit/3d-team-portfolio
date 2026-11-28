using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 동료 점수 기록 (11/28 송재현). 한 판 동안 파티원이 받은 피해를 플레이어·동료로 나눠 센다.
    /// 결과 화면(ResultScreen)이 판이 끝날 때 한 번 찾아 동료 점수를 계산한다 (도움 횟수는 RunStats.ComboHits).
    /// - 파티 목록(Party.Members)을 처음과 동료가 합류할 때·플레이어가 되살아날 때 다시 훑어 새 파티원의 Health.Damaged를 구독한다 (물리 쿼리 없음).
    /// - 피해를 받은 순간 그 파티원이 조종 캐릭터였는지로 플레이어·동료를 가른다 (조종 전환에도 맞게).
    /// Run 프리팹에 붙인다. 수치는 CompanionScoreData.
    /// </summary>
    public class CompanionScoreTracker : MonoBehaviour
    {
        [SerializeField] private CompanionScoreData _data;

        private readonly Dictionary<Health, System.Action<DamageInfo, DamageResult>> _subscribed = new Dictionary<Health, System.Action<DamageInfo, DamageResult>>();
        private float _playerDamage;
        private float _companionDamage;

        /// <summary>이번 판에 동료가 한 명이라도 합류했는지. 아니면 동료 점수는 없다.</summary>
        public bool HadCompanions { get; private set; }

        /// <summary>파티 전체가 받은 피해 중 동료가 받은 비율 (0~1).</summary>
        public float CompanionHitRatio
        {
            get
            {
                float total = _playerDamage + _companionDamage;
                return total > 0f ? _companionDamage / total : 0f;
            }
        }

        /// <summary>동료 점수 (0~100). 동료가 없었거나 수치가 없으면 -1.</summary>
        public int Score(int assists)
        {
            if (!HadCompanions || _data == null)
            {
                return -1;
            }

            float assist = Mathf.Clamp01(Mathf.Max(0, assists) / (float)_data.AssistTarget) * _data.AssistWeight;
            float survival = (1f - CompanionHitRatio) * _data.HitWeight;
            return Mathf.Clamp(Mathf.RoundToInt(assist + survival), 0, 100);
        }

        private void OnEnable()
        {
            GameEvents.CompanionJoined += OnJoined;
            GameEvents.PlayerRespawned += Scan;
        }

        private void OnDisable()
        {
            GameEvents.CompanionJoined -= OnJoined;
            GameEvents.PlayerRespawned -= Scan;
            foreach (KeyValuePair<Health, System.Action<DamageInfo, DamageResult>> pair in _subscribed)
            {
                if (pair.Key != null)
                {
                    pair.Key.Damaged -= pair.Value;
                }
            }

            _subscribed.Clear();
        }

        private void Start() => Scan();

        private void OnJoined(ClassType classType)
        {
            HadCompanions = true;
            Scan();
        }

        private void Scan()
        {
            IReadOnlyList<PartyMember> members = Party.Members;
            for (int i = 0; i < members.Count; i++)
            {
                GameObject body = members[i].Object;
                if (body == null || !body.TryGetComponent(out Health health) || _subscribed.ContainsKey(health))
                {
                    continue;
                }

                System.Action<DamageInfo, DamageResult> handler = (info, result) => OnDamaged(body, result);
                health.Damaged += handler;
                _subscribed.Add(health, handler);
            }
        }

        private void OnDamaged(GameObject body, DamageResult result)
        {
            if (!result.Accepted || result.AppliedAmount <= 0f)
            {
                return;
            }

            if (Party.HasPlayer && Party.Player.Object == body)
            {
                _playerDamage += result.AppliedAmount;
            }
            else
            {
                _companionDamage += result.AppliedAmount;
            }
        }
    }
}
