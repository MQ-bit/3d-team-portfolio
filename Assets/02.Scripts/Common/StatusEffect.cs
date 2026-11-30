using UnityEngine;

namespace BoneBreaker
{
    public readonly struct StatusEffect
    {
        /// <summary>HasType이 false(종류 없는 버프 등)이면 의미 없는 값이다. 종류를 볼 때는 HasType을 먼저 확인한다.</summary>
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
        /// <summary>효과 정의 (버프·디버프·CC 구분과 연출). null이면 종류(Type)만으로 건 기존 상태다.</summary>
        public readonly StatusDef Def;
        /// <summary>연출 세기 0~1 (중첩에 따라 진해지는 오라 등). 수치에는 쓰지 않는다.</summary>
        public readonly float Intensity;

        public StatusEffect(StatusType type, float duration, float magnitude, GameObject source,
                            SkillData sourceSkill = null, DamageKind sourceKind = DamageKind.Skill)
        {
            Type = type;
            Duration = duration;
            Magnitude = magnitude;
            Source = source;
            SourceSkill = sourceSkill;
            SourceKind = sourceKind;
            Def = null;
            Intensity = 1f;
        }

        /// <summary>
        /// StatusDef로 건다. def가 종류를 가지면(HasType) 그 종류의 상태로도 동작한다 (Has(StatusType), 이동 둔화 등).
        /// </summary>
        public StatusEffect(StatusDef def, float duration, GameObject source, float magnitude = 0f,
                            SkillData sourceSkill = null, DamageKind sourceKind = DamageKind.Skill, float intensity = 1f)
        {
            Type = def != null && def.HasType ? def.Type : default;
            Duration = duration;
            Magnitude = magnitude;
            Source = source;
            SourceSkill = sourceSkill;
            SourceKind = sourceKind;
            Def = def;
            Intensity = Mathf.Clamp01(intensity);
        }

        /// <summary>상태 종류(Type)로 동작하는가. StatusDef 없이 건 기존 상태는 항상 true.</summary>
        public bool HasType => Def == null || Def.HasType;

        /// <summary>버프인가 (상태 이상 면역에 막히지 않는다).</summary>
        public bool IsBuff => Def != null && Def.Category == StatusCategory.Buff;

        /// <summary>시간만 바꾼 사본 (받는 쪽 내성 적용).</summary>
        public StatusEffect WithDuration(float duration)
        {
            return Def != null
                ? new StatusEffect(Def, duration, Source, Magnitude, SourceSkill, SourceKind, Intensity)
                : new StatusEffect(Type, duration, Magnitude, Source, SourceSkill, SourceKind);
        }
    }
}
