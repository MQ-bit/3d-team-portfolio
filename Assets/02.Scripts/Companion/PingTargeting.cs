using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 핑을 찍은 지점 반경(CombatRulesData.PingSnapRadius) 안에서 핑을 붙일 대상을 고른다 (공통 인터페이스 8-1: 대상 붙이기는 핑 보드가 맡는다).
    /// 핑 종류마다 우선순위가 다르다: 공격은 적, 이동·방어는 아군·기믹, 회피는 커서에 가장 가까운 적·동료 (기획 초안 3.3).
    /// </summary>
    public static class PingTargeting
    {
        private static readonly Collider[] Overlaps = new Collider[32];
        private static readonly List<(IPingTarget target, PingTargetKind kind, float sqr)> Candidates = new List<(IPingTarget, PingTargetKind, float)>();

        /// <summary>대상이 없으면 null이고 kind는 Ground.</summary>
        public static IPingTarget Pick(PingType type, Vector3 point, float snapRadius, out PingTargetKind kind)
        {
            Collect(point, snapRadius);
            IPingTarget best = null;
            int bestRank = int.MaxValue;
            float bestSqr = float.MaxValue;
            kind = PingTargetKind.Ground;
            foreach ((IPingTarget target, PingTargetKind targetKind, float sqr) in Candidates)
            {
                if ((target as Object) == null || !target.IsPingAlive)
                    continue;

                int rank = Rank(type, targetKind);
                if (rank < bestRank || (rank == bestRank && sqr < bestSqr))
                {
                    best = target;
                    bestRank = rank;
                    bestSqr = sqr;
                    kind = targetKind;
                }
            }

            return best;
        }

        private static void Collect(Vector3 point, float snapRadius)
        {
            Candidates.Clear();
            int count = Physics.OverlapSphereNonAlloc(point, snapRadius, Overlaps, GameLayers.TargetMask | GameLayers.InteractableMask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                IPingTarget candidate = Overlaps[i].GetComponentInParent<IPingTarget>();
                if (candidate == null || !candidate.IsPingAlive || candidate.PingKind == PingTargetKind.Self)
                    continue;

                Add(candidate, candidate.PingKind, point);
            }

            // 플레이어 자신
            if (Party.HasPlayer)
            {
                Transform player = Party.Player.Object.transform;
                if (CombatRegistry.FlatSqr(player.position - point) <= snapRadius * snapRadius)
                    Add(PlayerPingTarget.For(player.gameObject), PingTargetKind.Self, point);
            }
        }

        private static void Add(IPingTarget target, PingTargetKind kind, Vector3 point)
        {
            for (int i = 0; i < Candidates.Count; i++)
            {
                if (Candidates[i].target == target)
                    return;
            }

            Candidates.Add((target, kind, CombatRegistry.FlatSqr(target.PingTransform.position - point)));
        }

        private static int Rank(PingType type, PingTargetKind kind)
        {
            bool special = kind == PingTargetKind.Brute || kind == PingTargetKind.Rogue;
            switch (type)
            {
                case PingType.Defend:
                case PingType.Move:
                    // 아군·기믹 우선
                    if (kind == PingTargetKind.Ally) return 0;
                    if (kind == PingTargetKind.Self) return 1;
                    if (kind == PingTargetKind.Gimmick) return 2;
                    return special ? 3 : 4;
                case PingType.Avoid:
                    // 회피는 적("피해")과 동료("조심해") 모두 뜻이 있어서 커서에 가장 가까운 쪽을 고른다
                    if (special || kind == PingTargetKind.Minion || kind == PingTargetKind.Ally) return 0;
                    if (kind == PingTargetKind.Self) return 1;
                    return 2;
                default:
                    // 적 우선 (특수 몬스터 > 잡몹)
                    if (special) return 0;
                    if (kind == PingTargetKind.Minion) return 1;
                    if (kind == PingTargetKind.Ally) return 2;
                    if (kind == PingTargetKind.Self) return 3;
                    return 4;
            }
        }
    }
}
