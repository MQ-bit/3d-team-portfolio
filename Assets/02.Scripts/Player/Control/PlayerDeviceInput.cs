using UnityEngine;
using UnityEngine.InputSystem;

namespace BoneBreaker
{
    /// <summary>
    /// 캐릭터 조작 키·마우스를 읽는 유일한 곳. 한 프레임에 한 번만 읽어 ControlIntent로 돌려준다.
    /// 조종 구조가 있는 캐릭터는 PlayerControl이 이 값을 Intent로 넘기고, 조종 구조가 없는 테스트 더미는 실행 코드가 이 값을 직접 쓴다.
    /// 키 배치를 바꿀 때는 여기만 고친다. 커서·핑 휠처럼 화면 UI를 다루는 입력은 각자 읽는다.
    /// </summary>
    public static class PlayerDeviceInput
    {
        private static int _frame = -1;
        private static ControlIntent _intent;

        /// <summary>이번 프레임의 키보드·마우스 의도. BasicHeld의 "조종 넘겨받은 직후 한 번 떼기"는 PlayerControl이 따로 처리한다.</summary>
        public static ControlIntent Current
        {
            get
            {
                if (_frame != Time.frameCount)
                {
                    _frame = Time.frameCount;
                    _intent = Read();
                }

                return _intent;
            }
        }

        private static ControlIntent Read()
        {
            var intent = new ControlIntent();
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            Camera camera = Camera.main;
            bool shop = false;

            if (keyboard != null)
            {
                intent.Move = ReadMove(keyboard, camera);
                // Ctrl을 누르고 있으면 Q·E·R·T·Space·좌클릭·우클릭은 스킬·특성 바로 구매 단축키다 (UI_TraitBar). 스킬·공격은 나가지 않는다
                shop = UI_TraitBar.IsShopHeld(keyboard);
                intent.DodgePressed = !shop && keyboard.spaceKey.wasPressedThisFrame;
                intent.SkillQPressed = !shop && keyboard.qKey.wasPressedThisFrame;
                intent.SkillEPressed = !shop && keyboard.eKey.wasPressedThisFrame;
                intent.SkillRPressed = !shop && keyboard.rKey.wasPressedThisFrame;
                intent.InteractPressed = keyboard.fKey.wasPressedThisFrame;
                intent.InteractHeld = keyboard.fKey.isPressed;
                intent.Command1Pressed = keyboard.digit1Key.wasPressedThisFrame;
                intent.Command2Pressed = keyboard.digit2Key.wasPressedThisFrame;
            }

            if (mouse != null)
            {
                intent.BasicHeld = !shop && mouse.leftButton.isPressed;
                intent.HeavyPressed = !shop && mouse.rightButton.wasPressedThisFrame;
                if (camera != null)
                {
                    intent.AimRay = camera.ScreenPointToRay(mouse.position.ReadValue());
                    intent.HasAimRay = true;
                }
            }

            return intent;
        }

        // 카메라 기준 WASD
        private static Vector3 ReadMove(Keyboard keyboard, Camera camera)
        {
            if (camera == null)
                return Vector3.zero;

            float x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
            float y = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
            Vector3 forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, forward);
            return Vector3.ClampMagnitude(forward * y + right * x, 1f);
        }
    }
}
