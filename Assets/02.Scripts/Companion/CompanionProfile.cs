using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 동료 한 명이 쓰는 수치 묶음. 직업 수치(최대 체력·이동 속도·기본 공격 피해)는 플레이어와 같은 ClassStatsData에서,
    /// 동료 성격(사거리·간격·위험 배율·핑 반응·대사)은 CompanionData에서 읽는다 (공통 인터페이스 14장).
    /// 동료 피해 = 직업 기본 공격 피해(1타) × 발 수 × ClassStatsData.CompanionDamageRatio(0.8).
    /// </summary>
    public sealed class CompanionProfile
    {
        public ClassType Class;
        public string DisplayName;
        public Color Tint;
        public bool IsRanged;
        public float MaxHp;
        public float MoveSpeed;
        public float AttackRange;
        public float EngageDistance;
        public float AttackDamage;
        public float AttackInterval;
        public float SplashRadius;
        public float RiskScale;
        public float RetreatHpRatio;
        public bool EntersCrowd;
        public float[] PingScale;
        public string AdaptedLine;
        public string StayLine;
        public float UrgentSpeedMultiplier;   // 급한 이동 속도 배율 (CompanionData)

        public float PingMultiplier(PingType type)
        {
            int index = (int)type;
            return PingScale != null && index < PingScale.Length ? PingScale[index] : 1f;
        }

        /// <summary>데이터에 직업이 없으면 null.</summary>
        public static CompanionProfile Create(ClassType classType, CompanionData data, ClassStatsData stats)
        {
            if (data == null || stats == null || !data.TryGetProfile(classType, out CompanionClassProfile personality))
            {
                return null;
            }

            SkillData basic = stats.GetSkill(SkillSlot.Basic);
            float hit = basic != null ? basic.Get(Stat.Damage, 1) : 0f;
            float projectiles = basic != null ? basic.Get("Projectiles", 1, 1f) : 1f;

            return new CompanionProfile
            {
                Class = classType,
                DisplayName = personality.DisplayName,
                Tint = personality.Tint,
                IsRanged = personality.IsRanged,
                MaxHp = stats.MaxHp,
                MoveSpeed = stats.MoveSpeed,
                AttackRange = personality.AttackRange,
                EngageDistance = personality.EngageDistance,
                AttackDamage = hit * projectiles * stats.CompanionDamageRatio,
                AttackInterval = personality.AttackInterval,
                SplashRadius = personality.SplashRadius,
                RiskScale = personality.RiskScale,
                RetreatHpRatio = personality.RetreatHpRatio,
                EntersCrowd = personality.EntersCrowd,
                PingScale = personality.PingScale,
                AdaptedLine = personality.AdaptedLine,
                StayLine = personality.StayLine,
                UrgentSpeedMultiplier = data.UrgentSpeedMultiplier,
            };
        }
    }
}
