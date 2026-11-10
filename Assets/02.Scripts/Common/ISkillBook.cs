using System;

namespace BoneBreaker
{
    /// <summary>스킬 해금·랭크 (JU25-1·2). 없으면 모든 스킬을 해금한 1랭크로 취급한다.</summary>
    public interface ISkillBook
    {
        bool IsUnlocked(SkillSlot slot);
        int GetRank(SkillSlot slot);
        /// <summary>Lv. 2 선택. Lv. 3에 나머지가 자동 해금된다 (보류하면 Lv. 3에 둘 다).</summary>
        bool TryLearnFirstSkill(SkillSlot qOrE);
        /// <summary>필요 레벨·순서·스킬 포인트를 확인한다.</summary>
        bool TryRankUp(SkillSlot slot);
        event Action Changed;
    }
}
