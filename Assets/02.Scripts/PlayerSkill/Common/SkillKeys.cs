/// <summary>
/// SkillData의 이름 붙은 수치(StatEntry.Key). 코드에서 문자열을 직접 쓰지 않고 이 상수를 쓴다.
/// SO에 새 키를 추가하면 여기에도 추가한다.
/// </summary>
public static class SkillKeys
{
    // 공통
    public const string Damage = "Damage";
    public const string Range = "Range";
    public const string Radius = "Radius";
    public const string Windup = "Windup";
    public const string Recovery = "Recovery";
    public const string Duration = "Duration";
    public const string StaggerTime = "StaggerTime";
    public const string MoveSpeedMul = "MoveSpeedMul";

    // 채널 (소용돌이, 난사, 관통 광선, 마력 폭풍)
    public const string TickDamage = "TickDamage";
    public const string TickInterval = "TickInterval";
    public const string MaxTicks = "MaxTicks";

    // 광전사
    public const string LeapTime = "LeapTime";
    public const string LeapHeight = "LeapHeight";
    public const string LeapApexRatio = "LeapApexRatio";
    public const string LifestealRate = "LifestealRate";
    public const string LifestealCap = "LifestealCap";
    public const string PullRadius = "PullRadius";
    public const string PullTime = "PullTime";
    public const string ExplodeTime = "ExplodeTime";
    public const string DamageTakenMul = "DamageTakenMul";
}
