using UnityEngine;
using UnityEngine.InputSystem;

namespace BoneBreaker
{
    /// <summary>
    /// 플레이어 모드의 입력 소스. 키보드·마우스를 읽어 ControlIntent를 만든다.
    /// 이동은 PlayerMovement와 같은 규칙(카메라 기준 WASD), 조준점은 PlayerAim이 구한 값을 쓴다.
    /// shortcut: 지금은 PlayerMovement와 이동 읽기가 겹친다. 실행 코드가 Intent를 읽게 바뀌면 그쪽 키 읽기를 지운다.
    /// </summary>
    public class PlayerControl : MonoBehaviour, IControlSource
    {
        private PlayerAim _aim;
        private Camera _camera;
        private bool _waitRelease;

        private void Awake()
        {
            _aim = GetComponent<PlayerAim>();
            _camera = Camera.main;
        }

        public void Begin()
        {
            // 넘겨받는 순간 눌려 있던 클릭이 곧바로 평타로 이어지지 않게 한 번 뗄 때까지 기다린다
            _waitRelease = true;
        }

        public ControlIntent Read()
        {
            var intent = new ControlIntent();
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (keyboard != null)
            {
                intent.Move = ReadMove(keyboard);
                intent.DodgePressed = keyboard.spaceKey.wasPressedThisFrame;
                intent.SkillQPressed = keyboard.qKey.wasPressedThisFrame;
                intent.SkillEPressed = keyboard.eKey.wasPressedThisFrame;
                intent.SkillRPressed = keyboard.rKey.wasPressedThisFrame;
            }

            if (mouse != null)
            {
                bool leftDown = mouse.leftButton.isPressed;
                if (!leftDown)
                    _waitRelease = false;
                intent.BasicHeld = leftDown && !_waitRelease;
                intent.HeavyPressed = mouse.rightButton.wasPressedThisFrame;
            }

            if (_aim != null)
            {
                intent.AimPoint = _aim.AimPoint;
                intent.HasAim = _aim.HasAimInput;
            }

            return intent;
        }

        private Vector3 ReadMove(Keyboard keyboard)
        {
            if (_camera == null)
                _camera = Camera.main;
            if (_camera == null)
                return Vector3.zero;

            float x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
            float y = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
            Vector3 forward = Vector3.ProjectOnPlane(_camera.transform.forward, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, forward);
            return Vector3.ClampMagnitude(forward * y + right * x, 1f);
        }
    }
}
