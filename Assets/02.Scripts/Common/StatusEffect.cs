using UnityEngine;

namespace BoneBreaker
{
    public readonly struct StatusEffect
    {
        public readonly StatusType Type;
        /// <summary>0 = 풀려날 때까지 유지 (넘어짐, 붙잡힘).</summary>
        public readonly float Duration;
        /// <summary>Slow: 이동속도 배율(0.75), 그 외 0.</summary>
        public readonly float Magnitude;
        /// <summary>건 대상 (Grabbed: 붙잡은 Rogue, Marked: 표식을 건 플레이어).</summary>
        public readonly GameObject Source;
        /// <summary>Marked: 어떤 스킬의 표식인지 (심판의 폭풍, 충격파), 그 외 null 가능.</summary>
        public readonly SkillData SourceSkill;
        /// <summary>이 상태를 건 공격의 종류. 받는 쪽이 경직 내성을 계산하는 데 쓴다 (기본·강공격 / 스킬).</summary>
        public readonly DamageKind SourceKind;

        public StatusEffect(StatusType type, float duration, float magnitude, GameObject source,
                            SkillData sourceSkill = null, DamageKind sourceKind = DamageKind.Skill)
        {
            Type = type;
            Duration = duration;
            Magnitude = magnitude;
            Source = source;
            SourceSkill = sourceSkill;
            SourceKind = sourceKind;
        }
    }
}
