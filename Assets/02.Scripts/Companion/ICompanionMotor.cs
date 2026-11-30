using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 동료 뇌(CompanionBrain)가 몸을 움직이는 창구. 뇌는 언제·어디로·누구를 칠지만 정하고, 실제로 걷고 때리는 일은 몸이 한다.
    /// 지금은 NavMeshAgent 캡슐 몸(NavAgentMotor) 하나다. 직업 프리팹이 ControlIntent를 읽게 되면
    /// 경로를 이동 의도로 바꿔 AIControl에 넘기는 몸을 추가하고, 뇌는 그대로 쓴다.
    /// </summary>
    public interface ICompanionMotor
    {
        /// <summary>기본 공격이 닿는 거리. 뇌가 공격할 대상을 고르고 공격할지 판단할 때 쓴다.</summary>
        float AttackRange { get; }

        /// <summary>직업 성격 값이 정해질 때 뇌가 부른다. 몸이 쓰는 값(속도·사거리·피해 등)만 가져간다.</summary>
        void Apply(CompanionProfile profile);

        /// <summary>목적지로 걷는다. urgent면 조금 빨리 걷고 경로를 바로 다시 잡는다.</summary>
        void MoveTo(Vector3 destination, bool urgent);

        void Stop();

        /// <summary>대상에게 기본 공격 한 번. 거리·공격 간격·시야 판단은 뇌가 이미 했다. 실행했으면 true.</summary>
        bool TryBasic(ICompanionThreat target);

        /// <summary>대상 쪽으로 강공격(우클릭) 한 번. 쿨타임 판단은 뇌가 했다. 강공격이 없는 몸이면 false.</summary>
        bool TryHeavy(ICompanionThreat target);

        /// <summary>지금 걷는 방향으로 회피(Space) 한 번. 쿨타임 판단은 뇌가 했다. 회피가 없는 몸이면 false.</summary>
        bool TryDodge();
    }
}
