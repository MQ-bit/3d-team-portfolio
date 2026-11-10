using System;

namespace BoneBreaker
{
    /// <summary>우클릭·Space·Q·E·R 공통.</summary>
    public interface ISkillCooldowns
    {
        float GetRemaining(SkillSlot slot);
        /// <summary>연속 구르기 2회 충전.</summary>
        int GetCharges(SkillSlot slot);
        /// <summary>시전 순간. 시전당 감소 누적값을 0으로.</summary>
        void StartCooldown(SkillSlot slot);
        /// <summary>실제로 줄인 초를 반환.</summary>
        float Reduce(SkillSlot slot, float seconds, string capKey = null, float capPerCast = 0f);
        /// <summary>마무리 사격, 위기 탈출.</summary>
        void ResetCooldown(SkillSlot slot);
        /// <summary>응징 사격 1.3, 해제는 1.</summary>
        void SetRateMultiplier(SkillSlot slot, object source, float multiplier);
        /// <summary>UI 갱신용.</summary>
        event Action<SkillSlot> CooldownChanged;
    }
}
