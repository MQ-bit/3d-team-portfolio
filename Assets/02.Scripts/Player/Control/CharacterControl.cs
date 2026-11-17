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

        /// <summary>켜져 있는 모든 조종 대상. 조종 전환이 씬을 뒤지지 않고 나머지를 AI로 돌릴 때 쓴다.</summary>
        public static IReadOnlyList<CharacterControl> All => Registered;

        public ControlMode Mode => _mode;
        public ControlIntent Intent { get; private set; }

        private void Awake()
        {
            _player = GetComponent<PlayerControl>();
            _ai = GetComponent<AIControl>();
            _health = GetComponent<IHealth>();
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
            Intent = source != null && !dead ? source.Read() : default;
        }

        /// <summary>조종을 바꾼다. 진행 중인 행동은 정리하고 새 소스는 깨끗한 상태로 시작한다.</summary>
        public void SetMode(ControlMode mode)
        {
            if (mode == _mode)
                return;

            foreach (IInterruptible interruptible in GetComponents<IInterruptible>())
                interruptible.CancelActions();

            _mode = mode;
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
