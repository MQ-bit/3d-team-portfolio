using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 캐릭터마다 하나. 모드(Player/AI)에 맞는 입력 소스에서 매 프레임 의도를 읽어 둔다.
    /// 실행 코드는 Intent만 읽고, 조종 전환은 SetMode 한 곳으로만 한다.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class CharacterControl : MonoBehaviour
    {
        [SerializeField] private ControlMode _mode = ControlMode.Player;

        private PlayerControl _player;
        private AIControl _ai;

        public ControlMode Mode => _mode;
        public ControlIntent Intent { get; private set; }

        private void Awake()
        {
            _player = GetComponent<PlayerControl>();
            _ai = GetComponent<AIControl>();
            ActiveSource?.Begin();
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
            Intent = source != null ? source.Read() : default;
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
            ActiveSource?.Begin();
        }
    }
}
