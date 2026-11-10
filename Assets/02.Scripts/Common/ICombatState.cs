namespace BoneBreaker
{
    /// <summary>비전투 상태 판정 (JH32).</summary>
    public interface ICombatState
    {
        /// <summary>반경 12m 안에 적이 있거나 4초 안에 교전이 있었으면 true.</summary>
        bool InCombat { get; }
    }
}
