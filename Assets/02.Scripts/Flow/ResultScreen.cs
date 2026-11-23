using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 결과 화면 (JH09-2 탈출 성공, JH14 게임 오버). GameFlow.Ended를 듣고 표시한다.
    /// 참조는 한쪽 방향이다: 화면이 GameFlow를 알고, GameFlow는 화면을 모른다.
    /// BoneCounter(JH24)·RunStats(JH40)를 연결하면 제목 아래 한 줄에 처치 수·연계 횟수·플레이 시간을 띄운다 (선택).
    /// 탈출 성공이면 이 화면 대신 기록을 RunResult에 남기고 엔딩 컷신 씬(JU38)으로 넘어간다. 결과는 엔딩이 끝난 뒤 EndingResultScreen이 보여 준다.
    /// 모양은 엔딩 결과와 같은 ResultPanel(11/23)이다. 프리팹의 예전 결과 판(_root)은 숨겨 두기만 한다.
    /// </summary>
    public class ResultScreen : MonoBehaviour
    {
        private const string ClearedTitle = "탈출 성공";
        private const string GameOverTitle = "게임 오버";

        [SerializeField] private GameFlow _flow;
        [Tooltip("예전 결과 판. 결과는 ResultPanel이 보여 주므로 꺼 두기만 한다")]
        [SerializeField] private GameObject _root;
        [Tooltip("화면 공통 스타일 (06.ScriptableObjects/UI/UITheme)")]
        [SerializeField] private UIThemeData _theme;
        [Tooltip("선택. 연결하면 기록 줄에 부순 뼈(처치) 수를 띄운다 (JH24). 비우면 빼고 표시한다")]
        [SerializeField] private BoneCounter _boneCounter;
        [Tooltip("선택. 연결하면 기록 줄에 플레이 시간과 연계 횟수를 띄운다 (JH40). 비우면 빼고 표시한다")]
        [SerializeField] private RunStats _runStats;
        [Tooltip("탈출 성공 시 넘어갈 엔딩 컷신 씬 (JU38). 비우거나 Build Settings에 없으면 이 화면을 바로 띄운다")]
        [SerializeField] private string _endingSceneName = "Ending";
        [Tooltip("직업 선택 버튼으로 갈 씬")]
        [SerializeField] private string _classSelectSceneName = "ClassSelect";

        private ResultPanel _panel;

        private void Awake()
        {
            if (_root != null)
            {
                _root.SetActive(false);
            }

            UIKit.Use(_theme);
            if (_flow == null)
            {
                Debug.LogError($"[ResultScreen] {name}: GameFlow가 비어 있습니다.", this);
                return;
            }

            _panel = ResultPanel.Create(transform, _flow.Restart, GoToClassSelect);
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

            bool cleared = result == RunState.Cleared;
            _panel.Show(cleared ? ClearedTitle : GameOverTitle, BuildStatsLine(result), cleared);
        }

        private void GoToClassSelect()
        {
            TimeControl.Clear();
            GameSession.Reset();
            CompanionSession.Reset();
            RunResult.Clear();
            SceneFader.Load(_classSelectSceneName);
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
            SceneFader.Load(_endingSceneName);
            return true;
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
