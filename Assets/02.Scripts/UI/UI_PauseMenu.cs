using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 게임 중 Esc 메뉴. Esc로 열고 닫으며, 열려 있는 동안 게임을 멈춘다(TimeControl).
    /// [계속하기] [설정](타이틀과 같은 UI_SettingsPanel) [처음부터] [타이틀로]. 처음부터·타이틀로는 확인 창을 한 번 더 띄운다.
    /// 지도·캐릭터 책·결과 화면처럼 이미 시간을 멈춘 화면, 느려진 연출, 스킵 확인 창, 핑 휠, 레벨업 카드가 떠 있으면 그쪽이 Esc를 쓰므로 열지 않는다.
    /// 11/29 (송재현): 멈춘 동안 배경음악까지 모든 소리를 멈춘다 (AudioListener.pause). 계속하거나 씬을 떠나면 되돌린다.
    /// HUD_Canvas에 붙인다. 화면은 자기 캔버스로 실행할 때 만든다 (배치·크기는 연출 값).
    /// </summary>
    public class UI_PauseMenu : MonoBehaviour
    {
        // 연출 값 (기준 해상도 1920×1080)
        private const int SortingOrder = 105;   // 결과 화면(100) 위, 설정(110)·페이드(1000) 아래
        private static readonly Vector2 PanelSize = new Vector2(560f, 560f);
        private const float ButtonGap = 84f;
        private static readonly Vector2 ButtonSize = new Vector2(280f, 70f);   // 테두리(약 50) 안쪽에 네 개가 들어가게 테마 버튼보다 작게
        private static readonly Vector2 ConfirmSize = new Vector2(600f, 320f);
        private static readonly Vector2 ConfirmButtonSize = new Vector2(200f, 64f);

        [Tooltip("[타이틀로]가 불러올 씬 (Build Settings에 들어 있어야 한다)")]
        [SerializeField] private string _titleSceneName = "Title";

        private CanvasGroup _group;
        private GameObject _confirm;   // 처음부터·타이틀로 나갈지 묻는 창 (뜨는 동안 메뉴 판은 숨긴다)
        private Text _confirmQuestion;
        private Text _confirmNote;
        private System.Action _confirmAction;
        private GameObject _menuPanel;
        private UI_SettingsPanel _settings;
        private bool _settingsWasOpen;
        private bool _blockedLastFrame;
        private bool _leaving;

        public bool IsOpen => _group != null && _group.gameObject.activeSelf;

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || _leaving || !keyboard.escapeKey.wasPressedThisFrame)
            {
                return;
            }

            // 설정 창은 자기가 Esc로 닫힌다. 같은 프레임에 이 메뉴까지 닫히지 않게 지난 프레임 상태로 본다
            if (_settingsWasOpen)
            {
                return;
            }

            if (_confirm != null && _confirm.activeSelf)
            {
                SetConfirm(false);   // 확인 창이 떠 있으면 그것만 닫는다
            }
            else if (IsOpen)
            {
                Close();
            }
            else if (CanOpen())
            {
                Open();
            }
        }

        private void LateUpdate()
        {
            _settingsWasOpen = _settings != null && _settings.IsOpen;
            // 설정 창·확인 창이 떠 있는 동안 메뉴 판을 숨긴다 (두 판이 겹쳐 보이지 않게)
            if (_menuPanel != null)
            {
                _menuPanel.SetActive(!_settingsWasOpen && !_confirm.activeSelf);
            }

            // 이번 프레임 끝의 상태를 기억해 다음 프레임 Esc를 판단한다 (다른 창이 같은 Esc로 닫혀도 메뉴가 함께 열리지 않게)
            _blockedLastFrame = !IsOpen && (TimeControl.IsPaused || TimeControl.Scale < 1f || UI_SkipConfirm.IsOpen);
        }

        private void OnDisable()
        {
            if (IsOpen)
            {
                Close();
            }
        }

        private void OnDestroy()
        {
            TimeControl.Release(this);
            AudioListener.pause = false;
            if (_group != null)
            {
                Destroy(_group.gameObject);
            }

            if (_settings != null)
            {
                Destroy(_settings.gameObject);
            }
        }

        // 다른 화면이 Esc를 쓰는 중이면 열지 않는다. 지난 프레임에 멈춰(느려져) 있었다면 이번 Esc로 그 화면이 닫힌 것이다
        private bool CanOpen()
        {
            if (!Party.HasPlayer || _blockedLastFrame || TimeControl.IsPaused || TimeControl.Scale < 1f || UI_SkipConfirm.IsOpen)
            {
                return false;
            }

            foreach (PingInput ping in FindObjectsByType<PingInput>(FindObjectsSortMode.None))
            {
                if (ping.IsOpen)
                {
                    return false;
                }
            }

            foreach (UI_LevelUpReward reward in FindObjectsByType<UI_LevelUpReward>(FindObjectsSortMode.None))
            {
                if (reward.IsOpen)
                {
                    return false;
                }
            }

            return true;
        }

        public void Open()
        {
            if (_group == null)
            {
                Build();
            }

            SetConfirm(false);
            _group.gameObject.SetActive(true);
            TimeControl.Set(this, 0f);
            AudioListener.pause = true;   // 배경음악까지 모든 소리를 멈춘다
            // 11/30: 메뉴 소리는 멈춤을 무시하는 UI 스피커로 낸다 (버튼 클릭음·설정 막대도 같은 스피커)
            SoundManager.PlayPersistentUI(SoundId.UI_PauseOpen);
        }

        public void Close()
        {
            if (_settings != null && _settings.IsOpen)
            {
                _settings.Close();
            }

            if (_group != null)
            {
                if (_group.gameObject.activeSelf && !_leaving)
                {
                    SoundManager.PlayPersistentUI(SoundId.UI_PauseClose);
                }

                _group.gameObject.SetActive(false);
            }

            TimeControl.Release(this);
            AudioListener.pause = false;
        }

        private void OpenSettings()
        {
            _settings ??= UI_SettingsPanel.Create(null);
            _settings.Open();
        }

        // 진행 중인 판을 실수로 잃지 않게 확인 창을 띄운다
        private void AskRestart()
        {
            AskConfirm("처음부터 다시 할까요?", "지금까지 진행한 판은 사라져요.", "다시 하기", Restart);
        }

        private void AskLeave()
        {
            AskConfirm("타이틀로 돌아갈까요?", "진행 중인 판은 사라져요.", "나가기", Leave);
        }

        private void AskConfirm(string question, string note, string yesLabel, System.Action action)
        {
            _confirmQuestion.text = question;
            _confirmNote.text = note;
            _confirmYesLabel.text = yesLabel;
            _confirmAction = action;
            SetConfirm(true);
        }

        // 두 판이 겹쳐 보이지 않게 확인 창이 뜨는 동안 메뉴 판을 숨긴다
        private void SetConfirm(bool on)
        {
            _confirm.SetActive(on);
            _menuPanel.SetActive(!on);   // LateUpdate도 같은 규칙으로 맞춘다
        }

        private void Restart()
        {
            GameFlow flow = FindFirstObjectByType<GameFlow>();   // 누를 때만 찾는다 (씬에 하나)
            if (flow == null)
            {
                return;
            }

            _leaving = true;
            AudioListener.pause = false;
            flow.Restart();   // 시간 멈춤을 모두 풀고 이 씬을 다시 불러온다
        }

        private void Leave()
        {
            _leaving = true;
            AudioListener.pause = false;
            TimeControl.Clear();
            // 11/29 (송재현): 시연 중 다음 사람이 처음부터 하도록 지난 판의 정적 상태를 비운다 (결과 화면의 재선택과 같은 초기화)
            GameSession.Reset();
            CompanionSession.Reset();
            RunResult.Clear();
            SceneFader.Load(_titleSceneName);
        }

        private void Build()
        {
            UIThemeData theme = UIKit.Theme;
            // HUD 캔버스 안에 넣으면 화면을 덮지 못하므로 씬 맨 위에 따로 만든다 (이 컴포넌트가 사라질 때 같이 지운다)
            Canvas canvas = UIKit.CreateCanvas("PauseCanvas", null, SortingOrder, out _group);
            _group.gameObject.SetActive(false);
            var root = (RectTransform)canvas.transform;

            Image dim = UIKit.CreateImage("Dim", root, null, theme.Dim);
            dim.raycastTarget = true;   // 뒤의 HUD·게임을 누르지 못하게
            UIKit.Stretch(dim.rectTransform);

            RectTransform box = UIKit.CreateFramedPanel("Panel", root, Vector2.zero, PanelSize).rectTransform;   // 공용 뼈 카드 판
            _menuPanel = box.gameObject;

            Text title = UIKit.CreateTitle("Title", box, "일시 정지", theme.HeadingSize);
            UIKit.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 172f), new Vector2(460f, 70f));

            float y = 66f;
            Button resume = UIKit.CreateButton("계속하기", box, new Vector2(0f, y), Close);
            Button settings = UIKit.CreateButton("설정", box, new Vector2(0f, y - ButtonGap), OpenSettings);
            Button restart = UIKit.CreateButton("처음부터", box, new Vector2(0f, y - ButtonGap * 2f), AskRestart);
            Button leave = UIKit.CreateButton("타이틀로", box, new Vector2(0f, y - ButtonGap * 3f), AskLeave);
            foreach (Button button in new[] { resume, settings, restart, leave })
            {
                ((RectTransform)button.transform).sizeDelta = ButtonSize;
            }

            BuildConfirm(root, theme);
            UIKit.EnsureEventSystem();
        }

        private Text _confirmYesLabel;

        // 메뉴 판 자리에 작은 판을 띄운다. 테두리(약 50) 안쪽 칸 가운데에 질문·안내·버튼을 위아래 고르게 둔다
        private void BuildConfirm(RectTransform root, UIThemeData theme)
        {
            Image dim = UIKit.CreateImage("ConfirmDim", root, null, Color.clear);   // 뒤 막은 메뉴의 막을 그대로 쓴다 (클릭만 막는다)
            dim.raycastTarget = true;
            UIKit.Stretch(dim.rectTransform);
            _confirm = dim.gameObject;

            RectTransform box = UIKit.CreateFramedPanel("ConfirmPanel", dim.rectTransform, Vector2.zero, ConfirmSize).rectTransform;
            _confirmQuestion = UIKit.CreateText("Question", box, string.Empty, theme.BodySize + 4, theme.Accent, FontStyle.Bold);
            UIKit.Place(_confirmQuestion.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 52f), new Vector2(480f, 44f));
            _confirmNote = UIKit.CreateText("Note", box, string.Empty, theme.SmallSize, theme.SubText);
            UIKit.Place(_confirmNote.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 12f), new Vector2(480f, 32f));
            Button yes = UIKit.CreateButton("확인", box, new Vector2(-112f, -52f), () => _confirmAction?.Invoke());
            Button no = UIKit.CreateButton("취소", box, new Vector2(112f, -52f), () => SetConfirm(false));
            _confirmYesLabel = yes.GetComponentInChildren<Text>();
            ((RectTransform)yes.transform).sizeDelta = ConfirmButtonSize;
            ((RectTransform)no.transform).sizeDelta = ConfirmButtonSize;
            _confirm.SetActive(false);
        }
    }
}
