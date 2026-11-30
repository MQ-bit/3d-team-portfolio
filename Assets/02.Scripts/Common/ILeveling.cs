using System;

namespace BoneBreaker
{
    /// <summary>레벨·포인트·능력치 성장 (JH23-1~3). 없으면 레벨 1로 취급한다.</summary>
    public interface ILeveling
    {
        int Level { get; }
        int SkillPoints { get; }
        int TraitPoints { get; }
        bool TrySpendSkillPoint();
        bool TrySpendTraitPoints(int cost);
        /// <summary>포인트·레벨 변화 (UI).</summary>
        event Action Changed;
    }
}
