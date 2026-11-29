using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 타이틀 화면 (게임을 켜면 처음 뜨는 씬). 게임 이름·한 줄 소개와 시작하기·설정·종료 버튼을 화면 공통 스타일(UITheme)로 만든다.
    /// 시작하기(또는 Enter·Space)를 누르면 직업 선택 씬으로 간다. 배경은 직업 선택과 같은 어두운 바탕 + 횃불 빛 + 불티.
    /// UI는 이 컴포넌트가 붙은 Canvas 아래에 실행할 때 만든다. 배치·크기는 연출 값이다.
    /// 11/28 (송재현): 3D 무대 위에 얹기(_overStage, TitleStageBuilder가 켠다). 직업 선택·던전과 같은 던전 홀(해골 보초·횃불·봉인된 성문)이 뒤에 비치고,
    /// 단색 바탕 대신 위아래 어두운 띠만 깐다. 제목은 위로, 메뉴는 아래쪽에 가로로 놓아 성문·보초를 가리지 않게 한다.
    /// </summary>
    public class TitleScreen : MonoBehaviour
    {
        // 연출 값 (기준 해상도 1920×1080)
        private const int EmberCount = 34;
        private const float TitleY = 150f;
        private const float MenuTopY = -120f;
        private const float MenuGap = 108f;
        private const float StageTitleY = 300f;     // 무대 위에 얹을 때 제목 자리 (성문을 가리지 않게 위로)
        private const float StageMenuY = -330f;     // 무대 위에서는 메뉴를 아래쪽에 가로로 (성문·보초를 가리지 않게)
        private const float StageMenuGap = 340f;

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
        [Tooltip("3D 무대(TitleStage) 위에 얹는다: 바탕을 칠하지 않고 어두운 띠·그늘만 깐다 (TitleStageBuilder가 켠다)")]
        [SerializeField] private bool _overStage;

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
            ClassSelectStory.ReplayIntro();   // 11/29: 타이틀에서 시작하면 직업 선택 도입 이야기를 다시 보여 준다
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

            float titleY = _overStage ? StageTitleY : TitleY;
            if (_overStage)
            {
                // 무대가 비치게: 위아래 어두운 띠만 (직업 선택 화면과 같은 띠)
                UIKit.CreateShadeBand("TopShade", root, true, 420f);
                UIKit.CreateShadeBand("BottomShade", root, false, 360f);
            }
            else
            {
                Image background = UIKit.CreateImage("Background", root, _background, _background != null ? Color.white : theme.Background);
                UIKit.Stretch(background.rectTransform);

                // 이름 뒤 은은한 횃불 빛
                Image warmth = UIKit.CreateImage("Warmth", root, UIKit.SoftGlow, new Color(1f, 0.55f, 0.2f, 0.22f));
                UIKit.Place(warmth.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(2200f, 1400f));
            }

            UI_Embers.Create(root, EmberCount);

            Text title = UIKit.CreateTitle("Title", root, _gameTitle, theme.TitleSize * 2);
            UIKit.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, titleY), new Vector2(1600f, 160f));

            Image divider = UIKit.CreateDivider(root, 560f);
            UIKit.Place(divider.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, titleY - 88f), divider.rectTransform.sizeDelta);

            Text tagline = UIKit.CreateText("Tagline", root, _tagline, theme.BodySize - 2, theme.SubText);
            UIKit.Place(tagline.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, titleY - 124f), new Vector2(1400f, 44f));

            var menu = new GameObject("Menu", typeof(RectTransform));
            menu.transform.SetParent(root, false);
            _menu = (RectTransform)menu.transform;
            UIKit.Stretch(_menu);

            AddMenuButton("시작", StartGame);   // 11/29: 시작하기 → 시작
            AddMenuButton("설정", () => _settings.Open());
            AddMenuButton("종료", Quit);

            _settings = UI_SettingsPanel.Create(null);

            Text hint = UIKit.CreateText("Hint", root, "Enter 키로 시작", theme.SmallSize, theme.SubText);
            UIKit.Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(1200f, 40f));
        }

        /// <summary>메뉴 맨 아래에 돌 테두리 버튼을 하나 더한다.</summary>
        private Button AddMenuButton(string label, UnityEngine.Events.UnityAction onClick)
        {
            if (_overStage)
            {
                float x = (_menu.childCount - 1) * StageMenuGap;   // 시작하기 · 설정 · 종료 = 왼쪽 · 가운데 · 오른쪽
                return UIKit.CreateButton(label, _menu, new Vector2(x, StageMenuY), onClick);
            }

            float y = MenuTopY - _menu.childCount * MenuGap;
            return UIKit.CreateButton(label, _menu, new Vector2(0f, y), onClick);
        }
    }
}
