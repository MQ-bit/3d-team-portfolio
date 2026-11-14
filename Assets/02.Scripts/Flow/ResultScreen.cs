using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 임시 결과 화면 (JH09-2 탈출 성공, JH14 게임 오버). GameFlow.Ended를 듣고 표시하고, 버튼으로 GameFlow.Restart를 부른다.
    /// 참조는 한쪽 방향이다: 화면이 GameFlow를 알고, GameFlow는 화면을 모른다.
    /// 최종 UI(송재욱)나 통계 결과 화면(JH40)이 생기면 Ended를 듣는 새 화면으로 바꾼다.
    /// BoneCounter를 연결하면 제목 아래에 부순 뼈 수를 띄운다 (JH24, 선택).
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
        [Tooltip("선택. 연결하면 제목 아래에 부순 뼈 수를 띄운다 (JH24). 비우면 표시하지 않는다")]
        [SerializeField] private BoneCounter _boneCounter;
        [Tooltip("부순 뼈 줄의 위치 (제목·버튼과 같은 가운데 기준 px)와 글자 크기 (연출 값)")]
        [SerializeField] private Vector2 _bonesLinePosition = new Vector2(0f, -20f);
        [SerializeField] private int _bonesLineFontSize = 44;

        private Text _bonesLine;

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

            ShowBones();

            if (_root != null)
            {
                _root.SetActive(true);
            }
        }

        // 프리팹을 고치지 않도록 제목 글자를 복제해 같은 폰트·색으로 한 줄을 만든다
        private void ShowBones()
        {
            if (_boneCounter == null || _title == null)
            {
                return;
            }

            if (_bonesLine == null)
            {
                _bonesLine = Instantiate(_title, _title.transform.parent);
                _bonesLine.name = "Bones";
                _bonesLine.fontSize = _bonesLineFontSize;
                RectTransform rect = _bonesLine.rectTransform;
                rect.anchoredPosition = _bonesLinePosition;
                rect.sizeDelta = new Vector2(rect.sizeDelta.x, _bonesLineFontSize * 1.5f);
            }

            _bonesLine.text = $"부순 뼈 {_boneCounter.Count}";
        }
    }
}
