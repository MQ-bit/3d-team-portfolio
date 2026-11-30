using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 캐릭터마다 하나. 모드(Player/AI)에 맞는 입력 소스에서 매 프레임 의도를 읽어 둔다.
    /// 실행 코드는 Intent만 읽고, 조종 전환은 SetMode 한 곳으로만 한다.
    /// </summary>
    // 이동·조준·공격 코드가 같은 프레임의 Intent를 읽도록 그보다 먼저 돈다 (순서는 ControlOrder)
    // 입력 소스 둘(PlayerControl, AIControl)이 항상 같이 붙게 한다: 빠지면 그 모드에서 캐릭터가 조용히 안 움직인다
    [DefaultExecutionOrder(ControlOrder.Control)]
    [RequireComponent(typeof(PlayerControl), typeof(AIControl))]
    public class CharacterControl : MonoBehaviour
    {
        private static readonly List<CharacterControl> Registered = new List<CharacterControl>();

        [SerializeField] private ControlMode _mode = ControlMode.Player;

        private PlayerControl _player;
        private AIControl _ai;
        private IHealth _health;
        private IStatusReceiver _status;
        private Enemy.RescueKickPose _kick;
        private PlayerGrabEscape _grabEscape;   // 붙잡힘에서 풀려난 뒤 탈출 모션 중에는 행동을 막는다 (11/25)
        private PlayerAnimator _animator;   // 없으면(테스트 더미 등) 일어나는 모션·경직 검사를 건너뛴다

        // 경직 중에 누른 행동 하나를 기억했다가 경직이 끝나는 프레임에 내보낸다(눌렀는데 씹힌 느낌이 없게). 여러 개를 눌렀으면 마지막 것만 남긴다
        private enum Buffered
        {
            None,
            Heavy,
            SkillQ,
            SkillE,
            SkillR,
        }

        private Buffered _buffered;

        /// <summary>켜져 있는 모든 조종 대상. 조종 전환이 씬을 뒤지지 않고 나머지를 AI로 돌릴 때 쓴다.</summary>
        public static IReadOnlyList<CharacterControl> All => Registered;

        public ControlMode Mode => _mode;
        public ControlIntent Intent { get; private set; }

        private void Awake()
        {
            _player = GetComponent<PlayerControl>();
            _ai = GetComponent<AIControl>();
            _health = GetComponent<IHealth>();
            _status = GetComponent<IStatusReceiver>();
            TryGetComponent(out _animator);
            ApplyLayer();
            ActiveSource?.Begin();
        }

        private void OnEnable()
        {
            Registered.Add(this);
        }

        private void OnDisable()
        {
            Registered.Remove(this);
        }

        // 없는 소스는 진짜 null로 돌려준다 (Unity 객체의 가짜 null이 ?. 를 통과하지 않게)
        private IControlSource ActiveSource
        {
            get
            {
                if (_mode == ControlMode.Player)
                    return _player != null ? _player : null;
                return _ai != null ? _ai : null;
            }
        }

        private void Update()
        {
            IControlSource source = ActiveSource;
            // 쓰러진 동안에는 입력을 비운다: 이동·공격·회피·스킬이 나가지 않는다 (되살아나면 다시 읽는다)
            bool dead = _health != null && !_health.IsAlive;
            ControlIntent intent = source != null && !dead ? source.Read() : default;
            if (!dead)
                Restrain(ref intent);
            else
                _buffered = Buffered.None;
            Intent = intent;
        }

        // 맞은 뒤의 짧은 경직 동안: 평타·강공격·Q·E·R을 막고 마지막으로 누른 행동을 기억한다. 강한 피격이면 이동도 멈춘다.
        // 경직이 끝나는 프레임에 기억한 행동을 내보낸다. Space 회피와 조준은 막지 않는다(회피를 누르면 기억한 행동은 버린다).
        private void ApplyStagger(ref ControlIntent intent)
        {
            PlayerReaction.StaggerKind stagger = _animator != null ? _animator.Stagger : PlayerReaction.StaggerKind.None;
            if (stagger == PlayerReaction.StaggerKind.None)
            {
                switch (_buffered)
                {
                    case Buffered.Heavy: intent.HeavyPressed = true; break;
                    case Buffered.SkillQ: intent.SkillQPressed = true; break;
                    case Buffered.SkillE: intent.SkillEPressed = true; break;
                    case Buffered.SkillR: intent.SkillRPressed = true; break;
                }

                _buffered = Buffered.None;
                return;
            }

            if (intent.HeavyPressed) _buffered = Buffered.Heavy;
            if (intent.SkillQPressed) _buffered = Buffered.SkillQ;
            if (intent.SkillEPressed) _buffered = Buffered.SkillE;
            if (intent.SkillRPressed) _buffered = Buffered.SkillR;
            if (intent.DodgePressed) _buffered = Buffered.None;

            intent.BasicHeld = false;
            intent.HeavyPressed = false;
            intent.SkillQPressed = false;
            intent.SkillEPressed = false;
            intent.SkillRPressed = false;
            if (stagger == PlayerReaction.StaggerKind.Strong)
                intent.Move = default;
        }

        // 넘어짐·붙잡힘·구출 발차기·붙잡힘 탈출 모션 중에는 행동 입력을 비운다. 조준(AimPoint·AimRay)은 그대로 둔다.
        // 넘어짐 상태가 풀린 뒤에도 일어나는 모션이 끝날 때까지는 비운다(모션 중에 움직이거나 공격이 나가지 않게).
        // 붙잡힘일 때만 DodgePressed(Space)를 남긴다: PlayerGrabEscape가 연타 횟수를 센다. 회피 코드는 붙잡힘을 스스로 막는다.
        private void Restrain(ref ControlIntent intent)
        {
            bool grabbed = _status != null && _status.Has(StatusType.Grabbed);
            // RescueKickPose는 처음 구출할 때 실행 중에 붙으므로 Awake에서 캐시하지 않는다
            if (_kick == null)
                TryGetComponent(out _kick);
            bool kicking = _kick != null && _kick.IsPlaying;
            if (_grabEscape == null)
                TryGetComponent(out _grabEscape);
            kicking |= _grabEscape != null && _grabEscape.IsRecovering;
            bool gettingUp = _animator != null && _animator.IsGettingUp;
            if (!grabbed && !kicking && !gettingUp && !(_status != null && _status.Has(StatusType.Knockdown)))
            {
                ApplyStagger(ref intent);
                return;
            }

            _buffered = Buffered.None;   // 넘어짐·붙잡힘이 우선이다: 기억해 둔 행동은 버린다
            bool keepDodge = grabbed && intent.DodgePressed;
            intent.Move = default;
            intent.BasicHeld = false;
            intent.HeavyPressed = false;
            intent.DodgePressed = keepDodge;
            intent.SkillQPressed = false;
            intent.SkillEPressed = false;
            intent.SkillRPressed = false;
            intent.InteractPressed = false;
            intent.InteractHeld = false;
        }

        /// <summary>조종을 바꾼다. 진행 중인 행동은 정리하고 새 소스는 깨끗한 상태로 시작한다.</summary>
        public void SetMode(ControlMode mode)
        {
            if (mode == _mode)
                return;

            foreach (IInterruptible interruptible in GetComponents<IInterruptible>())
                interruptible.CancelActions();

            _mode = mode;
            _buffered = Buffered.None;
            Intent = default;
            ApplyLayer();
            ActiveSource?.Begin();
        }

        // 몸 콜라이더는 루트에 있다. 조종 중이면 Player, AI면 Companion 레이어로 둔다 (적 공격·쿼리 마스크가 이 레이어로 후보를 줄인다)
        private void ApplyLayer()
        {
            gameObject.layer = GameLayers.CharacterLayer(_mode);
        }
    }
}
