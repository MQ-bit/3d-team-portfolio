using UnityEngine;

namespace BoneBreaker
{
    public interface ISkillCaster
    {
        /// <summary>해금, 쿨타임·충전, 상태 이상 확인.</summary>
        bool CanCast(SkillSlot slot);
        /// <summary>유지 중인 스킬이면 재입력(Recast)으로 넘김: 마력 폭풍 이동.</summary>
        bool TryCast(SkillSlot slot, Vector3 aimPoint);
        /// <summary>Space·붙잡힘·사망: 소용돌이, 난사, 관통 광선 종료.</summary>
        void CancelChannel();
    }
}
