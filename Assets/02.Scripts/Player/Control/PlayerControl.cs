using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 플레이어 모드의 입력 소스. 키보드·마우스 의도(PlayerDeviceInput)를 이 캐릭터의 ControlIntent로 넘긴다.
    /// 조준점은 PlayerAim이 Intent.AimRay로 구한다. 실행 코드는 키를 읽지 않고 이 Intent만 읽는다.
    /// 숫자 키 1·2는 동료 지시(CompanionCommands)로 바로 넘긴다.
    /// </summary>
    public class PlayerControl : MonoBehaviour, IControlSource
    {
        private bool _waitRelease;

        public void Begin()
        {
            // 넘겨받는 순간 눌려 있던 클릭이 곧바로 평타로 이어지지 않게 한 번 뗄 때까지 기다린다
            _waitRelease = true;
        }

        public ControlIntent Read()
        {
            ControlIntent intent = PlayerDeviceInput.Current;

            if (!intent.BasicHeld)
                _waitRelease = false;
            intent.BasicHeld = intent.BasicHeld && !_waitRelease;

            // 숫자 키 동료 지시: 파티 단위 지시라 실행 코드가 아니라 창구로 바로 넘긴다. 결과 표시는 하지 않는다
            if (intent.Command1Pressed)
                CompanionCommands.TryCommand(0);
            if (intent.Command2Pressed)
                CompanionCommands.TryCommand(1);

            return intent;
        }
    }
}
