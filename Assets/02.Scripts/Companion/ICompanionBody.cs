using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 동료의 몸. CompanionBrain이 판단한 이동과 공격을 실제 몸에 전달한다.
    /// CompanionBrain의 _ownsBody가 꺼져 있을 때만 쓴다. 몸이 따로 움직이는 캐릭터(플레이어 프리팹)가 구현한다.
    /// 기본(_ownsBody 켜짐)은 지금처럼 Brain이 NavMeshAgent와 가안 공격으로 몸을 직접 움직인다.
    /// </summary>
    public interface ICompanionBody
    {
        /// <summary>destination으로 간다. Brain이 매 프레임 부른다. urgent는 급한 이동(회피 핑)이다.</summary>
        void MoveTo(Vector3 destination, bool urgent);

        void StopMoving();

        /// <summary>
        /// target을 공격한다. Brain이 사거리와 시선 확인을 마친 뒤 사거리 안에 있는 동안 매 프레임 부른다.
        /// 공격 간격·모션·피해는 몸이 정한다.
        /// </summary>
        void Attack(ICompanionThreat target, Vector3 targetPosition);
    }
}
