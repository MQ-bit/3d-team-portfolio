using UnityEngine;

namespace BoneBreaker
{
    public readonly struct DamageInfo
    {
        /// <summary>레벨·패시브·특성까지 적용한 기본 피해 (연계 배율 전).</summary>
        public readonly float Amount;
        public readonly GameObject Attacker;
        public readonly Team AttackerTeam;
        public readonly Vector3 HitPoint;
        public readonly DamageKind Kind;
        /// <summary>적 공격은 SkillSlot.None.</summary>
        public readonly SkillSlot Slot;
        /// <summary>판정 한 건 (베기 1타, 볼트 1발, 소용돌이 틱 1번). 같은 AttackId는 한 대상에게 한 번만.</summary>
        public readonly int AttackId;
        /// <summary>시전 한 번 (소용돌이 전체 틱, 도탄 전체, 난사 15발 전체가 공유). 시전당 제한에 사용.</summary>
        public readonly int CastId;

        public DamageInfo(float amount, GameObject attacker, Team attackerTeam, Vector3 hitPoint,
                          DamageKind kind, SkillSlot slot, int attackId, int castId)
        {
            Amount = amount;
            Attacker = attacker;
            AttackerTeam = attackerTeam;
            HitPoint = hitPoint;
            Kind = kind;
            Slot = slot;
            AttackId = attackId;
            CastId = castId;
        }
    }

    public readonly struct DamageResult
    {
        /// <summary>false = 거부됨 (아군, 이미 죽음). 이때 다른 값은 모두 0/false.</summary>
        public readonly bool Accepted;
        /// <summary>연계 배율·피해 수정까지 적용된 값 (데미지 숫자).</summary>
        public readonly float FinalAmount;
        /// <summary>실제로 깎인 체력 (남은 체력보다 클 수 없음). 흡혈·회복 계산에 사용.</summary>
        public readonly float AppliedAmount;
        /// <summary>1 = 단독, 2 = 2명 연계, 3 = 3명 연계 (Accepted일 때만 1 이상).</summary>
        public readonly int ComboCount;
        public readonly bool IsKilled;

        public static readonly DamageResult Rejected = default;

        public DamageResult(float finalAmount, float appliedAmount, int comboCount, bool isKilled)
        {
            Accepted = true;
            FinalAmount = finalAmount;
            AppliedAmount = appliedAmount;
            ComboCount = comboCount;
            IsKilled = isKilled;
        }
    }
}
