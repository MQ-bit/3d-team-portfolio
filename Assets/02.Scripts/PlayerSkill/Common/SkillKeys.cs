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
    // 넘어뜨린 적이 누워 있는 시간 (광전사 Q 도약 강타, 메이지 E 마력 폭풍. 기획서에 없는 가안)
    public const string KnockdownTime = "KnockdownTime";
    // 밀어내는 파장의 반경 = 피해 반경(Radius) × 이 배율 (메이지 E 마력 폭풍, 2배)
    public const string WaveRadiusMul = "WaveRadiusMul";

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
    public const string PullSpeed = "PullSpeed";
    public const string KnockbackDistance = "KnockbackDistance";
    public const string KnockbackTime = "KnockbackTime";
    public const string MinBeams = "MinBeams";
    public const string MaxBeams = "MaxBeams";
    public const string MinSweepSpeed = "MinSweepSpeed";
    public const string MaxSweepSpeed = "MaxSweepSpeed";
    public const string ExplodeTime = "ExplodeTime";
    public const string DamageTakenMul = "DamageTakenMul";

    // 광전사 R 광폭화
    public const string GrowStepTime = "GrowStepTime";
    public const string DamageBonus = "DamageBonus";
    public const string MaxHpMul = "MaxHpMul";
    public const string HitboxMul = "HitboxMul";
    public const string StunTime = "StunTime";

    // 쌍석궁
    public const string FirstHitDamage = "FirstHitDamage";
    public const string SplitDamage = "SplitDamage";
    public const string SplitRadius = "SplitRadius";
    public const string Waves = "Waves";
    public const string FallDelay = "FallDelay";
    public const string Rows = "Rows";
    public const string RowInterval = "RowInterval";

    // 쌍석궁 R 난사 (기획서에 없는 가안)
    public const string TimeScale = "TimeScale";         // 시전 중 게임 시간 배율
    public const string FreezeTime = "FreezeTime";       // 쏘는 순간 모션이 멈추는 시간(실제 시간 초)
    public const string ReleaseSpeed = "ReleaseSpeed";   // 슬로우가 풀린 뒤의 볼트 속도

    // 메이지
    public const string MinDamage = "MinDamage";
    public const string MaxDamage = "MaxDamage";
    public const string MinRadius = "MinRadius";
    public const string MaxRadius = "MaxRadius";
    public const string MinDistance = "MinDistance";
    public const string MaxDistance = "MaxDistance";
    public const string Follow = "Follow";
    public const string FollowSpeed = "FollowSpeed";
    public const string Width = "Width";
    public const string TurnSpeed = "TurnSpeed";
    // 마법 구슬 (쿨타임 대신 구슬을 쓴다). OrbCost는 스킬마다, MaxOrbs·OrbRechargeSeconds는 구슬 에셋(Mage_ArcaneOrbs)에 둔다
    public const string OrbCost = "OrbCost";
    public const string ManaCost = "ManaCost";
    public const string MaxMana = "MaxMana";
    public const string ManaRegenPerSecond = "ManaRegenPerSecond";
    public const string MaxOrbs = "MaxOrbs";
    public const string OrbRechargeSeconds = "OrbRechargeSeconds";

    // 발사체 (굶주린 볼트의 ProjectileSpeed 24·MaxDistance 25·Windup 0.15는 가안)
    public const string ProjectileSpeed = "ProjectileSpeed";
    public const string MoveSpeed = "MoveSpeed";

    // 특성이 더하는 수치 (SkillData에는 없고 TraitData의 수정으로만 생긴다. 없으면 0)
    public const string CraterDuration = "CraterDuration";
    public const string CraterSlow = "CraterSlow";

    // 마법사 Q 중독의 구슬 (마법 중독)
    public const string AuraRadius = "AuraRadius";             // 구슬 기운이 닿는 반경(m): 이 안에 들어온 적에게 조각이 날아간다
    public const string MaxTargets = "MaxTargets";             // 한 번에 조각을 날리는 적 수
    public const string ShardDamage = "ShardDamage";           // 조각 하나의 피해
    public const string PoisonDuration = "PoisonDuration";     // 마법 중독 지속 시간(초)
    public const string BurstDamage = "BurstDamage";           // 중독된 적을 다른 마법이 맞혔을 때 터지는 추가 피해
    public const string PoisonMaxStacks = "PoisonMaxStacks";   // 마법 중독 최대 중첩 수 (다시 걸릴 때마다 1씩 쌓인다, 가안 3)
    public const string PoisonStackBonus = "PoisonStackBonus"; // 중첩 1개가 더해질 때마다 조각·폭발 피해에 더하는 비율 (가안 0.5 = 2중첩 1.5배, 3중첩 2배)
    public const string ZoneAmplify = "ZoneAmplify";           // 구슬의 마나 증폭 공간 안에서 터진 마력 폭풍(E)의 피해·폭발 범위 배율
}
