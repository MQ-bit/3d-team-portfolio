using UnityEngine;

namespace BoneBreaker
{
    /// <summary>누가 이 캐릭터를 조종하는가. 직렬화되므로 값은 바꾸지 않는다.</summary>
    public enum ControlMode
    {
        Player = 0,
        AI = 1,
    }

    /// <summary>
    /// 한 프레임의 조종 의도. 키보드·마우스도 AI도 이 값만 만든다. 실행 코드는 이 값만 읽는다.
    /// ...Pressed는 눌린(결정된) 그 프레임에만 true이고, ...Held는 유지되는 동안 true다.
    /// </summary>
    public struct ControlIntent
    {
        public Vector3 Move;        // 월드 수평 방향, 길이 0~1
        public Vector3 AimPoint;    // 월드 조준점 (AI가 정한다)
        public bool HasAim;         // AimPoint가 유효한가
        public Ray AimRay;          // 화면 커서 레이 (플레이어 입력). PlayerAim이 바닥에 맞춰 조준점으로 바꾼다
        public bool HasAimRay;      // AimRay가 유효한가
        public bool BasicHeld;
        public bool HeavyPressed;
        public bool DodgePressed;
        public bool SkillQPressed;
        public bool SkillEPressed;
        public bool SkillRPressed;
        public bool InteractPressed;
        public bool InteractHeld;
        public bool Command1Pressed;   // 동료 지시 1 (PlayerControl이 CompanionCommands로 넘긴다)
        public bool Command2Pressed;   // 동료 지시 2
    }

    public interface IControlSource
    {
        /// <summary>이 프레임의 의도. CharacterControl이 프레임마다 한 번만 부른다.</summary>
        ControlIntent Read();

        /// <summary>이 소스가 조종을 막 넘겨받았다. 이월되면 안 되는 상태(눌려 있던 버튼 등)를 정리한다.</summary>
        void Begin();
    }

    /// <summary>조종이 바뀔 때 진행 중인 행동(예약된 공격, 속도 배율, 얼굴 돌리기)을 정리해야 하는 실행 컴포넌트.</summary>
    public interface IInterruptible
    {
        void CancelActions();
    }
}
