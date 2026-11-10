using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>시전 순간에 고정되는 값.</summary>
    public readonly struct SkillCastContext
    {
        public readonly GameObject Caster;
        public readonly SkillSlot Slot;
        public readonly SkillData Skill;
        public readonly Vector3 AimPoint;
        /// <summary>동료는 항상 1.</summary>
        public readonly int Rank;
        /// <summary>AttackIds.Next()</summary>
        public readonly int CastId;
        /// <summary>동료 0.8, 플레이어 1.</summary>
        public readonly float DamageScale;
        /// <summary>시전 순간의 특성 합산. 이후 특성을 바꿔도 이미 시작한 시전은 이 값을 쓴다.</summary>
        public readonly StatSnapshot Stats;
        /// <summary>이 슬롯에 적용 중인 특성 (Q·E는 고른 선택지만).</summary>
        public readonly IReadOnlyList<TraitData> ActiveTraits;

        public SkillCastContext(GameObject caster, SkillSlot slot, SkillData skill, Vector3 aimPoint, int rank,
                                int castId, float damageScale, StatSnapshot stats,
                                IReadOnlyList<TraitData> activeTraits)
        {
            Caster = caster;
            Slot = slot;
            Skill = skill;
            AimPoint = aimPoint;
            Rank = rank;
            CastId = castId;
            DamageScale = damageScale;
            Stats = stats;
            ActiveTraits = activeTraits;
        }

        /// <summary>이 시전에서의 수치: SkillData의 랭크 값에 특성 수정을 적용한 최종값.</summary>
        public float Value(string key, float fallback = 0f)
        {
            return Stats.Resolve(Slot, key, Skill.Get(key, Rank, fallback));
        }

        public bool Flag(string key, bool fallback = false)
        {
            return Stats.Flag(Slot, key, Skill.Get(key, Rank, fallback ? 1f : 0f) > 0.5f);
        }
    }
}
