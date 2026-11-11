using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 직업별 동료 성격 (기획 정리 3.4·4.5). 프로토타입 가안이며, 확정되면 CompanionData(SO)로 옮긴다.
    /// 기본 공격 수치는 직업별 기획서를 단순화한 임시값이다.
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

        public float RiskScale;        // 목적지 위험도 배율 k (광전사 0.4: 적진에 밀어넣을 수 있음)
        public float RetreatHpRatio;   // 이 체력 비율 아래면 핑보다 생존 우선
        public bool EntersCrowd;       // 적진에 들어가나

        // 핑 반응 배율: 공격, 경계, 회피, 이동, 방어
        public float[] PingScale;

        public string AdaptedLine;     // 적진이라 방식을 바꿔 따를 때
        public string StayLine;        // 플레이어가 위험해서 곁에 남을 때

        public float PingMultiplier(PingType type) => PingScale[(int)type];

        public static CompanionProfile For(ClassType classType)
        {
            switch (classType)
            {
                case ClassType.Berserker:
                    return new CompanionProfile
                    {
                        Class = classType,
                        DisplayName = "광전사",
                        Tint = new Color(0.85f, 0.35f, 0.3f),
                        IsRanged = false,
                        MaxHp = 250f,
                        MoveSpeed = 5f,
                        AttackRange = 2f,
                        EngageDistance = 1.6f,
                        AttackDamage = 14f,
                        AttackInterval = 0.9f,
                        SplashRadius = 0f,
                        RiskScale = 0.4f,
                        RetreatHpRatio = 0.15f,
                        EntersCrowd = true,
                        PingScale = new[] { 1.2f, 1.0f, 0.8f, 1.0f, 1.2f },
                        AdaptedLine = "뚫고 간다!",
                        StayLine = "여기서 지킬게!",
                    };
                case ClassType.Crossbow:
                    return new CompanionProfile
                    {
                        Class = classType,
                        DisplayName = "쌍석궁",
                        Tint = new Color(0.3f, 0.75f, 0.35f),
                        IsRanged = true,
                        MaxHp = 160f,
                        MoveSpeed = 5.5f,
                        AttackRange = 7.5f,
                        EngageDistance = 5f,
                        AttackDamage = 8f,
                        AttackInterval = 0.45f,
                        SplashRadius = 0f,
                        RiskScale = 1.2f,
                        RetreatHpRatio = 0.3f,
                        EntersCrowd = false,
                        PingScale = new[] { 1.0f, 1.2f, 1.2f, 1.0f, 0.9f },
                        AdaptedLine = "밖에서 쏠게!",
                        StayLine = "네 옆에서 쏠게!",
                    };
                default:
                    return new CompanionProfile
                    {
                        Class = ClassType.Mage,
                        DisplayName = "메이지",
                        Tint = new Color(0.55f, 0.4f, 0.95f),
                        IsRanged = true,
                        MaxHp = 140f,
                        MoveSpeed = 5f,
                        AttackRange = 7.5f,
                        EngageDistance = 5.5f,
                        AttackDamage = 9f,
                        AttackInterval = 0.6f,
                        SplashRadius = 1.5f,
                        RiskScale = 1.5f,
                        RetreatHpRatio = 0.3f,
                        EntersCrowd = false,
                        PingScale = new[] { 1.0f, 1.0f, 1.3f, 1.0f, 0.9f },
                        AdaptedLine = "여기서 터뜨릴게.",
                        StayLine = "곁에서 지킬게.",
                    };
            }
        }
    }
}
