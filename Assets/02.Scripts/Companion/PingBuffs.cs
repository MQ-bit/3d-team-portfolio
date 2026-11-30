using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 핑 버프 (11/26 기획 변경). 살아 있는 핑마다 파티(플레이어·동료)에게 미미한 버프를 주고, 받는 쪽에 상태 효과를 건다.
    /// - 이동 핑: 핑 쪽으로 움직이면 이동속도 증가 (도착하면 끝)
    /// - 위험 핑: 핑 근처에서 핑 반대쪽으로 움직이면 이동속도 증가
    /// - 방어 핑: 핑 공간 안에 있으면 받는 피해 감소
    /// - 공격 핑: 찍힌 적(바닥이면 찍은 지점)과 그 주변 무리가 파티에게 받는 피해 증가 (적 발밑에 노란 고리)
    /// 동료가 핑에 반응하는 행동은 그대로 두고 버프만 더한다. 이동속도는 PlayerMovement 배율(조종 중인 몸)과
    /// NavAgentMotor 배율(동료 몸)에 함께 걸어, 어느 쪽이 움직이든 같게 한다. 피해는 Health 수정자로 건다.
    /// 수치는 PingBuffData(가안). PingSystem이 켜질 때 붙인다.
    /// 버프가 걸려 있는 동안 PingBuffData의 StatusDef를 상태 효과로 건다 (출처 = 이 오브젝트, 무기한). 발밑 고리 연출은 StatusDef의
    /// 유지 연출(PingRingVfx)이 맡는다. 속도 배율과 피해 수정자는 여기서 그대로 적용한다 (상태 효과 안내 문서의 동료·핑 항목).
    /// </summary>
    public sealed class PingBuffs : MonoBehaviour
    {
        private const float MovingSpeed = 0.5f;    // 이보다 느리면 움직이지 않는 것으로 본다 (판정 여유값)

        private sealed class Member
        {
            public GameObject Object;
            public Health Health;
            public PlayerMovement Movement;
            public NavAgentMotor Motor;
            public StatusReceiver Status;   // 연출·확인용. 없으면(프로토타입 수신기 등) 효과만 적용하고 고리는 없다
            public Vector3 LastPosition;
            public bool Defended;
            public bool Sped;
            public DefendModifier Modifier;
        }

        // 방어 공간 안이면 받는 피해를 줄인다
        private sealed class DefendModifier : IDamageModifier
        {
            public Member Owner;
            public float Reduction;

            public float Modify(in DamageInfo info, float amount) => Owner.Defended ? amount * (1f - Reduction) : amount;
        }

        // 공격 핑이 붙은 적이 파티에게 받는 피해를 늘린다
        private sealed class AttackModifier : IDamageModifier
        {
            public float Bonus;

            public float Modify(in DamageInfo info, float amount) =>
                info.AttackerTeam == Team.Player && IsPartyAttacker(info.Attacker) ? amount * (1f + Bonus) : amount;
        }

        private PingBuffData _data;
        private readonly Dictionary<GameObject, Member> _members = new Dictionary<GameObject, Member>();
        private readonly List<GameObject> _gone = new List<GameObject>();
        private readonly AttackModifier _attackModifier = new AttackModifier();
        private readonly HashSet<Health> _marked = new HashSet<Health>();
        private readonly HashSet<Health> _nextMarked = new HashSet<Health>();
        private readonly Dictionary<Health, StatusReceiver> _enemyStatus = new Dictionary<Health, StatusReceiver>();
        private readonly List<Health> _unmark = new List<Health>();

        public void Init(PingBuffData data)
        {
            _data = data;
            _attackModifier.Bonus = data.AttackDamageBonus;
        }

        private void Update()
        {
            if (_data == null)
            {
                return;
            }

            SyncMembers();
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            foreach (Member member in _members.Values)
            {
                Vector3 position = member.Object.transform.position;
                Vector3 velocity = (position - member.LastPosition) / dt;
                member.LastPosition = position;
                velocity.y = 0f;
                UpdateMember(member, position, velocity);
            }

            UpdateAttackMarks();
        }

        private void OnDisable()
        {
            foreach (Member member in _members.Values)
            {
                Release(member);
            }

            _members.Clear();
            foreach (Health health in _marked)
            {
                Unmark(health);
            }

            _marked.Clear();
        }

        // ---------------------------------------------------------------- 파티

        private void SyncMembers()
        {
            IReadOnlyList<PartyMember> party = Party.Members;
            for (int i = 0; i < party.Count; i++)
            {
                GameObject obj = party[i].Object;
                if (obj == null || _members.ContainsKey(obj))
                {
                    continue;
                }

                var member = new Member
                {
                    Object = obj,
                    Health = party[i].Health as Health,
                    Movement = obj.GetComponent<PlayerMovement>(),
                    Motor = obj.GetComponent<NavAgentMotor>(),
                    Status = obj.GetComponent<StatusReceiver>(),
                    LastPosition = obj.transform.position,
                };
                member.Modifier = new DefendModifier { Owner = member, Reduction = _data.DefendDamageReduction };
                if (member.Health != null)
                {
                    member.Health.AddModifier(member.Modifier);
                }

                _members.Add(obj, member);
            }

            _gone.Clear();
            foreach (KeyValuePair<GameObject, Member> pair in _members)
            {
                if (pair.Key == null || !IsInParty(pair.Key))
                {
                    _gone.Add(pair.Key);
                }
            }

            foreach (GameObject obj in _gone)
            {
                Release(_members[obj]);
                _members.Remove(obj);
            }
        }

        /// <summary>합류한 동료가 한 명이라도 있는지 (쓰러진 동료 포함). 없으면 핑 버프와 방어 범위 원을 띄우지 않는다.</summary>
        public static bool HasCompanion()
        {
            IReadOnlyList<PartyMember> party = Party.Members;
            for (int i = 0; i < party.Count; i++)
            {
                if (!party[i].IsPlayer && party[i].Object != null)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsInParty(GameObject obj)
        {
            IReadOnlyList<PartyMember> party = Party.Members;
            for (int i = 0; i < party.Count; i++)
            {
                if (party[i].Object == obj)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsPartyAttacker(GameObject attacker)
        {
            if (attacker == null)
            {
                return false;
            }

            IReadOnlyList<PartyMember> party = Party.Members;
            for (int i = 0; i < party.Count; i++)
            {
                GameObject obj = party[i].Object;
                if (obj != null && (attacker == obj || attacker.transform.IsChildOf(obj.transform)))
                {
                    return true;
                }
            }

            return false;
        }

        private void Release(Member member)
        {
            if (member.Health != null)
            {
                member.Health.RemoveModifier(member.Modifier);
            }

            SetSpeed(member, 1f);
            SetStatus(member.Status, _data.MoveStatus, false);
            SetStatus(member.Status, _data.AvoidStatus, false);
            SetStatus(member.Status, _data.DefendStatus, false);
        }

        private void UpdateMember(Member member, Vector3 position, Vector3 velocity)
        {
            // 핑은 동료에게 내리는 지시라서, 합류한 동료가 없으면 버프를 주지 않는다
            bool alive = (member.Health == null || member.Health.IsAlive) && HasCompanion();
            float speedBonus = 0f;
            bool defended = false;
            StatusDef speedStatus = null;
            bool moving = velocity.sqrMagnitude > MovingSpeed * MovingSpeed;
            Vector3 moveDir = moving ? velocity.normalized : Vector3.zero;

            IReadOnlyList<Ping> pings = PingBoard.Active;
            for (int i = 0; alive && i < pings.Count; i++)
            {
                Ping ping = pings[i];
                Vector3 toPing = ping.Point - position;   // 바닥 공간과 같게 찍은 땅 자리 기준 (대상을 따라가지 않는다)
                toPing.y = 0f;
                switch (ping.Type)
                {
                    case PingType.Move:
                        // 내 몸에 찍힌 이동 핑(나에게 와)은 나 자신에게는 버프를 주지 않는다
                        if (moving && !IsTargetOf(ping, member.Object) && toPing.sqrMagnitude > _data.MoveArriveDistance * _data.MoveArriveDistance
                            && Vector3.Angle(moveDir, toPing) <= _data.MoveAngle && _data.MoveSpeedBonus > speedBonus)
                        {
                            speedBonus = _data.MoveSpeedBonus;
                            speedStatus = _data.MoveStatus;
                        }

                        break;
                    case PingType.Avoid:
                        if (moving && toPing.sqrMagnitude <= _data.AvoidRange * _data.AvoidRange
                            && Vector3.Angle(moveDir, -toPing) <= _data.AvoidAngle && _data.AvoidSpeedBonus > speedBonus)
                        {
                            speedBonus = _data.AvoidSpeedBonus;
                            speedStatus = _data.AvoidStatus;
                        }

                        break;
                    case PingType.Defend:
                        float radius = ping.Rule.ShowArea && ping.Rule.Leash > 0f ? ping.Rule.Leash : _data.DefendRadius;
                        if (toPing.sqrMagnitude <= radius * radius)
                        {
                            defended = true;
                        }

                        break;
                }
            }

            member.Defended = defended;
            SetSpeed(member, 1f + speedBonus);
            SetStatus(member.Status, _data.MoveStatus, speedStatus == _data.MoveStatus && speedStatus != null);
            SetStatus(member.Status, _data.AvoidStatus, speedStatus == _data.AvoidStatus && speedStatus != null);
            SetStatus(member.Status, _data.DefendStatus, defended);
        }

        // 걸려 있어야 하는데 없으면 걸고, 아니면 푼다. 수신기가 사망·비활성화로 효과를 지워도 다음 프레임에 다시 맞춘다
        private void SetStatus(StatusReceiver status, StatusDef def, bool wanted)
        {
            if (status == null || def == null || wanted == status.Has(def))
            {
                return;
            }

            if (wanted)
            {
                status.Apply(new StatusEffect(def, 0f, gameObject));
            }
            else
            {
                status.Remove(def, gameObject);
            }
        }

        private static bool IsTargetOf(Ping ping, GameObject obj) =>
            ping.HasTarget && ping.Target.PingTransform != null && ping.Target.PingTransform.gameObject == obj;

        private void SetSpeed(Member member, float scale)
        {
            bool changed = !Mathf.Approximately(scale, 1f);
            if (changed == member.Sped && !changed)
            {
                return;
            }

            member.Sped = changed;
            if (member.Movement != null)
            {
                if (changed)
                {
                    member.Movement.SetSpeedScale(this, scale);
                }
                else
                {
                    member.Movement.ClearSpeedScale(this);
                }
            }

            if (member.Motor != null)
            {
                member.Motor.BuffMultiplier = scale;
            }
        }

        // ---------------------------------------------------------------- 공격 핑 (적)

        private void UpdateAttackMarks()
        {
            _nextMarked.Clear();
            IReadOnlyList<Ping> pings = HasCompanion() ? PingBoard.Active : System.Array.Empty<Ping>();
            IReadOnlyList<ICompanionThreat> threats = CombatRegistry.Threats;
            float radiusSqr = _data.AttackGroupRadius * _data.AttackGroupRadius;
            for (int i = 0; i < pings.Count; i++)
            {
                Ping ping = pings[i];
                if (ping.Type != PingType.Attack || !IsEnemyOrGround(ping.Kind))
                {
                    continue;
                }

                if (ping.Target is ICompanionThreat pinged && CombatRegistry.IsAlive(pinged) && pinged.Health is Health pingedHealth)
                {
                    _nextMarked.Add(pingedHealth);
                }

                Vector3 center = ping.Point;   // 찍은 땅 자리의 무리 (바닥 공간과 같다)
                for (int t = 0; t < threats.Count; t++)
                {
                    ICompanionThreat threat = threats[t];
                    if (CombatRegistry.IsAlive(threat) && threat.Health is Health health
                        && CombatRegistry.FlatSqr(threat.PingTransform.position - center) <= radiusSqr)
                    {
                        _nextMarked.Add(health);
                    }
                }
            }

            _unmark.Clear();
            foreach (Health health in _marked)
            {
                if (health == null || !health.IsAlive || !_nextMarked.Contains(health))
                {
                    _unmark.Add(health);
                }
            }

            foreach (Health health in _unmark)
            {
                Unmark(health);
                _marked.Remove(health);
            }

            foreach (Health health in _nextMarked)
            {
                if (health == null || !health.IsAlive)
                {
                    continue;
                }

                if (_marked.Add(health))
                {
                    health.AddModifier(_attackModifier);
                    _enemyStatus[health] = health.GetComponent<StatusReceiver>();
                }

                SetStatus(_enemyStatus[health], _data.AttackStatus, true);
            }
        }

        private static bool IsEnemyOrGround(PingTargetKind kind) =>
            kind == PingTargetKind.Ground || kind == PingTargetKind.Minion || kind == PingTargetKind.Brute || kind == PingTargetKind.Rogue;

        private void Unmark(Health health)
        {
            if (health != null)
            {
                health.RemoveModifier(_attackModifier);
            }

            if (_enemyStatus.TryGetValue(health, out StatusReceiver status))
            {
                SetStatus(status, _data.AttackStatus, false);
                _enemyStatus.Remove(health);
            }
        }
    }
}
