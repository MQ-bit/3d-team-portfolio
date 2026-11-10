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

        public event Action<SkillCastContext> CastStarted;

        public event Action<SkillCastContext> CastEnded;

        /// <summary>TakeDamage를 부르고, 받아들여진 피해만 HitLanded로 알린다.</summary>
        public DamageResult Deal(IDamageable target, in DamageInfo info)
        {
            DamageResult result = target.TakeDamage(in info);
            if (result.Accepted)
            {
                HitLanded?.Invoke(new HitReport(target, info, result));
            }

            return result;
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
