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
        /// <summary>
        /// 이 캐릭터가 캐릭터(TargetKind.Character)를 맞혔을 때만 올린다.
        /// 투지·증오·여세·흡혈·쿨 감소 같은 전투 보상과 특성이 구독하므로 통·상자(Prop)는 여기서 뺀다.
        /// </summary>
        public event Action<HitReport> HitLanded;

        /// <summary>
        /// 어느 캐릭터든 받아들여진 적중이면 대상 종류와 상관없이 올린다 (통·상자 포함).
        /// 피격 연출·소리처럼 모든 적중을 들어야 하는 쪽이 씬을 뒤지지 않고 구독한다. 보상 계산에는 쓰지 않는다.
        /// </summary>
        public static event Action<HitReport> AnyHitLanded;

        public event Action<SkillCastContext> CastStarted;

        public event Action<SkillCastContext> CastEnded;

        /// <summary>
        /// TakeDamage를 부르고, 받아들여진 피해만 알린다. 통·상자는 AnyHitLanded로만 알린다.
        /// 평타·강공격은 여기서 플레이어 레벨 배율을 곱한다 (JH23-3, 동료도 플레이어 레벨로 같은 성장).
        /// 일반 직업 프리팹 동료의 피해에는 직업 데이터의 동료 배율도 곱한다.
        /// </summary>
        public DamageResult Deal(IDamageable target, in DamageInfo info)
        {
            DamageInfo scaled = ApplyDamageScaling(in info);
            DamageResult result = target.TakeDamage(in scaled);
            if (result.Accepted)
            {
                var report = new HitReport(target, scaled, result);
                if (target.Kind == TargetKind.Character)
                {
                    HitLanded?.Invoke(report);
                }

                AnyHitLanded?.Invoke(report);
            }

            return result;
        }

        // 추가 타격(SkillDamage.DealBonus)은 이미 배율이 곱해진 피해에서 나오므로 다시 곱하지 않는다
        private DamageInfo ApplyDamageScaling(in DamageInfo info)
        {
            if (SkillDamage.IsDealingBonus)
            {
                return info;
            }

            // 11/26: 레벨에 따른 평타 피해 자동 성장은 뺐다 (성장은 능력치 강화·특성·스킬 해금으로)
            float multiplier = 1f;
            bool hasHeroStats = TryGetComponent(out PlayerMovement movement) && movement.ClassStats != null;
            if (HeroUpgrades.Current != null && hasHeroStats)
            {
                ClassType heroClass = movement.ClassStats.ClassType;
                // 좌클릭(Basic)과 우클릭(Heavy)은 기본 공격 강화를 따르고, Q·E·R은 스킬 피해 강화(스킬별 랭크는 따로 곱해진다)를 따른다
                if (info.Slot == SkillSlot.Basic || info.Slot == SkillSlot.Heavy)
                {
                    multiplier *= 1f + HeroUpgrades.Current.Bonus(heroClass, HeroUpgrade.BasicDamage);
                }
                else if (info.Slot == SkillSlot.Q || info.Slot == SkillSlot.E || info.Slot == SkillSlot.R)
                {
                    multiplier *= 1f + HeroUpgrades.Current.Bonus(heroClass, HeroUpgrade.SkillDamage);
                }
            }

            // 프로토타입 NavAgentMotor는 프로필에서 이미 배율을 적용한다.
            // 일반 직업 몸만 여기서 적용해 평타·강공격·스킬이 같은 규칙을 따른다.
            if (hasHeroStats && TryGetComponent(out CharacterControl control) && control.Mode == ControlMode.AI)
            {
                multiplier *= movement.ClassStats.CompanionDamageRatio;
            }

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
