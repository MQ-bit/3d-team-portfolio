using System;

namespace BoneBreaker
{
    /// <summary>SkillData·PassiveData의 이름 붙은 수치.</summary>
    [Serializable]
    public struct StatEntry
    {
        public string Key;
        /// <summary>랭크 순서 (1랭크부터). 길이 1이면 모든 랭크 동일. 평타는 콤보 번호 순서.</summary>
        public float[] Values;
    }
}
