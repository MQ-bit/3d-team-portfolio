using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 타이틀 화면 (게임을 켜면 처음 뜨는 씬). 게임 이름과 시작하기·설정·종료 메뉴를 전투 HUD와 같은 말씨로 만든다
    /// (어두운 돌 바탕, 횃불 빛, 뼈색 새긴 글자, 청동 장식).
    /// 메뉴는 글자만 있는 항목이고, 마우스를 올리거나 ↑↓로 고른 항목이 밝아진다. Enter·Space·클릭으로 고른 항목을 실행한다.
    /// 시작하기는 직업 선택 씬으로 간다. 처음엔 어둠에서 이름 → 장식 줄 → 메뉴 차례로 나타나고, 아무 키나 누르면 건너뛴다.
    /// UI는 이 컴포넌트가 붙은 Canvas 아래에 실행할 때 만든다. 배치·크기·시간은 연출 값이다 (실제 시간).
    /// 11/28 (송재현): 3D 무대 위에 얹기(_overStage, TitleStageBuilder가 켠다). 던전 홀(해골 보초·횃불·봉인된 성문)이 뒤에 비치고
    /// 단색 바탕 대신 위아래 어두운 띠만 깐다. 이름은 위로, 메뉴 판은 아래로 내려 성문·보초를 가리지 않게 한다.
    /// </summary>
    public class TitleScreen : MonoBehaviour
    {
        // 연출 값 (기준 해상도 1920×1080)
        private const int EmberCount = 40;
        private const float TitleY = 170f;
        private const float MenuTopY = -90f;
        private const float MenuGap = 88f;
        private static readonly Vector2 MenuItemSize = new Vector2(420f, 72f);
        private const int MenuFontSize = 46;              // 메뉴 글자 (판 안이 비어 보이지 않게 테마 버튼 크기보다 크게)

        // 등장 순서 (초)
        private const float FadeFromBlackSeconds = 0.8f;
        private const float TitleAt = 0.35f;
        private const float TitleSeconds = 0.7f;
        private const float TitleStartScale = 1.08f;
        private const float DividerAt = 0.85f;
        private const float DividerSeconds = 0.5f;
        private const float MenuAt = 1.3f;
        private const float MenuStagger = 0.12f;
        private const float MenuItemSeconds = 0.35f;
        private const float MenuRisePx = 18f;
        private const float IntroEnd = 2.4f;

        // 항목 밝아짐
        private const float HighlightSpeed = 10f;
        private const float HighlightScale = 1.06f;
        private const float SelectPopScale = 1.08f;       // 다른 항목으로 옮겨 갈 때 한 번 튀는 크기
        private const float SelectPopSeconds = 0.16f;
        private const float OrnamentGap = 26f;   // 글자 양옆 장식이 글자 끝에서 떨어진 거리
        private const float OrnamentSlide = 14f;
        private static readonly Vector2 OrnamentSize = new Vector2(16f, 24f);   // 꺾쇠 (가로로 좁고 세로로 길게)

        // 색: 인게임 HUD(회색 돌 판, 쇠 테, 해골 석상, 붉은 스킬 아이콘)와 같은 톤
        private static readonly Color BackColor = new Color(0.04f, 0.038f, 0.037f, 1f);
        private static readonly Color StoneBackTint = new Color(0.3f, 0.29f, 0.28f, 1f);   // 스킬바 돌결을 바탕에 어둡게 깐다
        private static readonly Color VignetteColor = new Color(0.01f, 0.01f, 0.012f, 1f);
        private static readonly Color TorchColor = new Color(1f, 0.45f, 0.2f, 1f);
        private static readonly Color Iron = new Color(0.62f, 0.6f, 0.58f, 1f);             // 장식 선 (UITheme.FrameNormal과 같은 쇠색)
        private static readonly Color TitleGlow = new Color(0.6f, 0.06f, 0.04f, 0.5f);

        // 메뉴 판 (레벨업 카드 틀)
        private static readonly Vector2 MenuPanelSize = new Vector2(560f, 400f);   // 세 항목(위아래 약 220px)이 테두리에 붙지 않게 여유 있게
        private const float CardFrameMultiplier = 3.2f;   // 카드 틀(9-slice 180·200) 두께 배율: 약 56~62px
        private const float MenuFrameMultiplier = 2f;     // 로우폴리 메뉴 판(9-slice 96, 모서리 뼈 장식 포함) 두께 배율: 약 48px
        private const float MenuDividerWidth = 0.5f;      // 항목 사이 뼈 구분선 폭 (판 폭 대비)
        private const float MenuDividerHeight = 26f;
        private static readonly Color MenuDividerTint = new Color(1f, 1f, 1f, 0.55f);   // 글자보다 튀지 않게 반투명
        // 이름 양옆 경비병과 받침대 (같은 캔버스 크기의 그림 두 장)
        private static readonly Vector2 SentinelSize = new Vector2(360f, 312f);
        private const float GuardX = 603f;                // 바깥을 보는 경비병의 등(가운데에서 118px 안쪽)이 첫·끝 글자 바깥 끝(약 ±485)에 맞닿게
        private const float BaseX = 502f;                 // 받침대 윗면이 경비병 발밑에 오고, 돌 턱(끝은 가운데에서 140px 안쪽)이 이름 밑으로 들어와 받치게
        // 이름 위 해골 문장 (이름 가운데 기준)
        private static readonly Vector2 SkullSize = new Vector2(210f, 210f);
        private static readonly Vector2 TitleLogoSize = new Vector2(1000f, 250f);   // 로고 그림(약 4:1)이 기존 이름 글자 폭(약 950px)과 같게
        private const float SkullY = 185f;
        private const float SentinelY = DividerY + 87f;   // 이름 가운데 기준. 받침대 돌 턱 윗면(위에서 72%)이 글자 아래 끝(약 -85)에 닿아 이름을 받치게
        private const float DividerY = -100f;             // 이름 가운데 기준 장식 줄 높이. 석상의 긴 돌 턱이 이 줄에 닿는다
        private const float DividerWidth = 840f;          // 이름 아래를 가로질러 양쪽 석상 앞까지
        private const float StageTitleY = 225f;     // 무대 위에 얹을 때 이름 자리: 위 해골 문장이 화면 밖으로 잘리지 않고, 로고 아래가 성문 위에 닿게
        private const float StageMenuShift = -212f;  // 무대 위에서는 메뉴 판을 내린다: 판 위끝은 성문 앞 인물들 발밑, 아래끝은 화면 아래와 약 35px 띄움 (캡처로 맞춘 값)
        private const float StageMenuScale = 0.72f;  // 무대 위에서는 메뉴 판을 작게 (화면 아래로 넘치지 않게)

        [Tooltip("화면 공통 스타일 (06.ScriptableObjects/UI/UITheme)")]
        [SerializeField] private UIThemeData _theme;
        [Tooltip("크게 보일 게임 이름")]
        [SerializeField] private string _gameTitle = "BONE BREAKER";
        [Tooltip("시작하기로 갈 직업 선택 씬 (Build Settings에 들어 있어야 한다)")]
        [SerializeField] private string _classSelectSceneName = "ClassSelect";
        [Tooltip("선택. 배경 그림. 비우면 어두운 돌 바탕")]
        [SerializeField] private Sprite _background;
        [Tooltip("이름 양옆 경비병 (04.Art/UI/Title/TitleGuardian_GuardOnly). 오른쪽을 보는 그림. 비우면 경비병 없이")]
        [SerializeField] private Sprite _sentinel;
        [Tooltip("경비병 받침대 (04.Art/UI/Title/TitleGuardian_Base). 경비병 그림과 같은 캔버스. 비우면 받침대 없이")]
        [SerializeField] private Sprite _sentinelBase;
        [Tooltip("이름 위 해골 문장 (04.Art/UI/Title/TitleSkull). 비우면 문장 없이")]
        [SerializeField] private Sprite _skull;
        [Tooltip("이름 로고 그림 (04.Art/UI/Title/TitleLogo). 비우면 _gameTitle 글자로")]
        [SerializeField] private Sprite _titleLogo;
        [Tooltip("메뉴 뒤 판 (04.Art/UI/Title/TitleMenuFrame, 9-slice). 비우면 레벨업 카드 틀")]
        [SerializeField] private Sprite _menuFrame;
        [Tooltip("메뉴 항목 사이 뼈 구분선 (04.Art/UI/Title/TitleMenuDivider). 비우면 구분선 없이")]
        [SerializeField] private Sprite _menuDivider;
        [Tooltip("3D 무대(TitleStage) 위에 얹는다: 바탕을 칠하지 않고 어두운 띠·그늘만 깐다 (TitleStageBuilder가 켠다)")]
        [SerializeField] private bool _overStage;

        private sealed class MenuItem
        {
            public RectTransform Root;
            public Text Label;
            public Image Shade;
            public RectTransform Left;
            public RectTransform Right;
            public CanvasGroup Group;
            public System.Action Action;
            public float Highlight;
            public float PoppedAt = float.NegativeInfinity;   // 골라진 순간 (팝)
        }

        private readonly List<MenuItem> _items = new List<MenuItem>();
        private RectTransform _menu;
        private UI_SettingsPanel _settings;
        private bool _leaving;
        private int _selected;
        private float _startedAt;

        private Image _blackout;
        private Image _warmth;
        private Image _torchLeft;
        private Image _torchRight;
        private RectTransform _titleRoot;
        private CanvasGroup _titleGroup;
        private RectTransform _divider;
        private CanvasGroup _menuPanel;

        private float Age => Time.unscaledTime - _startedAt;

        private void Awake()
        {
            UIKit.Use(_theme);
            UIKit.EnsureEventSystem();
            Build();
            _startedAt = Time.unscaledTime;
            SoundEventBridge.SetSceneMusic(SoundId.BGM_Title);
        }

        private void OnDestroy()
        {
            SoundEventBridge.ClearSceneMusic(SoundId.BGM_Title);
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            bool inputOpen = !_leaving && !_settings.IsOpen;
            if (inputOpen && keyboard != null)
            {
                if (Age < IntroEnd)
                {
                    // 등장 중에 아무 키나 누르면 바로 다 보여 준다 (실행은 다음 입력부터)
                    if (keyboard.anyKey.wasPressedThisFrame)
                    {
                        _startedAt = Time.unscaledTime - IntroEnd;
                    }
                }
                else
                {
                    if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame)
                    {
                        Select((_selected + _items.Count - 1) % _items.Count);
                    }

                    if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame)
                    {
                        Select((_selected + 1) % _items.Count);
                    }

                    if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame)
                    {
                        // 마우스 클릭은 SoundEventBridge가 클릭음을 낸다. 키보드로 고를 때도 같은 소리를 낸다
                        SoundManager.PlayPersistentUI(SoundId.UI_Click);
                        _items[_selected].Action();
                    }
                }
            }

            Animate();
        }

        // 메뉴 항목을 고른다 (마우스를 올리거나 ↑↓). 다른 항목으로 옮겨 갈 때만 그 항목이 한 번 튄다
        private void Select(int index)
        {
            if (index == _selected)
            {
                return;
            }

            _selected = index;
            _items[index].PoppedAt = Time.unscaledTime;
            if (Age >= IntroEnd)
            {
                SoundManager.Play(SoundId.UI_MenuHover);
            }
        }

        private void StartGame()
        {
            if (_leaving)
            {
                return;
            }

            _leaving = true;
            // 페이드 뒤 씬이 바뀌어도 끝까지 들리게 씬과 상관없는 스피커로 낸다
            SoundManager.PlayPersistentUI(SoundId.UI_MenuConfirm);
            ClassSelectStory.ReplayIntro();   // 11/29: 타이틀에서 시작하면 직업 선택 도입 이야기를 다시 보여 준다
            SceneFader.Load(_classSelectSceneName);
        }

        private void OpenSettings()
        {
            if (!_leaving)
            {
                _settings.Open();
            }
        }

        private void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---------------------------------------------------------------- 움직임

        private void Animate()
        {
            float age = Age;
            float now = Time.unscaledTime;

            // 어둠에서 밝아진다
            _blackout.color = new Color(0f, 0f, 0f, 1f - Ease(age / FadeFromBlackSeconds));

            // 횃불 빛이 조금씩 일렁인다 (서로 다른 박자)
            _warmth.color = WithAlpha(TorchColor, 0.13f + 0.03f * Flicker(now, 0.7f, 0f));
            _torchLeft.color = WithAlpha(TorchColor, 0.2f + 0.07f * Flicker(now, 1.6f, 11f));
            _torchRight.color = WithAlpha(TorchColor, 0.2f + 0.07f * Flicker(now, 1.4f, 37f));

            float title = Ease((age - TitleAt) / TitleSeconds);
            _titleGroup.alpha = title;
            _titleRoot.localScale = Vector3.one * Mathf.Lerp(TitleStartScale, 1f, title);

            float divider = Ease((age - DividerAt) / DividerSeconds);
            _divider.localScale = new Vector3(divider, 1f, 1f);

            for (int i = 0; i < _items.Count; i++)
            {
                MenuItem item = _items[i];
                float enter = Ease((age - MenuAt - i * MenuStagger) / MenuItemSeconds);
                item.Group.alpha = enter;
                item.Root.anchoredPosition = new Vector2(0f, MenuTopY - i * MenuGap - MenuRisePx * (1f - enter));

                float target = age >= IntroEnd && i == _selected && !_settings.IsOpen ? 1f : 0f;
                item.Highlight = Mathf.MoveTowards(item.Highlight, target, HighlightSpeed * Time.unscaledDeltaTime);
                float h = Ease(item.Highlight);
                item.Label.color = Color.Lerp(UIKit.Theme.SubText, UIKit.Theme.Text, h);
                // 골라진 순간 글자가 톡 튄다
                float pop = 1f - Mathf.Clamp01((now - item.PoppedAt) / SelectPopSeconds);
                item.Label.rectTransform.localScale = Vector3.one * (Mathf.Lerp(1f, HighlightScale, h) * (1f + (SelectPopScale - 1f) * pop * pop));
                item.Shade.color = new Color(0f, 0f, 0f, 0.55f * h);
                float halfText = item.Label.preferredWidth * 0.5f * item.Label.rectTransform.localScale.x + OrnamentGap;
                float slide = OrnamentSlide * (1f - h);
                item.Left.anchoredPosition = new Vector2(-halfText - slide, 0f);
                item.Right.anchoredPosition = new Vector2(halfText + slide, 0f);
                item.Left.GetComponent<Image>().color = WithAlpha(Color.white, h);
                item.Right.GetComponent<Image>().color = WithAlpha(Color.white, h);
            }

            // 메뉴 판은 첫 항목보다 조금 먼저 나타난다
            _menuPanel.alpha = Ease((age - MenuAt + 0.15f) / 0.45f);

            // 설정 창이 떠 있는 동안 메뉴 판·항목을 숨긴다 (두 판이 겹쳐 보이지 않게)
            _menu.gameObject.SetActive(!_settings.IsOpen);
        }

        private static float Ease(float t) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));

        private static float Flicker(float time, float speed, float seed) => Mathf.PerlinNoise(time * speed, seed) * 2f - 1f;

        private static Color WithAlpha(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

        // ---------------------------------------------------------------- 화면 만들기

        private void Build()
        {
            var root = (RectTransform)transform;
            UIThemeData theme = UIKit.Theme;
            var center = new Vector2(0.5f, 0.5f);

            float titleY = _overStage ? StageTitleY : TitleY;
            if (_overStage)
            {
                // 무대가 비치게: 칠한 바탕 대신 위아래 어두운 띠만 (직업 선택 화면과 같은 띠)
                UIKit.CreateShadeBand("TopShade", root, true, 420f);
                UIKit.CreateShadeBand("BottomShade", root, false, 360f);
            }
            else
            {
                Image background = UIKit.CreateImage("Background", root, _background, _background != null ? Color.white : BackColor);
                UIKit.Stretch(background.rectTransform);
            }

            if (!_overStage && _background == null && theme.StoneFill != null)
            {
                // 스킬바 판과 같은 돌결을 어둡게 이어 깔아 던전 벽처럼
                Image stone = UIKit.CreateImage("Stone", root, theme.StoneFill, StoneBackTint);
                stone.type = Image.Type.Tiled;
                UIKit.Stretch(stone.rectTransform);
            }

            // 횃불 빛: 이름 뒤 넓게 하나, 아래 양 구석에 하나씩
            _warmth = UIKit.CreateImage("Warmth", root, UIKit.SoftGlow, Color.clear);
            UIKit.Place(_warmth.rectTransform, center, new Vector2(0f, 120f), new Vector2(1900f, 1100f));
            _torchLeft = UIKit.CreateImage("TorchLeft", root, UIKit.SoftGlow, Color.clear);
            UIKit.Place(_torchLeft.rectTransform, new Vector2(0f, 0f), new Vector2(80f, 120f), new Vector2(1100f, 1000f));
            _torchRight = UIKit.CreateImage("TorchRight", root, UIKit.SoftGlow, Color.clear);
            UIKit.Place(_torchRight.rectTransform, new Vector2(1f, 0f), new Vector2(-80f, 120f), new Vector2(1100f, 1000f));

            // 가장자리를 어둡게 눌러 던전 안처럼 (미니맵 가장자리와 같은 방식)
            Sprite vignette = UI_StarShine.DrawSprite(128, (x, y) =>
            {
                float edge = Mathf.Sqrt(x * x * 0.8f + y * y);
                return WithAlpha(VignetteColor, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1.15f, edge)) * 0.92f);
            });
            Image vignetteImage = UIKit.CreateImage("Vignette", root, vignette, Color.white);
            UIKit.Stretch(vignetteImage.rectTransform);

            UI_Embers.Create(root, EmberCount);

            // 이름: 뒤에 짙은 붉은 기운, 뼈색 굵은 글자에 외곽선과 새긴 그림자
            _titleRoot = UI_StarShine.CreateRect("TitleRoot", root);
            UIKit.Place(_titleRoot, center, new Vector2(0f, titleY), new Vector2(1600f, 200f));
            _titleGroup = _titleRoot.gameObject.AddComponent<CanvasGroup>();
            Image titleGlow = UIKit.CreateImage("Glow", _titleRoot, UIKit.SoftGlow, TitleGlow);
            UIKit.Place(titleGlow.rectTransform, center, Vector2.zero, new Vector2(1300f, 360f));
            if (_titleLogo != null)
            {
                // 뼈 글자 로고 그림 (이름 글자 대신)
                Image logo = UIKit.CreateImage("TitleLogo", _titleRoot, _titleLogo, Color.white);
                logo.raycastTarget = false;
                logo.preserveAspect = true;
                UIKit.Place(logo.rectTransform, center, Vector2.zero, TitleLogoSize);
                logo.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.75f);
                logo.GetComponent<Shadow>().effectDistance = new Vector2(3f, -5f);
            }
            else
            {
                Text title = CreateText("Title", _titleRoot, _gameTitle, theme.TitleSize * 2, theme.Text);
                UIKit.Place(title.rectTransform, center, Vector2.zero, new Vector2(1600f, 200f));
                title.GetComponent<Outline>().effectDistance = new Vector2(2f, -2f);
                title.GetComponents<Shadow>()[1].effectDistance = new Vector2(3f, -4f);
            }
            // 이름 양옆 경비병: 받침대와 경비병을 따로 놓는다. 그림은 둘 다 오른쪽을 본다 (같은 캔버스·같은 자리에서 그려 겹치면 한 장).
            // 받침대는 돌 턱이 이름 안쪽으로 뻗게, 경비병은 바깥을 보며 등이 첫·끝 글자에 맞닿게. 둘 다 이름 뒤에 그린다
            for (int side = -1; side <= 1; side += 2)
            {
                Image guard = CreateSentinelPart(side < 0 ? "SentinelLeft" : "SentinelRight", _sentinel, side * GuardX, side < 0 ? -1f : 1f);
                Image stand = CreateSentinelPart(side < 0 ? "SentinelBaseLeft" : "SentinelBaseRight", _sentinelBase, side * BaseX, side < 0 ? 1f : -1f);
                guard?.transform.SetAsFirstSibling();
                stand?.transform.SetAsFirstSibling();
            }

            if (_skull != null)
            {
                Image skull = UIKit.CreateImage("Skull", _titleRoot, _skull, Color.white);
                skull.raycastTarget = false;
                skull.preserveAspect = true;
                UIKit.Place(skull.rectTransform, center, new Vector2(0f, SkullY), SkullSize);
                skull.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.7f);
            }

            // 장식 줄: 가운데 붉은 마름모, 양 끝으로 흐려지는 쇠색 선
            _divider = UI_StarShine.CreateRect("Divider", root);
            UIKit.Place(_divider, center, new Vector2(0f, titleY + DividerY), new Vector2(DividerWidth, 20f));
            Sprite line = UI_StarShine.DrawSprite(64, (x, y) => WithAlpha(Color.white, Mathf.Clamp01(1f - Mathf.Abs(x)) * Mathf.Clamp01(1f - Mathf.Abs(y) * 1.2f)));
            Image lineImage = UIKit.CreateImage("Line", _divider, line, WithAlpha(Iron, 0.8f));
            UIKit.Place(lineImage.rectTransform, center, Vector2.zero, new Vector2(DividerWidth, 3f));
            // 장식: 평면 빨강 대신 쇠 테에 박힌 붉은 보석 (HUD의 쇠 테·붉은 아이콘 톤). 가운데 것은 뒤에 붉은 기운
            Sprite diamond = GemSprite(theme.HudRed);
            Image gemGlow = UIKit.CreateImage("GemGlow", _divider, UIKit.SoftGlow, WithAlpha(theme.HudRed, 0.35f));
            UIKit.Place(gemGlow.rectTransform, center, Vector2.zero, new Vector2(90f, 50f));
            Image middle = UIKit.CreateImage("Diamond", _divider, diamond, Color.white);
            UIKit.Place(middle.rectTransform, center, Vector2.zero, new Vector2(26f, 26f));
            middle.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.8f);

            var menu = new GameObject("Menu", typeof(RectTransform));
            menu.transform.SetParent(root, false);
            _menu = (RectTransform)menu.transform;
            UIKit.Stretch(_menu);
            if (_overStage)
            {
                _menu.anchoredPosition = new Vector2(0f, StageMenuShift);   // 판·항목·구분선을 통째로 내린다
                _menu.localScale = Vector3.one * StageMenuScale;
            }

            // 메뉴 뒤 판: 레벨업 카드와 같은 카드 틀(쇠·청동 테두리, 장식 모서리, 가죽 바탕). 그림이 없으면 스킬바 돌 판
            // 시작 화면용 로우폴리 돌 판(_menuFrame)이 있으면 그것을, 없으면 레벨업 카드 틀, 그것도 없으면 스킬바 돌 판
            Sprite card = _menuFrame != null ? _menuFrame : Resources.Load<Sprite>("UILevelUpCard");
            Image panel;
            if (card != null)
            {
                panel = UIKit.CreateImage("MenuPanel", _menu, card, Color.white);
                panel.type = Image.Type.Sliced;
                panel.pixelsPerUnitMultiplier = _menuFrame != null ? MenuFrameMultiplier : CardFrameMultiplier;
                UIKit.Place(panel.rectTransform, center, new Vector2(0f, MenuTopY - MenuGap), MenuPanelSize);
                panel.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.7f);
                panel.GetComponent<Shadow>().effectDistance = new Vector2(4f, -6f);
            }
            else
            {
                panel = UIKit.CreateFramedPanel("MenuPanel", _menu, new Vector2(0f, MenuTopY - MenuGap), MenuPanelSize);
            }

            panel.raycastTarget = false;
            _menuPanel = panel.gameObject.AddComponent<CanvasGroup>();
            _menuPanel.blocksRaycasts = false;
            if (_menuDivider != null)
            {
                // 항목 사이 뼈 구분선: 판의 자식이라 판과 같이 나타난다. 판 가운데(둘째 항목 자리) 기준 위아래 반 칸
                for (int i = 0; i < 2; i++)
                {
                    Image divider = UIKit.CreateImage("Divider", panel.rectTransform, _menuDivider, MenuDividerTint);
                    divider.preserveAspect = true;
                    UIKit.Place(divider.rectTransform, center, new Vector2(0f, MenuGap * (0.5f - i)), new Vector2(MenuPanelSize.x * MenuDividerWidth, MenuDividerHeight));
                }
            }

            // 고른 항목 양옆: 글자를 가리키는 금색 꺾쇠 (공용 버튼 호버와 같은 금색). 보석 대신 방향이 보이는 표시
            Sprite chevron = ChevronSprite(theme.Accent);
            AddMenuItem("시작", StartGame, chevron);   // 11/29 (송재현): 시작하기 → 시작
            AddMenuItem("설정", OpenSettings, chevron);
            AddMenuItem("종료", Quit, chevron);

            // 11/29: 화면 아래 "Enter 키로 시작" 안내는 뺐다 (Enter·Space로 시작하는 것은 그대로)
            _settings = UI_SettingsPanel.Create(null);

            // 맨 위 검은 막: 처음에 어둠에서 밝아진다. 클릭은 막지 않는다
            _blackout = UIKit.CreateImage("Blackout", root, null, Color.black);
            _blackout.raycastTarget = false;
            UIKit.Stretch(_blackout.rectTransform);
        }

        /// <summary>메뉴 맨 아래에 글자 항목을 하나 더한다. 마우스를 올리면 그 항목이 골라진다.</summary>
        private void AddMenuItem(string label, System.Action action, Sprite ornament)
        {
            int index = _items.Count;
            RectTransform itemRoot = UI_StarShine.CreateRect(label, _menu);
            UIKit.Place(itemRoot, new Vector2(0.5f, 0.5f), new Vector2(0f, MenuTopY - index * MenuGap), MenuItemSize);
            var item = new MenuItem { Root = itemRoot, Action = action, Group = itemRoot.gameObject.AddComponent<CanvasGroup>() };

            // 클릭 영역 (투명). 버튼 자체 강조는 쓰지 않고 Animate가 밝힌다
            Image hit = UIKit.CreateImage("Hit", itemRoot, null, Color.clear);
            hit.raycastTarget = true;   // UIKit.CreateImage는 기본으로 마우스를 받지 않는다: 클릭·호버를 받게 켠다
            UIKit.Stretch(hit.rectTransform);
            Button button = hit.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() =>
            {
                if (_settings.IsOpen)
                {
                    return;
                }

                if (Age < IntroEnd)
                {
                    // 등장 중 클릭은 키보드처럼 등장만 건너뛴다 (실행은 다음 클릭부터)
                    _startedAt = Time.unscaledTime - IntroEnd;
                    return;
                }

                Select(index);
                action();
            });
            EventTrigger trigger = hit.gameObject.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ =>
            {
                if (!_settings.IsOpen)
                {
                    Select(index);
                }
            });
            trigger.triggers.Add(enter);

            item.Shade = UIKit.CreateImage("Shade", itemRoot, UIKit.SoftGlow, Color.clear);
            item.Shade.raycastTarget = false;
            UIKit.Place(item.Shade.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(MenuItemSize.x * 1.3f, MenuItemSize.y * 1.6f));

            item.Label = CreateText("Label", itemRoot, label, MenuFontSize, UIKit.Theme.SubText);
            item.Label.raycastTarget = false;
            UIKit.Place(item.Label.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, MenuItemSize);

            item.Left = CreateOrnament("Left", itemRoot, ornament);
            item.Right = CreateOrnament("Right", itemRoot, ornament);
            item.Right.localScale = new Vector3(-1f, 1f, 1f);   // 오른쪽 꺾쇠는 뒤집어 글자 쪽(왼쪽)을 가리키게
            _items.Add(item);
        }

        // 오른쪽을 가리키는 꺾쇠(›): 굵은 금색 획, 위는 밝고 아래는 짙게 (새긴 글자와 같은 명암 방향)
        private static Sprite ChevronSprite(Color gold)
        {
            var dark = Color.Lerp(gold, Color.black, 0.45f);
            var light = Color.Lerp(gold, Color.white, 0.25f);
            return UI_StarShine.DrawSprite(64, (x, y) =>
            {
                var p = new Vector2(x, y);
                var tip = new Vector2(0.55f, 0f);
                float d = Mathf.Min(Segment(p, new Vector2(-0.45f, 0.8f), tip), Segment(p, new Vector2(-0.45f, -0.8f), tip));
                float alpha = Mathf.Clamp01((0.24f - d) * 30f);
                return WithAlpha(Color.Lerp(dark, light, Mathf.Clamp01(y * 0.6f + 0.55f)), alpha);
            });
        }

        private static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }

        // 마름모 보석: 바깥은 쇠 테(위가 밝다), 안은 위왼쪽이 밝고 아래가 짙은 알 (색은 인자: 장식은 붉은색, 메뉴 선택은 금색)
        private static Sprite GemSprite(Color red)
        {
            var darkRed = Color.Lerp(red, Color.black, 0.55f);
            var lightRed = Color.Lerp(red, new Color(1f, 0.75f, 0.6f), 0.35f);
            return UI_StarShine.DrawSprite(64, (x, y) =>
            {
                float d = Mathf.Abs(x) + Mathf.Abs(y);
                float alpha = Mathf.Clamp01((1f - d) * 20f);
                float light = Mathf.Clamp01((y - x) * 0.5f + 0.5f);
                Color color = d > 0.62f
                    ? Color.Lerp(Iron * 0.45f, Iron * 1.15f, light)
                    : Color.Lerp(darkRed, lightRed, Mathf.Clamp01(light * 1.2f - d * 0.4f));
                return WithAlpha(color, alpha);
            });
        }

        // 경비병·받침대 한 장 (그림이 없으면 null). flip -1이면 좌우를 뒤집는다
        private Image CreateSentinelPart(string objectName, Sprite sprite, float x, float flip)
        {
            if (sprite == null)
            {
                return null;
            }

            Image part = UIKit.CreateImage(objectName, _titleRoot, sprite, Color.white);
            part.raycastTarget = false;
            part.preserveAspect = true;
            UIKit.Place(part.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(x, SentinelY), SentinelSize);
            part.rectTransform.localScale = new Vector3(flip, 1f, 1f);
            return part;
        }

        private static RectTransform CreateOrnament(string objectName, Transform parent, Sprite sprite)
        {
            Image image = UIKit.CreateImage(objectName, parent, sprite, Color.clear);
            image.raycastTarget = false;
            UIKit.Place(image.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, OrnamentSize);
            image.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            return image.rectTransform;
        }

        // 굵은 글자에 외곽선과 새긴 그림자 (레벨업 카드 Engrave와 같은 값)
        private static Text CreateText(string objectName, Transform parent, string content, int size, Color color)
        {
            Text text = UIKit.CreateText(objectName, parent, content, size, color, FontStyle.Bold);
            text.raycastTarget = false;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            Shadow engrave = text.gameObject.AddComponent<Shadow>();
            engrave.effectColor = new Color(0f, 0f, 0f, 0.9f);
            engrave.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }
    }
}
