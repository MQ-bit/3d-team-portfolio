using System;

namespace BoneBreaker
{
    /// <summary>TraitData가 가진 수치 수정.</summary>
    [Serializable]
    public struct StatModifier
    {
        /// <summary>어느 슬롯의 수치를 바꾸는지. 직업 공통이면 None.</summary>
        public SkillSlot Slot;
        public string Key;
        public ModOp Op;
        public float Value;
    }
}
