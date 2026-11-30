using UnityEngine;

namespace BoneBreaker
{
    /// <summary>찍힌 핑 하나의 공개 정보. 바닥 마커, 핑 효과음, 동료 칸의 '따르는 핑' 아이콘이 쓴다.</summary>
    public readonly struct PingInfo
    {
        public readonly int Id;
        public readonly PingType Type;
        /// <summary>찍은 지점.</summary>
        public readonly Vector3 Point;
        /// <summary>핑이 붙은 대상 (적·동료·플레이어·기믹). 바닥에 찍었으면 null.</summary>
        public readonly GameObject Target;

        public PingInfo(int id, PingType type, Vector3 point, GameObject target)
        {
            Id = id;
            Type = type;
            Point = point;
            Target = target;
        }

        /// <summary>지금 위치. 대상에 붙은 핑은 대상을 따라간다.</summary>
        public Vector3 Position => Target != null ? Target.transform.position : Point;
    }

    /// <summary>
    /// 핑 시스템 (송재현, 동료 AI). 핑 휠 입력(PingInput)이 Issue를 부르고, 대상 고르기·덮어쓰기·연타 제한·동료 반응은 이쪽이 맡는다.
    /// 화면 표시는 GameEvents.PingIssued·PingRemoved·Spoke를 구독한다 (상세 기획서 4장, 구현 명세 11장).
    /// </summary>
    public interface IPingBoard
    {
        /// <summary>연타 제한(5번 충전, 2초마다 1번)에 걸리지 않았는지. false면 휠을 열지 않고 슬로우도 걸지 않는다.</summary>
        bool CanIssue { get; }

        /// <summary>
        /// point에 핑을 찍는다. 반경 1.5m 안의 적·동료·플레이어·기믹이 있으면 그 대상에 붙인다.
        /// 찍혔으면 true. 의미 없는 조합이나 연타 제한이면 false (이때도 말풍선으로 이유를 알린다).
        /// </summary>
        bool Issue(PingType type, Vector3 point);
    }

    /// <summary>씬의 핑 시스템. 핑 시스템 컴포넌트가 켜질 때 등록한다. 없으면 null이므로 쓰는 쪽이 확인한다.</summary>
    public static class Pings
    {
        public static IPingBoard Board { get; private set; }

        public static void Register(IPingBoard board)
        {
            Board = board;
        }

        public static void Unregister(IPingBoard board)
        {
            if (Board == board)
            {
                Board = null;
            }
        }
    }
}
