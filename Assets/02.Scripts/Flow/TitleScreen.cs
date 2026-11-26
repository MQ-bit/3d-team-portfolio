using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 타이틀 화면 (게임을 켜면 처음 뜨는 씬). 게임 이름·한 줄 소개와 시작하기·설정·종료 버튼을 화면 공통 스타일(UITheme)로 만든다.
    /// 시작하기(또는 Enter·Space)를 누르면 직업 선택 씬으로 간다. 배경은 직업 선택과 같은 어두운 바탕 + 횃불 빛 + 불티.
    /// UI는 이 컴포넌트가 붙은 Canvas 아래에 실행할 때 만든다. 배치·크기는 연출 값이다.
    /// </summary>
    public class TitleScreen : MonoBehaviour
    {
        // 연출 값 (기준 해상도 1920×1080)
        private const int EmberCount = 34;
        private const float TitleY = 150f;
        private const float MenuTopY = -120f;
        private const float MenuGap = 108f;

        [Tooltip("화면 공통 스타일 (06.ScriptableObjects/UI/UITheme)")]
        [SerializeField] private UIThemeData _theme;
        [Tooltip("크게 보일 게임 이름")]
        [SerializeField] private string _gameTitle = "BONE BREAKER";
        [Tooltip("이름 아래 한 줄 소개")]
        [SerializeField] private string _tagline = "갇힌 동료를 구하고, 뼈를 부수며 던전을 탈출하라";
        [Tooltip("시작하기로 갈 직업 선택 씬 (Build Settings에 들어 있어야 한다)")]
        [SerializeField] private string _classSelectSceneName = "ClassSelect";
        [Tooltip("선택. 배경 그림. 비우면 테마 바탕색")]
        [SerializeField] private Sprite _background;

        private RectTransform _menu;
        private UI_SettingsPanel _settings;
        private bool _leaving;

        private void Awake()
        {
            UIKit.Use(_theme);
            UIKit.EnsureEventSystem();
            Build();
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (_leaving || keyboard == null || _settings.IsOpen)
            {
                return;
            }

            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame)
            {
                StartGame();
            }
        }

        private void StartGame()
        {
            if (_leaving)
            {
                return;
            }

            _leaving = true;
            SceneFader.Load(_classSelectSceneName);
        }

        private void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---------------------------------------------------------------- 화면 만들기

        private void Build()
        {
            var root = (RectTransform)transform;
            UIThemeData theme = UIKit.Theme;

            Image background = UIKit.CreateImage("Background", root, _background, _background != null ? Color.white : theme.Background);
            UIKit.Stretch(background.rectTransform);

            // 이름 뒤 은은한 횃불 빛
            Image warmth = UIKit.CreateImage("Warmth", root, UIKit.SoftGlow, new Color(1f, 0.55f, 0.2f, 0.22f));
            UIKit.Place(warmth.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(2200f, 1400f));

            UI_Embers.Create(root, EmberCount);

            Text title = UIKit.CreateTitle("Title", root, _gameTitle, theme.TitleSize * 2);
            UIKit.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, TitleY), new Vector2(1600f, 160f));

            Image divider = UIKit.CreateDivider(root, 560f);
            UIKit.Place(divider.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, TitleY - 88f), divider.rectTransform.sizeDelta);

            Text tagline = UIKit.CreateText("Tagline", root, _tagline, theme.BodySize - 2, theme.SubText);
            UIKit.Place(tagline.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, TitleY - 124f), new Vector2(1400f, 44f));

            var menu = new GameObject("Menu", typeof(RectTransform));
            menu.transform.SetParent(root, false);
            _menu = (RectTransform)menu.transform;
            UIKit.Stretch(_menu);

            AddMenuButton("시작하기", StartGame);
            AddMenuButton("설정", () => _settings.Open());
            AddMenuButton("종료", Quit);

            _settings = UI_SettingsPanel.Create(null);

            Text hint = UIKit.CreateText("Hint", root, "Enter 키로 시작", theme.SmallSize, theme.SubText);
            UIKit.Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(1200f, 40f));
        }

        /// <summary>메뉴 맨 아래에 돌 테두리 버튼을 하나 더한다.</summary>
        private Button AddMenuButton(string label, UnityEngine.Events.UnityAction onClick)
        {
            float y = MenuTopY - _menu.childCount * MenuGap;
            return UIKit.CreateButton(label, _menu, new Vector2(0f, y), onClick);
        }
    }
}
