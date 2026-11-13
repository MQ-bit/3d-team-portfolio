using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BoneBreaker
{
    /// <summary>
    /// G 핑 휠 (기획 정리 3장 조작. 처음 안은 Ctrl이었으나 11/11 테스트 후 G로 바꿨다).
    /// G를 누르는 순간 커서 위치가 핑 위치로 고정된다. 0.2초 안에 톡 떼면 휠 없이 공격 핑.
    /// 계속 누르고 있거나 마우스를 움직이면 휠이 뜨고 게임이 0.3배로 느려진다. 마우스 방향으로 핑을 고르고 G를 떼면 찍힌다.
    /// 휠 가운데에서 떼면 취소. 휠이 열린 동안 Esc 또는 우클릭도 취소.
    /// 휠 배치: 왼쪽 공격, 위 회피, 오른쪽 이동, 아래 방어 (경계는 휠에서 뺐다).
    /// </summary>
    public class PingInput : MonoBehaviour
    {
        private const float DeadZonePixels = 40f;
        private const float QuickTapSeconds = 0.2f;
        private const float MaxSlowSeconds = 2f;
        private const float SlowScale = 0.3f;
        private const float SnapRadius = 1.5f;

        private readonly Collider[] _overlaps = new Collider[32];
        private readonly List<(IPingTarget target, PingTargetKind kind, float sqr)> _candidates = new List<(IPingTarget, PingTargetKind, float)>();

        private readonly PingWheelView _view = new PingWheelView();

        private bool _open;
        private bool _wheelShown;
        private bool _slowed;
        private float _openedAt;
        private float _shownAt;
        private Vector2 _wheelCenter;
        private Vector3 _worldPoint;

        public bool IsOpen => _open;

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

            bool held = keyboard.gKey.isPressed;
            // 핑을 다 썼으면 휠도 열지 않는다 (슬로우도 걸리지 않음)
            if (!_open && keyboard.gKey.wasPressedThisFrame && PingBoard.CheckCharge())
            {
                Open(mouse.position.ReadValue());
                return;
            }

            if (!_open)
                return;

            if (keyboard.escapeKey.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)
            {
                Close();
                return;
            }

            Vector2 offset = mouse.position.ReadValue() - _wheelCenter;

            // 톡 누를 때 휠이 번쩍이지 않도록, 0.2초가 지나거나 마우스가 가운데를 벗어나면 휠을 띄우고 느려진다
            if (!_wheelShown && (Time.unscaledTime - _openedAt >= QuickTapSeconds || offset.magnitude >= DeadZonePixels))
            {
                _wheelShown = true;
                _shownAt = Time.unscaledTime;
                SetSlow(true);
            }

            // 계속 누르고 있어 시간을 멈추는 남용 방지: 2초(실제 시간)가 지나면 속도만 원래대로
            if (_slowed && Time.unscaledTime - _shownAt > MaxSlowSeconds)
                SetSlow(false);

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

        private void Open(Vector2 screen)
        {
            Camera cam = Camera.main;
            if (cam == null)
                return;

            Ray ray = cam.ScreenPointToRay(screen);
            if (Physics.Raycast(ray, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore))
            {
                _worldPoint = hit.point;
            }
            else
            {
                var ground = new Plane(Vector3.up, Vector3.zero);
                if (!ground.Raycast(ray, out float enter))
                    return;

                _worldPoint = ray.GetPoint(enter);
            }

            CollectCandidates();
            _open = true;
            _wheelShown = false;
            _openedAt = Time.unscaledTime;
            _wheelCenter = screen;
        }

        private void Close()
        {
            _open = false;
            _wheelShown = false;
            SetSlow(false);
        }

        private void SetSlow(bool slow)
        {
            _slowed = slow;
            if (slow)
                TimeControl.Set(this, SlowScale);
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

        // ---------------------------------------------------------------- 대상 고르기 (스냅)

        private void Issue(PingType type)
        {
            IPingTarget target = PickTarget(type, out PingTargetKind kind);
            Vector3 point = target != null ? target.PingTransform.position : _worldPoint;
            PingBoard.Issue(type, point, target, kind, Time.time);
        }

        /// <summary>
        /// G를 누른 순간 핑 위치 1.5m 안에 있던 대상을 기억한다. 휠을 고르는 동안 대상이 움직여도 놓치지 않는다.
        /// </summary>
        private void CollectCandidates()
        {
            _candidates.Clear();
            int count = Physics.OverlapSphereNonAlloc(_worldPoint, SnapRadius, _overlaps, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                IPingTarget candidate = _overlaps[i].GetComponentInParent<IPingTarget>();
                if (candidate == null || !candidate.IsPingAlive || candidate.PingKind == PingTargetKind.Self)
                    continue;

                AddCandidate(candidate, candidate.PingKind);
            }

            // 플레이어 자신
            if (Party.HasPlayer)
            {
                Transform player = Party.Player.Object.transform;
                if (CombatRegistry.FlatSqr(player.position - _worldPoint) <= SnapRadius * SnapRadius)
                    AddCandidate(PlayerPingTarget.For(player.gameObject), PingTargetKind.Self);
            }
        }

        private void AddCandidate(IPingTarget target, PingTargetKind kind)
        {
            for (int i = 0; i < _candidates.Count; i++)
            {
                if (_candidates[i].target == target)
                    return;
            }

            _candidates.Add((target, kind, CombatRegistry.FlatSqr(target.PingTransform.position - _worldPoint)));
        }

        /// <summary>기억해 둔 대상 중 핑 종류별 우선순위가 가장 높은 것 (기획 초안 3.3).</summary>
        private IPingTarget PickTarget(PingType type, out PingTargetKind kind)
        {
            IPingTarget best = null;
            int bestRank = int.MaxValue;
            float bestSqr = float.MaxValue;
            kind = PingTargetKind.Ground;
            foreach ((IPingTarget target, PingTargetKind targetKind, float sqr) in _candidates)
            {
                if ((target as Object) == null || !target.IsPingAlive)
                    continue;

                int rank = Rank(type, targetKind);
                if (rank < bestRank || (rank == bestRank && sqr < bestSqr))
                {
                    best = target;
                    bestRank = rank;
                    bestSqr = sqr;
                    kind = targetKind;
                }
            }

            return best;
        }

        private static int Rank(PingType type, PingTargetKind kind)
        {
            bool special = kind == PingTargetKind.Brute || kind == PingTargetKind.Rogue;
            switch (type)
            {
                case PingType.Defend:
                case PingType.Move:
                    // 아군·기믹 우선
                    if (kind == PingTargetKind.Ally) return 0;
                    if (kind == PingTargetKind.Self) return 1;
                    if (kind == PingTargetKind.Gimmick) return 2;
                    return special ? 3 : 4;
                case PingType.Avoid:
                    // 회피는 적("피해")과 동료("조심해") 모두 뜻이 있어서 커서에 가장 가까운 쪽을 고른다
                    if (special || kind == PingTargetKind.Minion || kind == PingTargetKind.Ally) return 0;
                    if (kind == PingTargetKind.Self) return 1;
                    return 2;
                default:
                    // 적 우선 (특수 몬스터 > 잡몹)
                    if (special) return 0;
                    if (kind == PingTargetKind.Minion) return 1;
                    if (kind == PingTargetKind.Ally) return 2;
                    if (kind == PingTargetKind.Self) return 3;
                    return 4;
            }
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
