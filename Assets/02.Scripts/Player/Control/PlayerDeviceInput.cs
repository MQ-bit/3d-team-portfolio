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
        private static bool _waitLeftRelease;    // 멈춤이 풀린 뒤 좌클릭을 한 번 뗄 때까지 기본 공격을 받지 않는다
        private static bool _waitRightRelease;   // 같은 이유로 우클릭(강공격)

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
            // 게임이 멈춘 동안(레벨업 카드·캐릭터 책 등)에는 조작을 받지 않는다:
            // 멈춘 사이 누른 스킬이 카드 위 커서로 조준돼, 닫히는 순간 엉뚱한 자리로 시전되던 문제를 막는다
            if (TimeControl.IsPaused)
            {
                // 멈춘 화면에서 누른 마우스(레벨업 카드를 고른 클릭 등)가 풀리자마자 공격으로 이어지지 않게, 풀린 뒤 한 번 뗄 때까지 받지 않는다
                _waitLeftRelease = true;
                _waitRightRelease = true;
                return intent;
            }

            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            Camera camera = Camera.main;
            bool purchase = keyboard != null && keyboard.ctrlKey.isPressed;

            if (keyboard != null)
            {
                intent.Move = ReadMove(keyboard, camera);
                intent.DodgePressed = keyboard.spaceKey.wasPressedThisFrame;
                // 11/26: 자리·방향을 고르는 스킬은 누르는 동안 조준하고 떼면 시전한다 (SkillAimView가 정한다)
                intent.SkillQPressed = ResolveSkill(SkillSlot.Q, keyboard.qKey, purchase);
                intent.SkillEPressed = ResolveSkill(SkillSlot.E, keyboard.eKey, purchase);
                intent.SkillRPressed = ResolveSkill(SkillSlot.R, keyboard.rKey, purchase);
                intent.InteractPressed = keyboard.fKey.wasPressedThisFrame;
                intent.InteractHeld = keyboard.fKey.isPressed;
                // 11/26 회의: 숫자 키 동료 궁극기 지시를 뺐다 (Command1·2는 늘 false)
            }

            if (mouse != null)
            {
                // 11/28 (송재현): 마우스가 클릭을 받는 HUD 칸(스킬 칸·미니맵) 위면 좌·우클릭을 공격으로 넘기지 않는다
                bool overHud = UIPointerBlock.Active;
                // 레벨업 카드를 고른 클릭이 멈춤이 풀리자마자 공격으로 이어지지 않게, 눌린 버튼은 한 번 뗄 때까지 무시한다
                _waitLeftRelease &= mouse.leftButton.isPressed;
                _waitRightRelease &= mouse.rightButton.isPressed || mouse.rightButton.wasReleasedThisFrame;
                intent.BasicHeld = mouse.leftButton.isPressed && !overHud && !_waitLeftRelease;
                // 11/27: 우클릭(광전사·마법사·쌍석궁)도 스킬처럼 누르는 동안 조준하고 떼면 시전한다
                // 조준기에는 누름·뗌을 그대로 넘겨(조준이 걸린 채 남지 않게) 시전만 막는다
                intent.HeavyPressed = !_waitRightRelease && ResolveSkill(SkillSlot.Heavy, mouse.rightButton, purchase) && !overHud;
                if (camera != null)
                {
                    intent.AimRay = camera.ScreenPointToRay(mouse.position.ReadValue());
                    intent.HasAimRay = true;
                }
            }

            return intent;
        }

        // 조준기가 있으면 누름·뗌을 넘겨 시전할 프레임을 받는다. 없으면 누르는 순간 시전
        private static bool ResolveSkill(SkillSlot slot, UnityEngine.InputSystem.Controls.ButtonControl key, bool purchaseHeld)
        {
            SkillAimView aim = SkillAimView.Current;
            return aim != null && aim.isActiveAndEnabled
                ? aim.Resolve(slot, key.wasPressedThisFrame, key.wasReleasedThisFrame, purchaseHeld)
                : key.wasPressedThisFrame;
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
