using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 동료 점수 기록 (11/28 송재현, 11/29·11/30 계산 변경). 결과 화면(ResultScreen)이 판이 끝날 때 한 번 찾아 점수를 읽는다.
    /// - 지킴률: SampleInterval마다 파티 목록(Party.Members, 물리 쿼리 없음)의 동료를 돌며, 살아서 플레이어 곁에 있었는지(0~1)를 잰다.
    ///   동료가 맞은 뒤 DangerWindow 동안은 DangerWeight 배로 센다. 플레이어가 쓰러져 있는 동안은 재지 않는다.
    /// - 구출: 파티원 상태(IStatusReceiver.StatusChanged)에서 붙잡힘(Grabbed)이 풀린 순간, 조종 캐릭터가 아니고 살아 있으면 1회.
    /// - 쓰러짐: GameEvents.CompanionDowned 1회마다 1.
    /// 파티 목록은 처음과 동료가 합류할 때·플레이어가 되살아날 때 다시 훑어 새 파티원을 구독한다.
    /// Run 프리팹에 붙인다. 수치는 CompanionScoreData.
    /// </summary>
    public class CompanionScoreTracker : MonoBehaviour
    {
        [SerializeField] private CompanionScoreData _data;

        private sealed class Watched
        {
            public GameObject Body;
            public IStatusReceiver Status;
            public IHealth Health;
            public System.Action<StatusType, bool> OnStatus;
            public System.Action<DamageInfo, DamageResult> OnDamaged;
            public float LastHitTime = float.NegativeInfinity;
        }

        private readonly List<Watched> _watched = new();
        private float _sampleTimer;
        private float _guardSum;    // 가중치를 곱한 "곁에 살아 있음" 합
        private float _weightSum;   // 가중치 합

        /// <summary>이번 판에 동료가 한 명이라도 합류했는지. 아니면 동료 점수는 없다.</summary>
        public bool HadCompanions { get; private set; }

        /// <summary>도적에게 붙잡힌 동료를 구한 횟수.</summary>
        public int Rescues { get; private set; }

        /// <summary>동료가 쓰러진 횟수.</summary>
        public int Downs { get; private set; }

        /// <summary>동료가 살아서 곁에 있던 시간 비율 (0~1, 위험한 순간 가중). 잰 적이 없으면 1.</summary>
        public float GuardRatio => _weightSum > 0f ? _guardSum / _weightSum : 1f;

        /// <summary>동료 점수 (0~100). 동료가 없었거나 수치가 없으면 -1.</summary>
        public int Score
        {
            get
            {
                if (!HadCompanions || _data == null)
                {
                    return -1;
                }

                float score = GuardRatio * 100f + Rescues * _data.RescueBonus - Downs * _data.DownPenalty;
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
            for (int i = 0; i < _watched.Count; i++)
            {
                Watched w = _watched[i];
                if (w.Status != null)
                {
                    w.Status.StatusChanged -= w.OnStatus;
                }

                if (w.Health != null)
                {
                    w.Health.Damaged -= w.OnDamaged;
                }
            }

            _watched.Clear();
        }

        private void Start() => Scan();

        private void Update()
        {
            if (!HadCompanions || _data == null)
            {
                return;
            }

            _sampleTimer += Time.deltaTime;
            if (_sampleTimer < _data.SampleInterval)
            {
                return;
            }

            _sampleTimer = 0f;
            Sample();
        }

        // 동료마다 "살아서 곁에 있음"(0~1)을 가중치와 함께 더한다
        private void Sample()
        {
            if (!Party.HasPlayer || Party.Player.Object == null || Party.Player.Health == null || !Party.Player.Health.IsAlive)
            {
                return;   // 플레이어가 쓰러져 있는 동안은 지킬 수 없으니 재지 않는다
            }

            GameObject player = Party.Player.Object;
            Vector3 playerPos = player.transform.position;
            float now = Time.time;
            float span = Mathf.Max(0.01f, _data.AbandonRadius - _data.GuardRadius);
            for (int i = 0; i < _watched.Count; i++)
            {
                Watched w = _watched[i];
                if (w.Body == null || w.Body == player || w.Health == null)
                {
                    continue;   // 지금 조종 중인 캐릭터는 동료가 아니다
                }

                float guard = 0f;
                if (w.Health.IsAlive)
                {
                    float dist = Vector3.Distance(playerPos, w.Body.transform.position);
                    guard = 1f - Mathf.Clamp01((dist - _data.GuardRadius) / span);
                }

                float weight = now - w.LastHitTime <= _data.DangerWindow ? _data.DangerWeight : 1f;
                _guardSum += guard * weight;
                _weightSum += weight;
            }
        }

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
                if (body == null || IsWatched(body))
                {
                    continue;
                }

                var w = new Watched { Body = body, Status = members[i].Status, Health = members[i].Health };
                if (w.Status != null)
                {
                    w.OnStatus = (type, active) => OnStatusChanged(body, type, active);
                    w.Status.StatusChanged += w.OnStatus;
                }

                if (w.Health != null)
                {
                    w.OnDamaged = (info, result) => w.LastHitTime = Time.time;
                    w.Health.Damaged += w.OnDamaged;
                }

                _watched.Add(w);
            }
        }

        private bool IsWatched(GameObject body)
        {
            for (int i = 0; i < _watched.Count; i++)
            {
                if (_watched[i].Body == body)
                {
                    return true;
                }
            }

            return false;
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
