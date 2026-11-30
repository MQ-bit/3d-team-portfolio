using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>찍힌 핑 하나. 시간 감쇠와 대상 위치를 계산한다.</summary>
    public sealed class Ping
    {
        public int Id;
        public PingType Type;
        public PingTargetKind Kind;
        public PingRule Rule;
        public Vector3 Point;
        public IPingTarget Target;
        public float CreatedTime;
        public float SafeSince = -1f;   // TargetSafe 판정용

        public PingCategory Category => PingNames.CategoryOf(Type);

        public bool HasTarget => Target != null && (Target as UnityEngine.Object) != null;

        public bool TargetAlive => HasTarget && Target.IsPingAlive;

        public Vector3 Position => HasTarget ? Target.PingTransform.position : Point;

        public string TargetName => HasTarget ? Target.PingName : "";

        public string PlayerLine => string.Format(Rule.PlayerLine, TargetName);

        /// <summary>반응할 동료가 없을 때 플레이어 혼잣말. 따로 정하지 않았으면 PlayerLine.</summary>
        public string SoloLine => string.Format(Rule.SoloLine ?? Rule.PlayerLine, TargetName);

        public float Age(float now) => now - CreatedTime;

        /// <summary>
        /// 시간 감쇠 T(t) × 강도: 처음 Hold초는 1, 그 뒤 Duration까지 코사인으로 0까지 내려간다 (기획 정리 Q3·Q4).
        /// </summary>
        public float Strength(float now)
        {
            float t = Age(now);
            float hold = Rule.Hold;
            float duration = Mathf.Max(Rule.Duration, hold + 0.01f);
            float decay;
            if (t <= hold)
                decay = 1f;
            else if (t >= duration)
                decay = 0f;
            else
                decay = 0.5f * (1f + Mathf.Cos(Mathf.PI * (t - hold) / (duration - hold)));

            return decay * Rule.Strength;
        }

        /// <summary>남은 수명 비율 (마커 링 크기에 쓴다).</summary>
        public float Remaining(float now)
        {
            return Mathf.Clamp01(1f - Age(now) / Mathf.Max(Rule.Duration, 0.01f));
        }
    }

    /// <summary>
    /// 찍힌 핑 목록. 행동 핑은 1개(새 핑이 이전 핑을 대체), 구역 핑은 2개까지 함께 유지한다 (기획 정리 4.1).
    /// 같은 핑을 다시 찍으면 시간을 처음으로 되돌린다 (꾸준히 지시하는 것은 실력이다).
    /// 대신 롤처럼 연타를 막는다: 핑은 MaxCharges번 충전되어 있고 ChargeSeconds(실제 시간)마다 1번 다시 찬다.
    /// 수치는 CombatRulesData에서 읽는다. PingSystem이 켜질 때 Configure로 넘겨준다.
    /// 다 쓰면 다시 찰 때까지 핑 키를 눌러도 휠이 열리지 않는다 (휠 슬로우 남용도 함께 막힌다).
    /// </summary>
    public static class PingBoard
    {
        private static readonly List<Ping> ActivePings = new List<Ping>();
        private static CombatRulesData _rules;
        private static int _nextId;
        private static float _charges;
        private static float _chargesUpdatedAt;

        public static int MaxAreaPings => _rules.MaxAreaPings;
        public static float MergeDistance => _rules.PingMergeDistance;
        public static float ConflictDistance => _rules.PingConflictDistance;   // 이 안에 찍힌 다른 종류의 핑은 덮어쓴다
        public static int MaxCharges => _rules != null ? _rules.PingMaxCharges : 0;
        public static float ChargeSeconds => _rules.PingChargeSeconds;

        /// <summary>핑 수치를 넘기고 판을 새로 시작한다. PingSystem이 켜질 때 부른다.</summary>
        public static void Configure(CombatRulesData rules)
        {
            _rules = rules;
            Clear();
        }

        public static IReadOnlyList<Ping> Active => ActivePings;

        /// <summary>지금 찍을 수 있는 핑 수 (소수점 = 다음 충전까지 진행도).</summary>
        public static float Charges
        {
            get
            {
                UpdateCharges();
                return _charges;
            }
        }

        /// <summary>핑을 다 써서 찍을 수 없음. float = 다음 1번이 찰 때까지 남은 초.</summary>
        public static event Action<float> OutOfCharges;

        /// <summary>찍을 수 있으면 true. 못 찍으면 OutOfCharges를 알린다 (핑 키를 누르는 순간 PingSystem.CanIssue로 불린다).</summary>
        public static bool CheckCharge()
        {
            if (_rules == null)
                return false;

            UpdateCharges();
            if (_charges >= 1f)
                return true;

            OutOfCharges?.Invoke((1f - _charges) * ChargeSeconds);
            return false;
        }

        private static void UpdateCharges()
        {
            float now = Time.unscaledTime;
            _charges = Mathf.Min(MaxCharges, _charges + (now - _chargesUpdatedAt) / ChargeSeconds);
            _chargesUpdatedAt = now;
        }

        /// <summary>새 핑이 찍힘 (합쳐진 경우는 제외).</summary>
        public static event Action<Ping> Issued;
        /// <summary>핑이 끝남. bool = 목표를 이뤄서 끝났는지.</summary>
        public static event Action<Ping, bool> Ended;
        /// <summary>의미 없는 조합이라 찍히지 않음.</summary>
        public static event Action<PingType, PingTargetKind, PingRule, Vector3> Rejected;
        /// <summary>같은 핑을 다시 찍어 시간이 처음으로 돌아감.</summary>
        public static event Action<Ping> Refreshed;

        public static Ping Issue(PingType type, Vector3 point, IPingTarget target, PingTargetKind kind, float now)
        {
            // 의미 없는 핑·다시 찍기도 1번으로 센다 (연타 방지)
            if (!CheckCharge())
                return null;

            _charges -= 1f;
            PingRule rule = PingRules.Get(type, kind);
            if (!rule.Meaningful)
            {
                Rejected?.Invoke(type, kind, rule, point);
                return null;
            }

            // 같은 핑이 이미 찍혀 있으면 새로 만들지 않고 시간만 처음으로 되돌린다
            for (int i = 0; i < ActivePings.Count; i++)
            {
                Ping existing = ActivePings[i];
                if (existing.Type != type || existing.Kind != kind)
                    continue;

                bool sameTarget = target != null && existing.Target == target;
                bool samePoint = target == null && !existing.HasTarget
                    && CombatRegistry.FlatSqr(existing.Point - point) <= MergeDistance * MergeDistance;
                if (sameTarget || samePoint)
                {
                    existing.CreatedTime = now;
                    existing.SafeSince = -1f;
                    // 공통 이벤트: 다시 찍어 갱신한 것도 PingIssued로 알린다 (공통 인터페이스 13장)
                    GameEvents.RaisePingIssued(ToInfo(existing));
                    Refreshed?.Invoke(existing);
                    return existing;
                }
            }

            // 같은 곳(같은 대상, 또는 위치가 겹침)에 찍힌 다른 종류의 핑은 새 핑이 덮어쓴다.
            // 예: Brute에 공격 → 같은 Brute에 회피면 공격이 지워진다 (두 지시 사이에서 헤매지 않게)
            Vector3 newPosition = target != null && (target as UnityEngine.Object) != null ? target.PingTransform.position : point;
            for (int i = ActivePings.Count - 1; i >= 0; i--)
            {
                if (Conflicts(ActivePings[i], type, kind, rule, target, newPosition))
                    End(ActivePings[i], false);
            }

            var ping = new Ping
            {
                Id = ++_nextId,
                Type = type,
                Kind = kind,
                Rule = rule,
                Point = point,
                Target = target,
                CreatedTime = now,
            };

            if (ping.Category == PingCategory.Action)
            {
                for (int i = ActivePings.Count - 1; i >= 0; i--)
                {
                    if (ActivePings[i].Category == PingCategory.Action)
                        End(ActivePings[i], false);
                }
            }
            else
            {
                int areaCount = 0;
                Ping oldest = null;
                foreach (Ping existing in ActivePings)
                {
                    if (existing.Category != PingCategory.Area)
                        continue;

                    areaCount++;
                    if (oldest == null || existing.CreatedTime < oldest.CreatedTime)
                        oldest = existing;
                }

                if (areaCount >= MaxAreaPings && oldest != null)
                    End(oldest, false);
            }

            ActivePings.Add(ping);
            GameEvents.RaisePingIssued(ToInfo(ping));
            Issued?.Invoke(ping);

            // 들을 동료가 없으면(구출 전·모두 쓰러짐) 혼잣말만 하고 바로 끝낸다.
            // 남겨 두면 지속 시간 동안 바닥 표시가 남고, 그 사이 동료가 합류·부활하면 버프가 걸린다 (11/30)
            if (!HasListener())
            {
                End(ping, false);
            }

            return ping;
        }

        /// <summary>핑에 반응할 수 있는 동료(살아 있고 움직일 수 있는)가 한 명이라도 있는지.</summary>
        public static bool HasListener()
        {
            foreach (CompanionBrain companion in CompanionBrain.All)
            {
                if (companion.IsAvailable)
                {
                    return true;
                }
            }

            return false;
        }

        public static void End(Ping ping, bool completed)
        {
            if (!ActivePings.Remove(ping))
                return;

            GameEvents.RaisePingRemoved(ping.Id);
            Ended?.Invoke(ping, completed);
        }

        /// <summary>공통 이벤트로 내보내는 공개 정보 (바닥 마커·효과음·따르는 핑 아이콘이 쓴다).</summary>
        public static PingInfo ToInfo(Ping ping)
        {
            GameObject target = ping.HasTarget ? ping.Target.PingTransform.gameObject : null;
            return new PingInfo(ping.Id, ping.Type, ping.Point, target);
        }

        /// <summary>
        /// 이미 있는 핑과 새 핑이 같은 곳을 가리키는 다른 종류인가.
        /// 같은 대상이면 항상 겹친다. 동료·플레이어에 붙은 핑("조심해", "나 지켜" 등)은 사람에 대한 지시라 같은 대상일 때만 겹친다.
        /// 그 밖에는 ConflictDistance 안이거나, 회피 핑의 반경이 상대 위치를 덮으면 겹친다.
        /// </summary>
        private static bool Conflicts(Ping existing, PingType type, PingTargetKind kind, PingRule rule, IPingTarget target, Vector3 position)
        {
            if (existing.Type == type)
                return false;   // 같은 종류는 위의 합치기와 행동·구역 규칙이 처리한다

            if (target != null && existing.Target == target)
                return true;

            if (IsPersonal(kind) || IsPersonal(existing.Kind))
                return false;

            float reach = ConflictDistance;
            if (rule.AvoidRadius > 0f)
                reach = Mathf.Max(reach, rule.AvoidRadius + 0.5f);
            if (existing.Rule.AvoidRadius > 0f)
                reach = Mathf.Max(reach, existing.Rule.AvoidRadius + 0.5f);

            return CombatRegistry.FlatSqr(existing.Position - position) <= reach * reach;
        }

        private static bool IsPersonal(PingTargetKind kind)
        {
            return kind == PingTargetKind.Ally || kind == PingTargetKind.Self;
        }

        public static Ping ActionPing()
        {
            foreach (Ping ping in ActivePings)
            {
                if (ping.Category == PingCategory.Action)
                    return ping;
            }

            return null;
        }

        public static void Clear()
        {
            ActivePings.Clear();
            _charges = MaxCharges;
            _chargesUpdatedAt = Time.unscaledTime;
        }
    }
}
