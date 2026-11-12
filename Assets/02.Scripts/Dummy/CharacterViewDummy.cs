using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 테스트 전용: 캐릭터 외형을 확인하는 더미. 제자리에서 천천히 돌며 대기 모션을 재생한다.
/// 애니메이터 컨트롤러 없이 클립을 직접 재생하므로 외형 전용 프리팹(Wizard 등)에 붙여 쓸 수 있다.
/// R: 자동 회전 켜기/끄기, ←/→: 직접 돌리기.
/// </summary>
public class CharacterViewDummy : MonoBehaviour
{
    [SerializeField] private Transform _model;
    [SerializeField] private AnimationClip _idle;
    [SerializeField] private float _turnSpeed = 30f;
    [SerializeField] private bool _autoTurn = true;

    private float _time;

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.rKey.wasPressedThisFrame)
            {
                _autoTurn = !_autoTurn;
            }

            float manual = (keyboard.rightArrowKey.isPressed ? 1f : 0f) - (keyboard.leftArrowKey.isPressed ? 1f : 0f);
            if (manual != 0f)
            {
                transform.Rotate(0f, manual * 120f * Time.deltaTime, 0f);
            }
        }

        if (_autoTurn)
        {
            transform.Rotate(0f, _turnSpeed * Time.deltaTime, 0f);
        }

        if (_idle != null && _model != null)
        {
            _time += Time.deltaTime;
            _idle.SampleAnimation(_model.gameObject, _time % _idle.length);
        }
    }

    private void OnGUI()
    {
        GUI.Label(new Rect(12f, 12f, 360f, 22f), "R: 자동 회전 " + (_autoTurn ? "끄기" : "켜기") + "   ←/→: 직접 돌리기");
    }
}
