using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 엔딩 씬(JU38)의 결과 화면. 엔딩 컷신이 끝나거나 건너뛰면(CutscenePlayer.Finished, 후일담이 있으면 그 뒤) 「탈출 성공」과 던전에서 남긴 기록 줄(RunResult)을 띄운다.
    /// 모양은 게임 오버와 같은 ResultPanel이다. 버튼: 다시 하기(같은 직업으로 던전부터), 직업 선택.
    /// 엔딩 씬의 CutscenePlayer는 다음 씬을 비워 두어 이 화면이 다음 진행을 맡는다.
    /// </summary>
    public class EndingResultScreen : MonoBehaviour
    {
        private const string ClearedTitle = "ESCAPED";

        [SerializeField] private CutscenePlayer _player;
        [Tooltip("후일담 자막. 있으면 컷신 뒤 후일담까지 본 다음에 결과 화면을 띄운다")]
        [SerializeField] private EndingEpilogue _epilogue;
        [Tooltip("화면 공통 스타일 (06.ScriptableObjects/UI/UITheme)")]
        [SerializeField] private UIThemeData _theme;
        [Tooltip("다시 하기로 불러올 던전 씬")]
        [SerializeField] private string _dungeonSceneName = "Dungeon";
        [Tooltip("직업 선택 씬")]
        [SerializeField] private string _classSelectSceneName = "ClassSelect";

        private ResultPanel _panel;
        private bool _leaving;

        private void Awake()
        {
            UIKit.Use(_theme);
            _panel = ResultPanel.Create(transform, Restart, GoToClassSelect);
        }

        private void OnEnable()
        {
            if (_epilogue != null)
            {
                _epilogue.Finished += Show;
            }
            else if (_player != null)
            {
                _player.Finished += Show;
            }
        }

        private void OnDisable()
        {
            if (_epilogue != null)
            {
                _epilogue.Finished -= Show;
            }

            if (_player != null)
            {
                _player.Finished -= Show;
            }
        }

        private void Show()
        {
            _panel.Show(ClearedTitle, RunResult.Summary, true);
        }

        private void Restart()
        {
            // 같은 직업으로 다시 (GameFlow.Restart와 같은 초기화). 오프닝은 다시 보여 주지 않는다
            Leave(_dungeonSceneName);
        }

        private void GoToClassSelect()
        {
            Leave(_classSelectSceneName);
        }

        private void Leave(string sceneName)
        {
            if (_leaving)
            {
                return;
            }

            _leaving = true;
            TimeControl.Clear();
            GameSession.Reset();
            CompanionSession.Reset();
            RunResult.Clear();
            SceneFader.Load(sceneName);
        }
    }
}
