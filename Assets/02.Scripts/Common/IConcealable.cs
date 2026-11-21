namespace BoneBreaker
{
    /// <summary>
    /// 은신 등으로 지금은 자동으로 노릴 수 없는 대상 (Rogue 은신).
    /// 대상을 골라서 노리는 쪽(동료 AI, 유도 투사체)이 IsConcealed면 건너뛴다.
    /// 피해는 그대로 받는다: 범위 공격처럼 대상을 고르지 않는 판정에는 맞는다.
    /// 대상의 루트(IDamageable과 같은 GameObject)에 붙인다.
    /// </summary>
    public interface IConcealable
    {
        bool IsConcealed { get; }
    }
}
