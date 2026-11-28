using BoneBreaker.Indicators;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BoneBreaker
{
    /// <summary>
    /// 핑 입력과 핑 휠 UI (MG12-2·JU31, 기획 정리 3장 조작). 핑 키는 Shift(좌·우)다 (11/23: V·왼쪽 Ctrl을 빼고 G로 통일 → 11/28 Shift로 변경. Ctrl은 스킬·특성 바로 구매 단축키).
    /// Shift를 누르는 순간 커서 위치가 핑 위치로 고정된다. PingQuickTapSeconds 안에 톡 떼면 휠 없이 공격 핑.
    /// 계속 누르고 있거나 마우스를 움직이면 휠이 뜨고 게임이 느려진다(CombatRulesData.PingWheelTimeScale).
    /// 마우스 방향으로 핑을 고르고 Shift를 떼면 찍힌다. 휠 가운데에서 떼면 취소. 휠이 열린 동안 Esc 또는 우클릭도 취소.
    /// 휠 배치: 왼쪽 공격, 위 회피, 오른쪽 이동, 아래 방어.
    /// 핑은 공통 창구 Pings.Board로만 찍는다 (대상 붙이기는 보드가 맡는다, 공통 인터페이스 8-1).
    /// 11/28: 핑 위치는 스킬 조준과 같은 계산(SkillAimView.CursorOnGround, 조종 영웅 발 높이 평면)으로 정한다.
    /// 예전엔 커서 레이가 처음 닿는 면에 찍어 벽 윗면에 핑이 올라갔다. 누르는 동안 그 자리에 핑이 붙는 범위(PingSnapRadius)를
    /// 스킬 범위처럼 바닥 표시(GroundIndicator, 조종 영웅 직업 색)로 보여 주고, 휠에서 고른 핑 종류 색으로 바꾼다.
    /// </summary>
    public class PingInput : MonoBehaviour
    {
        // 휠 가운데 취소 영역 (화면 픽셀, UI 배치 값)
        private const float DeadZonePixels = 40f;

        // 핑 키 (11/28 G → Shift. 왼쪽·오른쪽 Shift 둘 다)
        private static readonly Key[] PingKeys = { Key.LeftShift, Key.RightShift };

        [Tooltip("톡 누르기 시간, 휠 슬로우 배율과 최대 시간을 읽는다 (06.ScriptableObjects/Rules/CombatRules)")]
        [SerializeField] private CombatRulesData _rules;

        private readonly PingWheelView _view = new PingWheelView();

        private bool _open;
        private bool _wheelShown;
        private bool _slowed;
        private float _openedAt;
        private float _shownAt;
        private Vector2 _wheelCenter;
        private Vector3 _worldPoint;
        private Key _openKey;
        private GroundIndicator _area;

        public bool IsOpen => _open;

        private void Awake()
        {
            if (_rules == null)
            {
                Debug.LogError($"[PingInput] {name}: CombatRulesData가 연결되지 않아 핑 입력을 끕니다.", this);
                enabled = false;
            }
        }

        private void OnDisable()
        {
            Close();
        }

        private void Update()
        {
            // 결과 화면처럼 게임이 멈춘 동안에는 핑을 받지 않는다 (휠이 열려 있었으면 닫는다)
            if (TimeControl.IsPaused)
            {
                if (_open)
                    Close();
                return;
            }

            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keyboard == null || mouse == null)
                return;

            // 핑 시스템이 없거나 핑을 다 썼으면 휠도 열지 않는다 (슬로우도 걸리지 않음)
            IPingBoard board = Pings.Board;
            if (!_open && TryGetPressedPingKey(keyboard, out Key pressed) && board != null && board.CanIssue)
            {
                _openKey = pressed;
                Open(mouse.position.ReadValue());
                return;
            }

            if (!_open)
                return;

            // 휠을 연 키를 뗄 때 찍는다. 열려 있는 동안 다른 핑 키는 무시한다
            bool held = keyboard[_openKey].isPressed;

            if (keyboard.escapeKey.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)
            {
                Close();
                return;
            }

            Vector2 offset = mouse.position.ReadValue() - _wheelCenter;

            // 톡 누를 때 휠이 번쩍이지 않도록, 0.2초가 지나거나 마우스가 가운데를 벗어나면 휠을 띄우고 느려진다
            if (!_wheelShown && (Time.unscaledTime - _openedAt >= _rules.PingQuickTapSeconds || offset.magnitude >= DeadZonePixels))
            {
                _wheelShown = true;
                _shownAt = Time.unscaledTime;
                SetSlow(true);
                SoundManager.Play(SoundId.UI_PingWheel);
            }

            // 계속 누르고 있어 시간을 멈추는 남용 방지: 2초(실제 시간)가 지나면 속도만 원래대로
            if (_slowed && Time.unscaledTime - _shownAt > _rules.PingWheelMaxSeconds)
                SetSlow(false);

            // 바닥 표시 색을 휠에서 가리키는 핑 종류로 (가운데 = 취소는 직업 색)
            if (_wheelShown && _area != null)
            {
                if (TryPick(offset, out PingType hovered))
                    TintArea(hovered);
                else
                    _area.ResetColor();
            }

            if (!held)
            {
                bool quickTap = !_wheelShown;
                Close();
                if (quickTap)
                    Issue(PingType.Attack);
                else if (TryPick(offset, out PingType type))
                    Issue(type);
                // 휠 가운데에서 떼면 취소
            }
        }

        // 이번 프레임에 눌린 핑 키. 여럿이면 PingKeys 순서로 첫 번째
        private static bool TryGetPressedPingKey(Keyboard keyboard, out Key pressed)
        {
            foreach (Key key in PingKeys)
            {
                if (keyboard[key].wasPressedThisFrame)
                {
                    pressed = key;
                    return true;
                }
            }

            pressed = default;
            return false;
        }

        private void Open(Vector2 screen)
        {
            // 스킬 조준과 같은 계산: 조종 영웅 발 높이 평면에서 커서가 가리키는 곳 (벽 윗면에 올라가지 않는다)
            if (!Party.HasPlayer || Party.Player.Object == null)
                return;

            Vector3 origin = Party.Player.Object.transform.position;
            _worldPoint = SkillAimView.CursorOnGround(origin);

            _open = true;
            _wheelShown = false;
            _openedAt = Time.unscaledTime;
            _wheelCenter = screen;
            ShowArea(Party.Player.Class);
        }

        private void Close()
        {
            _open = false;
            _wheelShown = false;
            SetSlow(false);
            GroundIndicator.Release(ref _area);
        }

        // 핑이 붙는 범위를 스킬 범위처럼 바닥에 보인다. 색은 지금 고른 핑 종류 (톡 누르기 = 공격)
        private void ShowArea(ClassType classType)
        {
            SkillAimView aim = SkillAimView.Current;
            IndicatorStyle style = aim != null ? aim.GetStyle(classType) : null;
            if (style == null)
                return;

            _area = GroundIndicator.Get(style, gameObject).Circle(_worldPoint, _rules.PingSnapRadius).SetFill(1f);
            TintArea(PingType.Attack);
        }

        private void TintArea(PingType type)
        {
            if (_area != null)
                _area.SetColor(PingNames.ColorOf(type));
        }

        private void SetSlow(bool slow)
        {
            _slowed = slow;
            if (slow)
                TimeControl.Set(this, _rules.PingWheelTimeScale);
            else
                TimeControl.Release(this);
        }

        /// <returns>가운데(데드존)면 false = 취소</returns>
        private static bool TryPick(Vector2 offset, out PingType type)
        {
            type = PingType.Attack;
            if (offset.magnitude < DeadZonePixels)
                return false;

            // 화면 좌표: 왼쪽 = 공격, 위 = 회피, 오른쪽 = 이동, 아래 = 방어
            if (Mathf.Abs(offset.x) > Mathf.Abs(offset.y))
                type = offset.x < 0f ? PingType.Attack : PingType.Move;
            else
                type = offset.y > 0f ? PingType.Avoid : PingType.Defend;

            return true;
        }

        // 핑 키를 누른 순간 고정한 지점에 찍는다. 그 주변 대상에 붙이는 일은 핑 보드가 한다
        private void Issue(PingType type)
        {
            Pings.Board?.Issue(type, _worldPoint);
        }

        // ---------------------------------------------------------------- 휠 그리기

        private void OnGUI()
        {
            if (!_open || !_wheelShown || Event.current.type != EventType.Repaint)
                return;

            GUI.depth = -10;   // 다른 디버그 GUI 위에 그린다
            Vector2 mouse = Mouse.current != null ? Mouse.current.position.ReadValue() : _wheelCenter;
            Vector2 offset = mouse - _wheelCenter;
            bool picked = TryPick(offset, out PingType hovered);

            // 화면 좌표(아래가 0) → GUI 좌표(위가 0)
            var center = new Vector2(_wheelCenter.x, Screen.height - _wheelCenter.y);
            var guiMouse = new Vector2(mouse.x, Screen.height - mouse.y);
            _view.Draw(center, guiMouse, picked ? hovered : (PingType?)null, Time.unscaledTime - _shownAt);
        }
    }
}
