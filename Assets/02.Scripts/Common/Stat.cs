namespace BoneBreaker
{
    /// <summary>
    /// 공용 수치 이름. 필요할 때 추가한다. SkillData·TraitData에는 이 목록에 없는 이름도 문자열로 쓸 수 있다.
    /// </summary>
    public static class Stat
    {
        public const string Damage = "Damage";
        public const string Cooldown = "Cooldown";
        public const string Range = "Range";
        public const string Radius = "Radius";
        public const string Angle = "Angle";
        public const string Width = "Width";
        public const string Windup = "Windup";
        public const string Active = "Active";
        public const string Recovery = "Recovery";
        public const string Duration = "Duration";
        public const string TickInterval = "TickInterval";
        public const string TickDamage = "TickDamage";
        public const string StaggerTime = "StaggerTime";
        public const string PullDistance = "PullDistance";
        public const string PushDistance = "PushDistance";
        public const string MoveSpeedMul = "MoveSpeedMul";
        /// <summary>시전 중 받는 피해 배율.</summary>
        public const string DamageTakenMul = "DamageTakenMul";
        public const string MaxCharges = "MaxCharges";
        public const string ChargeRegen = "ChargeRegen";
    }
}
