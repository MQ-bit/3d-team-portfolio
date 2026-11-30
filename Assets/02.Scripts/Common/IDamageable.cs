namespace BoneBreaker
{
    public interface IDamageable
    {
        Team Team { get; }
        /// <summary>Character 또는 Prop. 보상 코드(투지·증오·여세·처치 이벤트)는 Character일 때만 올린다.</summary>
        TargetKind Kind { get; }
        bool IsAlive { get; }
        /// <summary>같은 Team이거나 이미 죽었으면 DamageResult.Rejected를 돌려준다.</summary>
        DamageResult TakeDamage(in DamageInfo info);
    }

    /// <summary>받는 피해를 바꾸는 효과: 회피 무적(0배), 심판의 폭풍 시전 중(0.75배), 철갑 구르기(0.7배).</summary>
    public interface IDamageModifier
    {
        float Modify(in DamageInfo info, float amount);
    }
}
