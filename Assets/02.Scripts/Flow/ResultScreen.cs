using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 임시 결과 화면 (JH09-2 탈출 성공, JH14 게임 오버). GameFlow.Ended를 듣고 표시하고, 버튼으로 GameFlow.Restart를 부른다.
    /// 참조는 한쪽 방향이다: 화면이 GameFlow를 알고, GameFlow는 화면을 모른다.
    /// 최종 UI(송재욱)나 통계 결과 화면(JH40)이 생기면 Ended를 듣는 새 화면으로 바꾼다.
    /// </summary>
    public class ResultScreen : MonoBehaviour
    {
        private const string ClearedTitle = "탈출 성공";
        private const string GameOverTitle = "게임 오버";

        [SerializeField] private GameFlow _flow;
        [Tooltip("처음엔 꺼 두고 결과가 나오면 켠다")]
        [SerializeField] private GameObject _root;
        [SerializeField] private Text _title;
        [SerializeField] private Button _restartButton;

        private void Awake()
        {
            if (_root != null)
            {
                _root.SetActive(false);
            }

            if (_flow == null)
            {
                Debug.LogError($"[ResultScreen] {name}: GameFlow가 비어 있습니다.", this);
                return;
            }

            if (_restartButton != null)
            {
                _restartButton.onClick.AddListener(_flow.Restart);
            }
        }

        private void OnEnable()
        {
            if (_flow != null)
            {
                _flow.Ended += Show;
            }
        }

        private void OnDisable()
        {
            if (_flow != null)
            {
                _flow.Ended -= Show;
            }
        }

        private void Show(RunState result)
        {
            if (_title != null)
            {
                _title.text = result == RunState.Cleared ? ClearedTitle : GameOverTitle;
            }

            if (_root != null)
            {
                _root.SetActive(true);
            }
        }
    }
}
