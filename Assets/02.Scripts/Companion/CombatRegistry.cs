using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>동료 AI가 판단에 쓰는 적 정보. 적 AI가 구현한다 (프로토타입은 ProtoEnemy).</summary>
    public interface ICompanionThreat : IPingTarget
    {
        IHealth Health { get; }
        bool IsSpecial { get; }
        /// <summary>지금 노리는 대상 (없으면 null).</summary>
        GameObject CurrentTarget { get; }
        /// <summary>붙잡고 있는 대상 (Rogue만, 없으면 null).</summary>
        GameObject GrabbedTarget { get; }
        float DamagePerSecond { get; }
    }

    /// <summary>
    /// 특수 몬스터의 경고 영역 (Brute 돌진 경로 = 직사각형, Rogue 덮치기 착지점 = 원).
    /// 동료가 경고를 읽어 피하는 데 쓴다 (기획 정리 5장 빈틈 8).
    /// </summary>
    public sealed class DangerZone
    {
        public GameObject Source;
        public Vector3 Origin;
        public Vector3 Direction;   // 직사각형일 때 진행 방향 (정규화)
        public float Length;        // 0이면 원
        public float HalfWidth;
        public float Radius;
        public float HitTime;       // 판정 시각 (Time.time)

        public bool IsCircle => Length <= 0f;

        public bool Contains(Vector3 position, float margin)
        {
            Vector3 offset = position - Origin;
            offset.y = 0f;
            if (IsCircle)
                return offset.magnitude <= Radius + margin;

            float along = Vector3.Dot(offset, Direction);
            if (along < -margin || along > Length + margin)
                return false;

            Vector3 side = offset - Direction * along;
            return side.magnitude <= HalfWidth + margin;
        }

        /// <summary>영역 밖으로 나가는 가장 가까운 방향 (수평).</summary>
        public Vector3 EscapeDirection(Vector3 position)
        {
            Vector3 offset = position - Origin;
            offset.y = 0f;
            if (IsCircle)
                return offset.sqrMagnitude > 0.01f ? offset.normalized : Vector3.right;

            float along = Vector3.Dot(offset, Direction);
            Vector3 side = offset - Direction * along;
            if (side.sqrMagnitude < 0.01f)
                side = Vector3.Cross(Vector3.up, Direction);

            return side.normalized;
        }
    }

    /// <summary>살아 있는 적과 경고 영역 목록. Party처럼 한곳에 둔다.</summary>
    public static class CombatRegistry
    {
        private static readonly List<ICompanionThreat> RegisteredThreats = new List<ICompanionThreat>();
        private static readonly List<DangerZone> RegisteredZones = new List<DangerZone>();

        public static IReadOnlyList<ICompanionThreat> Threats => RegisteredThreats;
        public static IReadOnlyList<DangerZone> Zones => RegisteredZones;

        public static void Register(ICompanionThreat threat)
        {
            if (!RegisteredThreats.Contains(threat))
                RegisteredThreats.Add(threat);
        }

        public static void Unregister(ICompanionThreat threat)
        {
            RegisteredThreats.Remove(threat);
        }

        public static void AddZone(DangerZone zone)
        {
            RegisteredZones.Add(zone);
        }

        public static void RemoveZone(DangerZone zone)
        {
            RegisteredZones.Remove(zone);
        }

        public static bool IsAlive(ICompanionThreat threat)
        {
            return threat != null && (threat as Object) != null && threat.Health != null && threat.Health.IsAlive;
        }

        /// <summary>
        /// 동료 AI가 알아챌 수 있는 적인지: 살아 있고 은신(IConcealable) 중이 아니다 (11/27).
        /// 동료는 은신한 Rogue를 노리지도, 알리지도("Rogue다!"), 무리 수에 세지도 않는다. 덮치기·붙잡기로 모습을 드러내면 다시 보인다.
        /// </summary>
        public static bool IsNoticed(ICompanionThreat threat)
        {
            return IsAlive(threat) && !(threat is IConcealable concealable && concealable.IsConcealed);
        }

        /// <summary>position 반경 radius 안의 살아 있는 적 수.</summary>
        /// <summary>position 반경 안의 살아 있는 적 수. noticedOnly면 동료가 알아챌 수 있는 적(IsNoticed)만 센다.</summary>
        public static int CountNear(Vector3 position, float radius, bool noticedOnly = false)
        {
            int count = 0;
            float sqr = radius * radius;
            for (int i = 0; i < RegisteredThreats.Count; i++)
            {
                ICompanionThreat threat = RegisteredThreats[i];
                if (noticedOnly ? !IsNoticed(threat) : !IsAlive(threat))
                    continue;

                if (FlatSqr(threat.PingTransform.position - position) <= sqr)
                    count++;
            }

            return count;
        }

        /// <summary>
        /// 목적지 위험도: 반경 RiskRadius 적 수 × 초당 피해 × RiskSeconds ÷ 내 체력 (특수 몬스터는 RiskSpecialWeight마리로 셈). 0~1.
        /// 수치는 CompanionData에서 읽는다.
        /// </summary>
        public static float Risk(Vector3 position, float hp, CompanionData data)
        {
            float radiusSqr = data.RiskRadius * data.RiskRadius;
            float damage = 0f;
            for (int i = 0; i < RegisteredThreats.Count; i++)
            {
                ICompanionThreat threat = RegisteredThreats[i];
                if (!IsAlive(threat))
                    continue;

                if (FlatSqr(threat.PingTransform.position - position) > radiusSqr)
                    continue;

                float weight = threat.IsSpecial ? data.RiskSpecialWeight : 1f;
                damage += Mathf.Max(threat.DamagePerSecond, data.RiskMinDps) * weight;
            }

            return hp > 0f ? Mathf.Clamp01(damage * data.RiskSeconds / hp) : 1f;
        }

        /// <summary>플레이어가 지금 치는 적의 근사: 플레이어 앞쪽 PlayerTargetRange 안에서 가장 가까운 적 (CompanionData).</summary>
        public static ICompanionThreat PlayerTarget(CompanionData data)
        {
            if (!Party.HasPlayer)
                return null;

            Transform player = Party.Player.Object.transform;
            ICompanionThreat best = null;
            float bestSqr = data.PlayerTargetRange * data.PlayerTargetRange;
            for (int i = 0; i < RegisteredThreats.Count; i++)
            {
                ICompanionThreat threat = RegisteredThreats[i];
                if (!IsAlive(threat))
                    continue;

                Vector3 offset = threat.PingTransform.position - player.position;
                offset.y = 0f;
                if (offset.sqrMagnitude >= bestSqr)
                    continue;

                if (offset.sqrMagnitude > 1f && Vector3.Dot(player.forward, offset.normalized) < data.PlayerTargetMinDot)
                    continue;

                best = threat;
                bestSqr = offset.sqrMagnitude;
            }

            return best;
        }

        public static void Clear()
        {
            RegisteredThreats.Clear();
            RegisteredZones.Clear();
        }

        public static float FlatSqr(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude;
        }
    }
}
