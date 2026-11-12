using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// AI 모드의 입력 소스. 판단(전술, 길찾기, 타깃 선택)은 아직 없고, 밖에서 SetIntent로 의도를 넣어 주는 뼈대다.
    /// ...Pressed는 한 번 읽히면 지워져서 한 프레임만 true가 된다.
    /// </summary>
    public class AIControl : MonoBehaviour, IControlSource
    {
        private ControlIntent _intent;

        public void SetIntent(ControlIntent intent)
        {
            _intent = intent;
        }

        public void Begin()
        {
            _intent = default;
        }

        public ControlIntent Read()
        {
            ControlIntent result = _intent;
            _intent.HeavyPressed = false;
            _intent.DodgePressed = false;
            _intent.SkillQPressed = false;
            _intent.SkillEPressed = false;
            _intent.SkillRPressed = false;
            return result;
        }
    }
}
