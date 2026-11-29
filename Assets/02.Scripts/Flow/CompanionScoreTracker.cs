using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 동료 점수 기록 (11/28 송재현, 11/29 계산 변경). 한 판 동안 도적에게 붙잡힌 동료를 구한 횟수와 동료가 쓰러진 횟수를 센다.
    /// 결과 화면(ResultScreen)이 판이 끝날 때 한 번 찾아 동료 점수를 계산한다.
    /// - 구출: 파티원의 상태(IStatusReceiver.StatusChanged)에서 붙잡힘(Grabbed)이 풀린 순간, 그 파티원이 조종 캐릭터가 아니고 살아 있으면 1회.
    ///   파티 목록(Party.Members)을 처음과 동료가 합류할 때·플레이어가 되살아날 때 다시 훑어 새 파티원을 구독한다 (물리 쿼리 없음).
    /// - 쓰러짐: GameEvents.CompanionDowned 1회마다 1.
    /// Run 프리팹에 붙인다. 수치는 CompanionScoreData.
    /// </summary>
    public class CompanionScoreTracker : MonoBehaviour
    {
        [SerializeField] private CompanionScoreData _data;

        private readonly Dictionary<IStatusReceiver, (GameObject body, System.Action<StatusType, bool> handler)> _subscribed = new();

        /// <summary>이번 판에 동료가 한 명이라도 합류했는지. 아니면 동료 점수는 없다.</summary>
        public bool HadCompanions { get; private set; }

        /// <summary>도적에게 붙잡힌 동료를 구한 횟수.</summary>
        public int Rescues { get; private set; }

        /// <summary>동료가 쓰러진 횟수.</summary>
        public int Downs { get; private set; }

        /// <summary>동료 점수 (0~100). 동료가 없었거나 수치가 없으면 -1.</summary>
        public int Score
        {
            get
            {
                if (!HadCompanions || _data == null)
                {
                    return -1;
                }

                float score = _data.BaseScore + Rescues * _data.RescueBonus - Downs * _data.DownPenalty;
                return Mathf.Clamp(Mathf.RoundToInt(score), 0, 100);
            }
        }

        private void OnEnable()
        {
            GameEvents.CompanionJoined += OnJoined;
            GameEvents.CompanionDowned += OnDowned;
            GameEvents.PlayerRespawned += Scan;
        }

        private void OnDisable()
        {
            GameEvents.CompanionJoined -= OnJoined;
            GameEvents.CompanionDowned -= OnDowned;
            GameEvents.PlayerRespawned -= Scan;
            foreach (KeyValuePair<IStatusReceiver, (GameObject body, System.Action<StatusType, bool> handler)> pair in _subscribed)
            {
                if (pair.Key != null)
                {
                    pair.Key.StatusChanged -= pair.Value.handler;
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

        private void OnDowned(ClassType classType) => Downs++;

        private void Scan()
        {
            IReadOnlyList<PartyMember> members = Party.Members;
            for (int i = 0; i < members.Count; i++)
            {
                GameObject body = members[i].Object;
                IStatusReceiver status = members[i].Status;
                if (body == null || status == null || _subscribed.ContainsKey(status))
                {
                    continue;
                }

                System.Action<StatusType, bool> handler = (type, active) => OnStatusChanged(body, type, active);
                status.StatusChanged += handler;
                _subscribed.Add(status, (body, handler));
            }
        }

        // 붙잡힘이 풀린 순간: 조종 캐릭터가 아닌 살아 있는 파티원이면 구출 1회
        private void OnStatusChanged(GameObject body, StatusType type, bool active)
        {
            if (type != StatusType.Grabbed || active || body == null)
            {
                return;
            }

            if (Party.HasPlayer && Party.Player.Object == body)
            {
                return;   // 플레이어가 스스로 뿌리친 것은 동료 구출이 아니다
            }

            if (body.TryGetComponent(out Health health) && !health.IsAlive)
            {
                return;   // 붙잡힌 채 쓰러졌다
            }

            Rescues++;
        }
    }
}
