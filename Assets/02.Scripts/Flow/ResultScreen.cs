using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 임시 결과 화면 (JH09-2 탈출 성공, JH14 게임 오버). GameFlow.Ended를 듣고 표시하고, 버튼으로 GameFlow.Restart를 부른다.
    /// 참조는 한쪽 방향이다: 화면이 GameFlow를 알고, GameFlow는 화면을 모른다.
    /// 최종 UI(송재욱)나 통계 결과 화면(JH40)이 생기면 Ended를 듣는 새 화면으로 바꾼다.
    /// BoneCounter(JH24)·RunStats(JH40)를 연결하면 제목 아래 한 줄에 처치 수·연계 횟수·플레이 시간을 띄운다 (선택).
    /// 탈출 성공이면 이 화면 대신 기록을 RunResult에 남기고 엔딩 컷신 씬(JU38)으로 넘어간다. 결과는 엔딩이 끝난 뒤 EndingResultScreen이 보여 준다.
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
        [Tooltip("선택. 연결하면 기록 줄에 부순 뼈(처치) 수를 띄운다 (JH24). 비우면 빼고 표시한다")]
        [SerializeField] private BoneCounter _boneCounter;
        [Tooltip("선택. 연결하면 기록 줄에 플레이 시간과 연계 횟수를 띄운다 (JH40). 비우면 빼고 표시한다")]
        [SerializeField] private RunStats _runStats;
        [Tooltip("기록 줄의 위치 (제목·버튼과 같은 가운데 기준 px)와 글자 크기 (연출 값)")]
        [SerializeField] private Vector2 _statsLinePosition = new Vector2(0f, -20f);
        [SerializeField] private int _statsLineFontSize = 40;
        [Tooltip("탈출 성공 시 넘어갈 엔딩 컷신 씬 (JU38). 비우거나 Build Settings에 없으면 이 화면을 바로 띄운다")]
        [SerializeField] private string _endingSceneName = "Ending";

        private Text _statsLine;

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
            if (result == RunState.Cleared && TryLoadEnding())
            {
                return;
            }

            if (_title != null)
            {
                _title.text = result == RunState.Cleared ? ClearedTitle : GameOverTitle;
            }

            ShowStats(result);

            if (_root != null)
            {
                _root.SetActive(true);
            }
        }

        // 기록을 남기고 엔딩 씬으로 넘어간다. GameFlow가 멈춰 둔 시간은 씬을 넘기 전에 풀어 엔딩 Timeline이 돈다
        private bool TryLoadEnding()
        {
            if (string.IsNullOrEmpty(_endingSceneName) || !Application.CanStreamedLevelBeLoaded(_endingSceneName))
            {
                return false;
            }

            RunResult.SetCleared(BuildStatsLine(RunState.Cleared));
            TimeControl.Clear();
            SceneManager.LoadScene(_endingSceneName);
            return true;
        }

        private void ShowStats(RunState result)
        {
            string line = BuildStatsLine(result);
            if (string.IsNullOrEmpty(line) || _title == null)
            {
                return;
            }

            if (_statsLine == null)
            {
                // 프리팹을 고치지 않도록 제목 글자를 복제해 같은 폰트·색으로 한 줄을 만든다
                _statsLine = Instantiate(_title, _title.transform.parent);
                _statsLine.name = "Stats";
                _statsLine.fontSize = _statsLineFontSize;
                RectTransform rect = _statsLine.rectTransform;
                rect.anchoredPosition = _statsLinePosition;
                rect.sizeDelta = new Vector2(rect.sizeDelta.x, _statsLineFontSize * 1.5f);
            }

            _statsLine.text = line;
        }

        // 기록 줄: "부순 뼈 23    연계 5회    4:07". 연결된 기록만 넣고, 디버그 로그에도 같은 값을 남긴다 (JH40 완료 기준)
        private string BuildStatsLine(RunState result)
        {
            var parts = new System.Collections.Generic.List<string>(3);
            if (_boneCounter != null)
            {
                parts.Add($"부순 뼈 {_boneCounter.Count}");
            }

            if (_runStats != null)
            {
                parts.Add($"연계 {_runStats.ComboHits}회");
                parts.Add(_runStats.PlayTimeText);
            }

            if (parts.Count == 0)
            {
                return string.Empty;
            }

            Debug.Log($"[ResultScreen] {result}: 처치 {(_boneCounter != null ? _boneCounter.Count.ToString() : "-")}, " +
                      $"연계 {(_runStats != null ? _runStats.ComboHits.ToString() : "-")}, " +
                      $"시간 {(_runStats != null ? $"{_runStats.PlayTimeText} ({_runStats.PlaySeconds:F1}초)" : "-")}", this);

            return string.Join("    ", parts);
        }
    }
}
