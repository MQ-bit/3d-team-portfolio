using System;

namespace BoneBreaker
{
    /// <summary>
    /// 특성 구매 규칙만 담당하고 효과는 ITraitRunner에 맡긴다 (JU35).
    /// Q·E 추가 특성은 한 번만 사면 두 선택지(ChoiceIndex 0, 1)가 모두 열리고 포인트는 한 번만 쓴다.
    /// </summary>
    public interface ITraitBook
    {
        bool CanLearn(TraitData trait);
        bool TryLearn(TraitData trait);
        bool IsLearned(TraitData trait);
        bool IsActive(TraitData trait);
        /// <summary>Q·E 추가 특성의 적용 선택지(0/1). 아직 안 샀으면 -1.</summary>
        int GetActiveChoice(SkillSlot slot);
        /// <summary>비전투일 때만 true.</summary>
        bool CanChangeChoice(SkillSlot slot);
        bool TrySelectChoice(SkillSlot slot, int choice);
        event Action Changed;
    }
}
