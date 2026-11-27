using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>직업 카드에 보일 그림과 글. 이름은 GameConfig의 동료 데이터(직업 표시 이름)에서 읽는다.</summary>
    [System.Serializable]
    public struct ClassCardInfo
    {
        public ClassType Class;
        public Sprite Portrait;
        [Tooltip("포지션 (예: 근접 딜러)")]
        public string Position;
        [Tooltip("특징 한 줄")]
        public string Feature;
    }

    /// <summary>
    /// 직업 선택 화면. 직업 카드 세 장(초상화·이름·포지션·특징)을 HUD 에셋으로 만들고, 카드를 누르면 선택을 저장하고 던전 씬을 불러온다.
    /// UI는 이 컴포넌트가 붙은 Canvas 아래에 실행할 때 만든다 (배치·크기는 연출 값).
    /// 11/23 다듬음: 카드가 차례로 떠오르고, 마우스를 올리면 뜨며 뒤가 빛난다. 1·2·3 키로도 고른다.
    /// 고르면 그 카드가 커지고 나머지는 어두워진 뒤 잠깐 있다가 넘어간다. 배경에는 불티가 천천히 올라간다.
    /// 11/26 재확인 (송재현): 고르면 바로 시작하지 않고 "○○(으)로 시작할까요?" 확인 판을 띄운다.
    /// [시작]·Enter·Space·같은 숫자 키 = 시작, [다시 고르기]·Esc·다른 직업 고르기 = 바꾸기.
    /// 3D 무대(ClassSelectStage)를 연결하면 카드 대신 감옥 세 칸에서 고른다: 이 화면은 제목·안내와
    /// 가리킨 직업의 설명 판(이름·포지션·특징)만 위에 그린다. 고르면 그 감옥이 열리는 것을 보여 준 뒤 넘어간다.
    /// </summary>
    public class ClassSelectScreen : MonoBehaviour
    {
        // 연출 값 (기준 해상도 1920×1080)
        private const float CardWidth = 440f;
        private const float CardHeight = 540f;
        private const float CardSpacing = 56f;
        private const float PortraitSize = 250f;
        private const float CardStagger = 0.12f;       // 카드가 하나씩 나타나는 간격
        private const float SelectHoldSeconds = 0.45f; // 고른 카드를 보여 준 뒤 넘어가기까지
        private const int EmberCount = 26;
        // 색·글자 크기·마우스 반응은 UITheme(UIKit.Theme)에서 읽는다

        [Tooltip("선택 후 불러올 던전 씬 이름 (Build Settings에 들어 있어야 한다)")]
        [SerializeField] private string _dungeonSceneName = "Dungeon";
        [Tooltip("던전 전에 보여 줄 오프닝 컷신 씬 (JU36). 오프닝이 끝나면 던전으로 간다. 비우거나 Build Settings에 없으면 바로 던전으로 간다")]
        [SerializeField] private string _openingSceneName = "Opening";
        [Tooltip("직업 표시 이름을 읽는다")]
        [SerializeField] private GameConfig _config;
        [Tooltip("화면 공통 스타일 (06.ScriptableObjects/UI/UITheme). 결과·엔딩 화면이 같은 테두리·색을 쓴다")]
        [SerializeField] private UIThemeData _theme;
        [SerializeField] private ClassCardInfo[] _cards = System.Array.Empty<ClassCardInfo>();
        [Tooltip("3D 감옥 무대. 연결하면 카드 대신 감옥을 골라 시작한다")]
        [SerializeField] private ClassSelectStage _stage;

        [Header("HUD 에셋")]
        [SerializeField] private Sprite _background;
        [SerializeField] private Sprite _cardFrame;
        [SerializeField] private Sprite _cardPanel;

        private bool _selected;
        private readonly List<(ClassType type, ClassCardHover view)> _views = new List<(ClassType, ClassCardHover)>();
        private CanvasGroup _info;
        private Text _infoName;
        private Text _infoPosition;
        private Text _infoFeature;
        private float _infoTarget;
        // 재확인 중인 직업과 확인 판
        private ClassType? _pending;
        private GameObject _confirm;
        private Text _confirmText;

        private void Awake()
        {
            UIKit.Use(_theme);
            Build();
            if (_stage != null)
            {
                _stage.Hovered += OnStageHovered;
                _stage.Clicked += Select;
            }
        }

        // 확인 판이 떠 있는 동안에는 고른 직업 설명을 그대로 둔다
        private void OnStageHovered(ClassType? classType)
        {
            if (!_pending.HasValue)
                ShowInfo(classType);
        }

        private void OnDestroy()
        {
            if (_stage != null)
            {
                _stage.Hovered -= OnStageHovered;
                _stage.Clicked -= Select;
            }
        }

        public void SelectBerserker()
        {
            Select(ClassType.Berserker);
        }

        public void SelectCrossbow()
        {
            Select(ClassType.Crossbow);
        }

        public void SelectMage()
        {
            Select(ClassType.Mage);
        }

        // 고르면 먼저 확인 판을 띄운다. 확인 중인 직업을 한 번 더 고르면 시작한다
        private void Select(ClassType classType)
        {
            if (_selected)
                return;

            if (_pending == classType)
            {
                Confirm();
                return;
            }

            _pending = classType;
            ShowInfo(classType);
            if (_confirm == null)
                BuildConfirm((RectTransform)transform);

            _confirmText.text = $"{DisplayName(classType)}로 시작할까요?";
            _confirm.SetActive(true);
        }

        private void Confirm()
        {
            if (_selected || !_pending.HasValue)
                return;

            ClassType classType = _pending.Value;
            if (_confirm != null)
                _confirm.SetActive(false);

            _selected = true;
            ClassSelection.Select(classType);
            GameSession.Reset();
            RunResult.Clear();
            foreach ((ClassType type, ClassCardHover view) in _views)
            {
                view.Choice = type == classType ? 1 : -1;
            }

            float hold = SelectHoldSeconds;
            if (_stage != null)
            {
                ShowInfo(classType);
                _stage.PlaySelect(classType);
                hold = _stage.SelectHoldSeconds;
            }

            StartCoroutine(LoadAfterHold(hold));
        }

        private IEnumerator LoadAfterHold(float hold)
        {
            yield return new WaitForSecondsRealtime(hold);
            bool hasOpening = !string.IsNullOrEmpty(_openingSceneName) && Application.CanStreamedLevelBeLoaded(_openingSceneName);
            SceneFader.Load(hasOpening ? _openingSceneName : _dungeonSceneName);
        }

        private void Update()
        {
            if (_info != null)
            {
                _info.alpha = Mathf.MoveTowards(_info.alpha, _infoTarget, Time.unscaledDeltaTime * 6f);
            }

            Keyboard keyboard = Keyboard.current;
            if (_selected || keyboard == null)
            {
                return;
            }

            if (_pending.HasValue)
            {
                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame)
                {
                    Confirm();
                    return;
                }

                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    CancelConfirm();
                    return;
                }
            }

            // 1·2·3 (숫자 줄·숫자 패드)으로 카드 순서대로 고른다
            Key[] row = { Key.Digit1, Key.Digit2, Key.Digit3 };
            Key[] pad = { Key.Numpad1, Key.Numpad2, Key.Numpad3 };
            int count = _stage != null ? _stage.Count : _views.Count;
            for (int i = 0; i < count && i < row.Length; i++)
            {
                if (keyboard[row[i]].wasPressedThisFrame || keyboard[pad[i]].wasPressedThisFrame)
                {
                    Select(_stage != null ? _stage.ClassAt(i) : _views[i].type);
                    return;
                }
            }
        }

        // ---------------------------------------------------------------- 화면 만들기

        private void Build()
        {
            var root = (RectTransform)transform;
            UIThemeData theme = UIKit.Theme;
            if (_stage != null)
            {
                BuildStageOverlay(root, theme);
                return;
            }

            Image background = UIKit.CreateImage("Background", root, _background, theme.Background);
            UIKit.Stretch(background.rectTransform);

            // 카드 뒤 은은한 횃불 빛 (가운데 둥근 빛)
            Image warmth = UIKit.CreateImage("Warmth", root, UIKit.SoftGlow, new Color(1f, 0.55f, 0.2f, 0.18f));
            UIKit.Place(warmth.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -60f), new Vector2(2000f, 1300f));

            UI_Embers.Create(root, EmberCount);

            Text title = UIKit.CreateTitle("Title", root, "직업 선택");
            UIKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -105f), new Vector2(1200f, 90f));

            Image divider = UIKit.CreateDivider(root, 420f);
            UIKit.Place(divider.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -152f), divider.rectTransform.sizeDelta);

            Text notice = UIKit.CreateText("Notice", root, "고른 직업으로 시작하고, 나머지 두 직업은 던전의 감옥에서 구출할 동료가 됩니다.", theme.BodySize - 4, theme.SubText);
            UIKit.Place(notice.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -185f), new Vector2(1400f, 40f));

            int count = _cards.Length;
            float total = count * CardWidth + Mathf.Max(0, count - 1) * CardSpacing;
            for (int i = 0; i < count; i++)
            {
                float x = -total * 0.5f + CardWidth * 0.5f + i * (CardWidth + CardSpacing);
                BuildCard(root, _cards[i], new Vector2(x, -60f), i);
            }

            Text hint = UIKit.CreateText("Hint", root, "카드를 누르거나 1 · 2 · 3 키로 고르세요", theme.SmallSize, theme.SubText);
            UIKit.Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(1200f, 40f));
        }

        // 3D 무대 위에 얹는 글자: 위아래 어두운 띠, 제목·안내, 가리킨 직업의 설명 판
        private void BuildStageOverlay(RectTransform root, UIThemeData theme)
        {
            UIKit.CreateShadeBand("TopShade", root, true, 230f);
            UIKit.CreateShadeBand("BottomShade", root, false, 290f);

            Text title = UIKit.CreateTitle("Title", root, "직업 선택");
            UIKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -80f), new Vector2(1200f, 90f));

            Image divider = UIKit.CreateDivider(root, 420f);
            UIKit.Place(divider.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -127f), divider.rectTransform.sizeDelta);

            Text notice = UIKit.CreateText("Notice", root, "갇힌 셋 중 하나를 풀어 주세요. 나머지 둘은 던전 깊은 곳 감옥으로 끌려가 동료로 구출하게 됩니다.", theme.BodySize - 4, theme.SubText);
            UIKit.Place(notice.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -162f), new Vector2(1600f, 40f));

            Image frame = UIKit.CreateFramedPanel("Info", root, Vector2.zero, new Vector2(820f, 170f));
            frame.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            frame.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            frame.rectTransform.anchoredPosition = new Vector2(0f, 175f);
            _info = frame.gameObject.AddComponent<CanvasGroup>();
            _info.alpha = 0f;
            _info.blocksRaycasts = false;
            RectTransform box = frame.rectTransform;

            _infoName = UIKit.CreateText("Name", box, string.Empty, theme.HeadingSize, theme.Accent, FontStyle.Bold);
            UIKit.Place(_infoName.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-210f, 22f), new Vector2(340f, 64f));
            _infoPosition = UIKit.CreateText("Position", box, string.Empty, theme.BodySize - 4, theme.Text);
            UIKit.Place(_infoPosition.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-210f, -32f), new Vector2(340f, 36f));
            _infoFeature = UIKit.CreateText("Feature", box, string.Empty, theme.SmallSize, theme.SubText);
            _infoFeature.horizontalOverflow = HorizontalWrapMode.Wrap;
            UIKit.Place(_infoFeature.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(170f, 0f), new Vector2(420f, 120f));

            Text hint = UIKit.CreateText("Hint", root, "감옥을 클릭하거나 1 · 2 · 3 키로 고르세요", theme.SmallSize, theme.SubText);
            UIKit.Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 50f), new Vector2(1200f, 40f));
        }

        private void ShowInfo(ClassType? classType)
        {
            if (_info == null)
            {
                return;
            }

            _infoTarget = classType.HasValue ? 1f : 0f;
            if (!classType.HasValue)
            {
                return;
            }

            foreach (ClassCardInfo info in _cards)
            {
                if (info.Class != classType.Value)
                {
                    continue;
                }

                _infoName.text = DisplayName(info.Class);
                _infoPosition.text = info.Position;
                _infoFeature.text = info.Feature;
                return;
            }
        }

        private string DisplayName(ClassType classType)
        {
            return _config != null && _config.Companion != null && _config.Companion.TryGetProfile(classType, out CompanionClassProfile profile)
                ? profile.DisplayName
                : classType.ToString();
        }

        private void CancelConfirm()
        {
            _pending = null;
            if (_confirm != null)
                _confirm.SetActive(false);
            ShowInfo(null);
        }

        // 화면 가운데 확인 판: 질문 한 줄 + [시작] [다시 고르기]
        private void BuildConfirm(RectTransform root)
        {
            Image dim = UIKit.CreateImage("ConfirmDim", root, null, new Color(0f, 0f, 0f, 0.45f));
            UIKit.Stretch(dim.rectTransform);
            _confirm = dim.gameObject;

            Image frame = UIKit.CreateFramedPanel("ConfirmPanel", dim.rectTransform, Vector2.zero, new Vector2(760f, 260f));
            RectTransform box = frame.rectTransform;
            _confirmText = UIKit.CreateText("Question", box, string.Empty, 40, UIKit.Theme.Accent, FontStyle.Bold);
            UIKit.Place(_confirmText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 55f), new Vector2(700f, 60f));
            Text keys = UIKit.CreateText("Keys", box, "Enter · Space 시작   ·   Esc 다시 고르기", 22, UIKit.Theme.SubText);
            UIKit.Place(keys.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 5f), new Vector2(700f, 34f));
            UIKit.CreateButton("시작", box, new Vector2(-150f, -70f), Confirm);
            UIKit.CreateButton("다시 고르기", box, new Vector2(150f, -70f), CancelConfirm);
            _confirm.SetActive(false);
        }

        private void BuildCard(RectTransform root, ClassCardInfo info, Vector2 position, int index)
        {
            UIThemeData theme = UIKit.Theme;
            // 마우스를 올리면 카드 뒤가 빛난다 (ClassCardHover가 투명도를 바꾼다)
            Image glow = UIKit.CreateImage("Glow_" + info.Class, root, UIKit.SoftGlow, new Color(theme.HudRed.r, theme.HudRed.g, theme.HudRed.b, 0f));
            UIKit.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), position, new Vector2(CardWidth * 1.5f, CardHeight * 1.3f));

            // 카드 그림을 따로 넣지 않았으면 HUD 스킬 칸과 같은 테두리·어두운 바탕을 쓴다
            Sprite frameSprite = _cardFrame != null ? _cardFrame : theme.SlotFrame != null ? theme.SlotFrame : theme.Frame;
            Sprite panelSprite = _cardPanel != null ? _cardPanel : null;
            Image frame = UIKit.CreateImage("Card_" + info.Class, root, frameSprite, theme.StoneTint);
            UIKit.Place(frame.rectTransform, new Vector2(0.5f, 0.5f), position, new Vector2(CardWidth, CardHeight));
            frame.raycastTarget = true;   // 카드 전체가 버튼

            Image panel = UIKit.CreateImage("Panel", frame.rectTransform, panelSprite, panelSprite != null ? Color.white : theme.SlotFill);
            UIKit.Stretch(panel.rectTransform, 10f);

            Button button = frame.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            ClassType classType = info.Class;
            button.onClick.AddListener(() => Select(classType));
            ClassCardHover view = frame.gameObject.AddComponent<ClassCardHover>();
            view.Setup(frame, glow, theme.StoneTint, theme.HudRed, theme.HoverScale, 0.15f + index * CardStagger);
            _views.Add((classType, view));

            RectTransform card = frame.rectTransform;

            // 왼쪽 위 단축키 번호
            Text key = UIKit.CreateText("Key", card, (index + 1).ToString(), theme.BodySize - 4, theme.SubText, FontStyle.Bold);
            UIKit.Place(key.rectTransform, new Vector2(0f, 1f), new Vector2(34f, -32f), new Vector2(40f, 40f));

            Image portrait = UIKit.CreateImage("Portrait", card, info.Portrait, Color.white);
            portrait.preserveAspect = true;
            UIKit.Place(portrait.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -40f - PortraitSize * 0.5f), new Vector2(PortraitSize, PortraitSize));

            Text name = UIKit.CreateText("Name", card, DisplayName(info.Class), theme.HeadingSize, theme.Text, FontStyle.Bold);
            UIKit.Place(name.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -340f), new Vector2(CardWidth - 40f, 60f));

            Text positionText = UIKit.CreateText("Position", card, info.Position, theme.BodySize - 4, theme.Accent);
            UIKit.Place(positionText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -390f), new Vector2(CardWidth - 40f, 34f));

            Text feature = UIKit.CreateText("Feature", card, info.Feature, theme.SmallSize - 3, theme.SubText);
            feature.horizontalOverflow = HorizontalWrapMode.Wrap;
            UIKit.Place(feature.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -445f), new Vector2(CardWidth - 24f, 60f));
        }
    }
}
