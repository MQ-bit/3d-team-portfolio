using System;

namespace BoneBreaker
{
    public readonly struct HitReport
    {
        public readonly IDamageable Target;
        public readonly DamageInfo Info;
        /// <summary>IsKilled로 처치 판정.</summary>
        public readonly DamageResult Result;

        public HitReport(IDamageable target, DamageInfo info, DamageResult result)
        {
            Target = target;
            Info = info;
            Result = result;
        }
    }

    /// <summary>
    /// 캐릭터(플레이어·동료)마다 하나. 플레이어와 동료의 공격 코드는 TakeDamage 대신 Deal을 부른다.
    /// 조건 특성이 "맞혔다 / 처치했다 / 시전했다"를 한곳에서 구독할 수 있게 하기 위해서다. 적은 TakeDamage를 직접 불러도 된다.
    /// </summary>
    public interface ICombatEvents
    {
        /// <summary>TakeDamage를 부르고 HitLanded를 올린다 (거부된 피해는 올리지 않는다).</summary>
        DamageResult Deal(IDamageable target, in DamageInfo info);

        /// <summary>스킬 실행 코드가 시전 시작·끝에 부른다.</summary>
        void RaiseCastStarted(in SkillCastContext context);
        void RaiseCastEnded(in SkillCastContext context);

        /// <summary>내가 맞혔다.</summary>
        event Action<HitReport> HitLanded;
        event Action<SkillCastContext> CastStarted;
        /// <summary>회피(Dodge)도 슬롯이 Dodge인 시전으로 올린다 (연발 볼트: 도약이 끝나면).</summary>
        event Action<SkillCastContext> CastEnded;
    }
}
