using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 인게임 일시정지 (11/28 송재현). 던전에서 Esc를 누르면 게임을 멈추고(TimeControl) 화면 가운데에 일시정지 판을 띄운다.
/// [계속하기]·[설정]·[처음부터]·[타이틀로]. Esc를 한 번 더 누르면 계속한다 (설정 창이 떠 있으면 Esc는 설정 창만 닫는다).
/// 다른 창(캐릭터 책·전체 지도·특성 창·레벨업 보상·핑 휠·결과 화면)이 떠 있거나 시간이 느려져 있던 프레임의 Esc는 그 창을 닫는 키라 받지 않는다.
/// 11/29: 멈춘 동안 배경음악까지 모든 소리를 멈춘다 (AudioListener.pause). 계속하거나 씬을 떠나면 되돌린다.
/// HUD_Canvas 맨 위에 붙인다. 판은 처음 열 때 만든다 (자기 캔버스, 설정 창(110)보다 아래). 배치·크기는 연출 값이다.
/// </summary>
public class UI_PauseMenu : MonoBehaviour
{
    private const int SortingOrder = 100;   // 전체 지도(90) 위, 설정 창(110) 아래
    private static readonly Vector2 PanelSize = new(620f, 600f);
    private const float ButtonTopY = 95f;
    private const float ButtonGap = 100f;

    [Tooltip("[타이틀로]로 갈 씬 (Build Settings에 들어 있어야 한다)")]
    [SerializeField] private string _titleSceneName = "Title";

    private GameObject _root;
    private UI_SettingsPanel _settings;
    private bool _blockedLastFrame;
    private bool _settingsWasOpen;
    private bool _leaving;

    /// <summary>일시정지 판이 떠 있는지.</summary>
    public static bool IsOpen { get; private set; }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || _leaving || !keyboard.escapeKey.wasPressedThisFrame)
        {
            return;
        }

        if (IsOpen)
        {
            if (!_settingsWasOpen)
            {
                Resume();
            }
        }
        else if (!_blockedLastFrame && Party.HasPlayer)
        {
            Open();
        }
    }

    // 이번 프레임 끝의 상태를 기억해 다음 프레임 Esc를 판단한다 (다른 창이 같은 Esc로 닫혀도 일시정지가 함께 열리지 않게)
    private void LateUpdate()
    {
        _blockedLastFrame = !IsOpen && (TimeControl.Scale < 1f || UI_SkipConfirm.IsOpen);
        _settingsWasOpen = _settings != null && _settings.IsOpen;
    }

    private void OnDisable()
    {
        if (IsOpen)
        {
            Resume();
        }
    }

    private void Open()
    {
        if (_root == null)
        {
            Build();
        }

        _root.SetActive(true);
        IsOpen = true;
        TimeControl.Set(this, 0f);
        AudioListener.pause = true;   // 배경음악까지 모든 소리를 멈춘다
    }

    private void Resume()
    {
        if (_settings != null && _settings.IsOpen)
        {
            _settings.Close();
        }

        if (_root != null)
        {
            _root.SetActive(false);
        }

        IsOpen = false;
        TimeControl.Release(this);
        AudioListener.pause = false;
    }

    private void Restart()
    {
        GameFlow flow = FindFirstObjectByType<GameFlow>();   // 누를 때만 찾는다 (씬에 하나)
        if (flow == null)
        {
            return;
        }

        _leaving = true;
        IsOpen = false;
        AudioListener.pause = false;
        flow.Restart();   // 시간 멈춤을 모두 풀고 이 씬을 다시 불러온다
    }

    private void GoToTitle()
    {
        _leaving = true;
        IsOpen = false;
        AudioListener.pause = false;
        TimeControl.Clear();
        // 11/29 (송재현): 시연 중 다음 사람이 처음부터 하도록 지난 판의 정적 상태를 비운다 (결과 화면의 재선택과 같은 초기화)
        GameSession.Reset();
        CompanionSession.Reset();
        RunResult.Clear();
        SceneFader.Load(_titleSceneName);
    }

    // 어두운 막 + 돌 판: 제목, 구분선, 버튼 넷, 안내 한 줄
    private void Build()
    {
        Canvas canvas = UIKit.CreateCanvas("PauseMenu", transform.parent, SortingOrder, out CanvasGroup _);
        Image dim = UIKit.CreateImage("Dim", canvas.transform, null, new Color(0f, 0f, 0f, 0.6f));
        dim.raycastTarget = true;   // 뒤의 HUD를 누르지 않게
        UIKit.Stretch(dim.rectTransform);
        _root = canvas.gameObject;

        Image frame = UIKit.CreateFramedPanel("Panel", dim.rectTransform, Vector2.zero, PanelSize);
        RectTransform box = frame.rectTransform;
        Text title = UIKit.CreateTitle("Title", box, "일시정지", UIKit.Theme.TitleSize);
        UIKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -78f), new Vector2(PanelSize.x - 60f, 90f));
        Image divider = UIKit.CreateDivider(box, 300f);
        UIKit.Place(divider.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -132f), divider.rectTransform.sizeDelta);

        UIKit.CreateButton("계속하기", box, new Vector2(0f, ButtonTopY), Resume);
        UIKit.CreateButton("설정", box, new Vector2(0f, ButtonTopY - ButtonGap), OpenSettings);
        UIKit.CreateButton("처음부터", box, new Vector2(0f, ButtonTopY - ButtonGap * 2f), Restart);
        UIKit.CreateButton("타이틀로", box, new Vector2(0f, ButtonTopY - ButtonGap * 3f), GoToTitle);

        Text hint = UIKit.CreateText("Hint", box, "Esc 계속하기", UIKit.Theme.SmallSize - 2, UIKit.Theme.SubText);
        UIKit.Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(PanelSize.x - 60f, 32f));
        UIKit.EnsureEventSystem();
        _root.SetActive(false);
    }

    private void OpenSettings()
    {
        if (_settings == null)
        {
            _settings = UI_SettingsPanel.Create(null);
        }

        _settings.Open();
    }
}
