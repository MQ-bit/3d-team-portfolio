using System;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 캐릭터(플레이어·동료)마다 하나. 공격 코드가 TakeDamage 대신 Deal을 부르면
    /// 조건 특성이 HitLanded·CastStarted·CastEnded를 한곳에서 구독할 수 있다.
    /// </summary>
    public class CombatEvents : MonoBehaviour, ICombatEvents
    {
        public event Action<HitReport> HitLanded;

        /// <summary>어느 캐릭터든 HitLanded를 올릴 때 함께 올린다. 피격 연출처럼 모든 캐릭터의 적중을 들어야 하는 쪽이 씬을 뒤지지 않고 구독한다.</summary>
        public static event Action<HitReport> AnyHitLanded;

        public event Action<SkillCastContext> CastStarted;

        public event Action<SkillCastContext> CastEnded;

        /// <summary>
        /// TakeDamage를 부르고, 받아들여진 피해만 HitLanded로 알린다.
        /// 평타·강공격은 여기서 플레이어 레벨 배율을 곱한다 (JH23-3, 동료도 플레이어 레벨로 같은 성장).
        /// </summary>
        public DamageResult Deal(IDamageable target, in DamageInfo info)
        {
            DamageInfo scaled = ApplyLevelGrowth(in info);
            DamageResult result = target.TakeDamage(in scaled);
            if (result.Accepted)
            {
                var report = new HitReport(target, scaled, result);
                HitLanded?.Invoke(report);
                AnyHitLanded?.Invoke(report);
            }

            return result;
        }

        // 추가 타격(SkillDamage.DealBonus)은 이미 배율이 곱해진 피해에서 나오므로 다시 곱하지 않는다
        private static DamageInfo ApplyLevelGrowth(in DamageInfo info)
        {
            if ((info.Kind != DamageKind.Basic && info.Kind != DamageKind.Heavy) || SkillDamage.IsDealingBonus
                || !Party.HasPlayer || Party.Player.Leveling is not PlayerLeveling leveling)
            {
                return info;
            }

            float multiplier = leveling.BasicDamageMultiplier;
            return Mathf.Approximately(multiplier, 1f)
                ? info
                : new DamageInfo(info.Amount * multiplier, info.Attacker, info.AttackerTeam, info.HitPoint,
                                 info.Kind, info.Slot, info.AttackId, info.CastId);
        }

        public void RaiseCastStarted(in SkillCastContext context)
        {
            CastStarted?.Invoke(context);
        }

        public void RaiseCastEnded(in SkillCastContext context)
        {
            CastEnded?.Invoke(context);
        }
    }
}
