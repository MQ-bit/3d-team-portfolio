using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 동료 점수 기록 (11/28 송재현, 11/29·11/30 계산 변경). 결과 화면(ResultScreen)이 판이 끝날 때 한 번 찾아 점수를 읽는다.
    /// - 도움률: 동료 체력(IHealth.Damaged)에서 적에게 맞은 순간 그 적을 "위험" 목록에 올리고 그 적의 체력을 잠시 구독한다.
    ///   HelpWindow 안에 플레이어(Party.Player.Object)가 그 적을 때리면 도움 1, 못 때리면 놓침 1. 그 사이 적이 죽으면 세지 않는다.
    ///   같은 적은 위험 목록에 한 번만 오른다 (판정이 끝나면 다시 오를 수 있다). 플레이어가 쓰러져 있을 때 맞은 것은 세지 않는다.
    /// - 구출: 파티원 상태(IStatusReceiver.StatusChanged)에서 붙잡힘(Grabbed)이 풀린 순간, 조종 캐릭터가 아니고 살아 있으면 1회.
    /// - 쓰러짐: GameEvents.CompanionDowned 1회마다 1.
    /// 파티 목록(Party.Members, 물리 쿼리 없음)은 처음과 동료가 합류할 때·플레이어가 되살아날 때 다시 훑어 새 파티원을 구독한다.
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
        }

        // 동료를 때린 적 하나. 플레이어가 HelpWindow 안에 때리는지 지켜본다
        private sealed class Danger
        {
            public IHealth Enemy;
            public float Until;
            public bool Helped;
            public System.Action<DamageInfo, DamageResult> OnEnemyDamaged;
        }

        private readonly List<Watched> _watched = new();
        private readonly List<Danger> _dangers = new();

        /// <summary>이번 판에 동료가 한 명이라도 합류했는지. 아니면 동료 점수는 없다.</summary>
        public bool HadCompanions { get; private set; }

        /// <summary>적이 동료를 때렸을 때 플레이어가 그 적을 때려 준 횟수.</summary>
        public int Helps { get; private set; }

        /// <summary>적이 동료를 때렸는데 플레이어가 그 적을 때리지 않은 횟수.</summary>
        public int Misses { get; private set; }

        /// <summary>도적에게 붙잡힌 동료를 구한 횟수.</summary>
        public int Rescues { get; private set; }

        /// <summary>동료가 쓰러진 횟수.</summary>
        public int Downs { get; private set; }

        /// <summary>도움률 (0~1). 위험한 순간이 없었으면 1.</summary>
        public float HelpRatio => Helps + Misses > 0 ? (float)Helps / (Helps + Misses) : 1f;

        /// <summary>동료 점수 (0~100). 동료가 없었거나 수치가 없으면 -1.</summary>
        public int Score
        {
            get
            {
                if (!HadCompanions || _data == null)
                {
                    return -1;
                }

                float score = HelpRatio * 100f + Rescues * _data.RescueBonus - Downs * _data.DownPenalty;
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
            for (int i = _dangers.Count - 1; i >= 0; i--)
            {
                CloseDanger(i);
            }
        }

        private void Start() => Scan();

        // 판정 시간이 끝난 위험을 닫는다: 도왔으면 도움, 적이 이미 죽었으면 세지 않음, 아니면 놓침
        private void Update()
        {
            float now = Time.time;
            for (int i = _dangers.Count - 1; i >= 0; i--)
            {
                Danger d = _dangers[i];
                if (d.Helped)
                {
                    Helps++;
                    CloseDanger(i);
                }
                else if (d.Enemy == null || !d.Enemy.IsAlive)
                {
                    CloseDanger(i);   // 동료가 잡았거나 다른 이유로 죽었다
                }
                else if (now >= d.Until)
                {
                    Misses++;
                    CloseDanger(i);
                }
            }
        }

        private void CloseDanger(int index)
        {
            Danger d = _dangers[index];
            if (d.Enemy != null)
            {
                d.Enemy.Damaged -= d.OnEnemyDamaged;
            }

            _dangers.RemoveAt(index);
        }

        // 동료가 적에게 맞았다: 그 적을 위험 목록에 올린다
        private void OnCompanionDamaged(GameObject body, in DamageInfo info, in DamageResult result)
        {
            if (!result.Accepted || info.AttackerTeam != Team.Enemy || info.Attacker == null || _data == null)
            {
                return;
            }

            if (!Party.HasPlayer || Party.Player.Object == null || Party.Player.Object == body
                || Party.Player.Health == null || !Party.Player.Health.IsAlive)
            {
                return;   // 지금 조종 중인 캐릭터가 맞은 것이거나, 플레이어가 쓰러져 있어 도울 수 없다
            }

            IHealth enemy = info.Attacker.GetComponentInParent<IHealth>();
            if (enemy == null || !enemy.IsAlive)
            {
                return;
            }

            for (int i = 0; i < _dangers.Count; i++)
            {
                if (_dangers[i].Enemy == enemy)
                {
                    return;   // 이미 지켜보는 적
                }
            }

            var d = new Danger { Enemy = enemy, Until = Time.time + _data.HelpWindow };
            d.OnEnemyDamaged = (hit, res) =>
            {
                if (res.Accepted && Party.HasPlayer && hit.Attacker != null && hit.Attacker == Party.Player.Object)
                {
                    d.Helped = true;
                }
            };
            enemy.Damaged += d.OnEnemyDamaged;
            _dangers.Add(d);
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
                    w.OnDamaged = (info, result) => OnCompanionDamaged(body, info, result);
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
