using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 핑 버프 (11/26 기획 변경). 살아 있는 핑마다 파티(플레이어·동료)에게 미미한 버프를 주고, 받는 쪽 발밑에 핑 색 고리를 띄운다.
    /// - 이동 핑: 핑 쪽으로 움직이면 이동속도 증가 (도착하면 끝)
    /// - 위험 핑: 핑 근처에서 핑 반대쪽으로 움직이면 이동속도 증가
    /// - 방어 핑: 핑 공간 안에 있으면 받는 피해 감소
    /// - 공격 핑: 찍힌 적(바닥이면 찍은 지점)과 그 주변 무리가 파티에게 받는 피해 증가 (적 발밑에 노란 고리)
    /// 동료가 핑에 반응하는 행동은 그대로 두고 버프만 더한다. 이동속도는 PlayerMovement 배율(조종 중인 몸)과
    /// NavAgentMotor 배율(동료 몸)에 함께 걸어, 어느 쪽이 움직이든 같게 한다. 피해는 Health 수정자로 건다.
    /// 핑마다 버프가 생기는 범위를 바닥에 그린다 (DrawRanges, 11/26). 수치는 PingBuffData(가안). PingSystem이 켜질 때 붙인다.
    /// </summary>
    public sealed class PingBuffs : MonoBehaviour
    {
        private const int CircleSegments = 32;
        private const float GroundOffset = 0.06f;  // 연출값: 바닥과 겹쳐 깜빡이지 않게 띄우는 높이
        private const float RingRadius = 0.7f;     // 연출값
        private const float RingWidth = 0.07f;     // 연출값
        private const float MovingSpeed = 0.5f;    // 이보다 느리면 움직이지 않는 것으로 본다 (판정 여유값)
        private const float RangeWidth = 0.09f;    // 연출값: 버프 범위 선 굵기
        private const float RangeAlpha = 0.55f;    // 연출값: 버프 범위 선 진하기 (숨 쉬듯 0.6~1배로 오간다)
        private const float GuideWidth = 0.08f;    // 연출값: 이동 핑 안내 선 굵기

        private sealed class Member
        {
            public GameObject Object;
            public Health Health;
            public PlayerMovement Movement;
            public NavAgentMotor Motor;
            public Vector3 LastPosition;
            public bool Defended;
            public bool Sped;
            public LineRenderer Ring;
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
        private Material _lineMaterial;
        private readonly Dictionary<GameObject, Member> _members = new Dictionary<GameObject, Member>();
        private readonly List<GameObject> _gone = new List<GameObject>();
        private readonly AttackModifier _attackModifier = new AttackModifier();
        private readonly HashSet<Health> _marked = new HashSet<Health>();
        private readonly HashSet<Health> _nextMarked = new HashSet<Health>();
        private readonly Dictionary<Health, LineRenderer> _enemyRings = new Dictionary<Health, LineRenderer>();
        private readonly List<Health> _unmark = new List<Health>();
        private readonly Dictionary<Ping, LineRenderer> _ranges = new Dictionary<Ping, LineRenderer>();
        private readonly List<Ping> _endedRanges = new List<Ping>();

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
            DrawRanges();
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
            if (member.Ring != null)
            {
                Destroy(member.Ring.gameObject);
            }
        }

        private void UpdateMember(Member member, Vector3 position, Vector3 velocity)
        {
            bool alive = member.Health == null || member.Health.IsAlive;
            float speedBonus = 0f;
            bool defended = false;
            Color ringColor = default;
            bool moving = velocity.sqrMagnitude > MovingSpeed * MovingSpeed;
            Vector3 moveDir = moving ? velocity.normalized : Vector3.zero;

            IReadOnlyList<Ping> pings = PingBoard.Active;
            for (int i = 0; alive && i < pings.Count; i++)
            {
                Ping ping = pings[i];
                Vector3 toPing = ping.Position - position;
                toPing.y = 0f;
                switch (ping.Type)
                {
                    case PingType.Move:
                        // 내 몸에 찍힌 이동 핑(나에게 와)은 나 자신에게는 버프를 주지 않는다
                        if (moving && !IsTargetOf(ping, member.Object) && toPing.sqrMagnitude > _data.MoveArriveDistance * _data.MoveArriveDistance
                            && Vector3.Angle(moveDir, toPing) <= _data.MoveAngle && _data.MoveSpeedBonus > speedBonus)
                        {
                            speedBonus = _data.MoveSpeedBonus;
                            ringColor = PingNames.ColorOf(ping.Type);
                        }

                        break;
                    case PingType.Avoid:
                        if (moving && toPing.sqrMagnitude <= _data.AvoidRange * _data.AvoidRange
                            && Vector3.Angle(moveDir, -toPing) <= _data.AvoidAngle && _data.AvoidSpeedBonus > speedBonus)
                        {
                            speedBonus = _data.AvoidSpeedBonus;
                            ringColor = PingNames.ColorOf(ping.Type);
                        }

                        break;
                    case PingType.Defend:
                        float radius = DefendRadius(ping);
                        if (toPing.sqrMagnitude <= radius * radius)
                        {
                            defended = true;
                            if (speedBonus <= 0f)
                            {
                                ringColor = PingNames.ColorOf(ping.Type);
                            }
                        }

                        break;
                }
            }

            member.Defended = defended;
            SetSpeed(member, 1f + speedBonus);
            bool show = speedBonus > 0f || defended;
            if (show && member.Ring == null)
            {
                member.Ring = CreateRing("PingBuffRing");
            }

            if (member.Ring != null)
            {
                member.Ring.enabled = show;
                if (show)
                {
                    member.Ring.startColor = member.Ring.endColor = ringColor;
                    SetCircle(member.Ring, position, RingRadius);
                }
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
            IReadOnlyList<Ping> pings = PingBoard.Active;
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

                Vector3 center = ping.Position;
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
                    LineRenderer ring = CreateRing("PingAttackRing");
                    ring.startColor = ring.endColor = PingNames.ColorOf(PingType.Attack);
                    _enemyRings[health] = ring;
                }

                SetCircle(_enemyRings[health], health.transform.position, RingRadius * 1.3f);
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

            if (_enemyRings.TryGetValue(health, out LineRenderer ring))
            {
                if (ring != null)
                {
                    Destroy(ring.gameObject);
                }

                _enemyRings.Remove(health);
            }
        }

        // ---------------------------------------------------------------- 고리

        private float DefendRadius(Ping ping) => ping.Rule.ShowArea && ping.Rule.Leash > 0f ? ping.Rule.Leash : _data.DefendRadius;

        // ---------------------------------------------------------------- 버프 범위 표시 (11/26)

        // 핑마다 버프가 생기는 범위를 바닥에 그린다: 방어 = 지키는 원, 공격 = 무리로 보는 원, 위험 = 멀어지면 빨라지는 원,
        // 이동 = 조종 중인 캐릭터에서 핑까지 안내 선 (그 방향으로 가면 빨라진다). 방어 핑이 이미 지키는 범위를 그리면(ShowArea) 겹쳐 그리지 않는다
        private void DrawRanges()
        {
            float pulse = 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 3f);
            IReadOnlyList<Ping> pings = PingBoard.Active;
            for (int i = 0; i < pings.Count; i++)
            {
                Ping ping = pings[i];
                float radius = ping.Type switch
                {
                    PingType.Defend => ping.Rule.ShowArea ? 0f : DefendRadius(ping),
                    PingType.Attack => IsEnemyOrGround(ping.Kind) ? _data.AttackGroupRadius : 0f,
                    PingType.Avoid => _data.AvoidRange,
                    _ => 0f,
                };
                bool guide = ping.Type == PingType.Move && Party.HasPlayer && Party.Player.Object != null && !IsTargetOf(ping, Party.Player.Object);
                if (radius <= 0f && !guide)
                {
                    continue;
                }

                if (!_ranges.TryGetValue(ping, out LineRenderer line) || line == null)
                {
                    line = CreateRing("PingBuffRange");
                    line.widthMultiplier = guide ? GuideWidth : RangeWidth;
                    _ranges[ping] = line;
                }

                Color color = PingNames.ColorOf(ping.Type);
                color.a = RangeAlpha * pulse * Mathf.Lerp(0.4f, 1f, ping.Remaining(Time.time));
                line.startColor = line.endColor = color;
                if (guide)
                {
                    line.loop = false;
                    line.positionCount = 2;
                    line.SetPosition(0, Party.Player.Object.transform.position + Vector3.up * GroundOffset);
                    line.SetPosition(1, ping.Position + Vector3.up * GroundOffset);
                }
                else
                {
                    line.loop = true;
                    line.positionCount = CircleSegments;
                    SetCircle(line, ping.Position, radius);
                }
            }

            _endedRanges.Clear();
            foreach (KeyValuePair<Ping, LineRenderer> pair in _ranges)
            {
                bool alive = false;
                for (int i = 0; i < pings.Count && !alive; i++)
                {
                    alive = pings[i] == pair.Key;
                }

                if (!alive)
                {
                    _endedRanges.Add(pair.Key);
                }
            }

            foreach (Ping ended in _endedRanges)
            {
                if (_ranges[ended] != null)
                {
                    Destroy(_ranges[ended].gameObject);
                }

                _ranges.Remove(ended);
            }
        }

        private LineRenderer CreateRing(string ringName)
        {
            if (_lineMaterial == null)
            {
                var shader = Shader.Find("Sprites/Default");
                if (shader == null)
                {
                    shader = Shader.Find("Universal Render Pipeline/Unlit");
                }

                _lineMaterial = new Material(shader);
            }

            var go = new GameObject(ringName);
            go.transform.SetParent(transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = _lineMaterial;
            line.loop = true;
            line.useWorldSpace = true;
            line.widthMultiplier = RingWidth;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = CircleSegments;
            return line;
        }

        private static void SetCircle(LineRenderer line, Vector3 center, float radius)
        {
            for (int i = 0; i < CircleSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / CircleSegments;
                line.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * radius, GroundOffset, Mathf.Sin(angle) * radius));
            }
        }
    }
}
