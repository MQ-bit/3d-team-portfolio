using UnityEngine;
using UnityEngine.EventSystems;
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
    /// </summary>
    public class ClassSelectScreen : MonoBehaviour
    {
        // 연출 값 (기준 해상도 1920×1080)
        private const float CardWidth = 440f;
        private const float CardHeight = 540f;
        private const float CardSpacing = 56f;
        private const float PortraitSize = 250f;
        private const float HoverScale = 1.05f;

        private static readonly Color TextColor = new Color(0.93f, 0.9f, 0.82f);
        private static readonly Color SubTextColor = new Color(0.68f, 0.65f, 0.6f);
        private static readonly Color FrameColor = new Color(0.62f, 0.6f, 0.58f);
        private static readonly Color FrameHoverColor = new Color(1f, 0.82f, 0.45f);

        [Tooltip("선택 후 불러올 던전 씬 이름 (Build Settings에 들어 있어야 한다)")]
        [SerializeField] private string _dungeonSceneName = "Dungeon";
        [Tooltip("던전 전에 보여 줄 오프닝 컷신 씬 (JU36). 오프닝이 끝나면 던전으로 간다. 비우거나 Build Settings에 없으면 바로 던전으로 간다")]
        [SerializeField] private string _openingSceneName = "Opening";
        [Tooltip("직업 표시 이름을 읽는다")]
        [SerializeField] private GameConfig _config;
        [Tooltip("화면 공통 스타일 (06.ScriptableObjects/UI/UITheme). 결과·엔딩 화면이 같은 테두리·색을 쓴다")]
        [SerializeField] private UIThemeData _theme;
        [SerializeField] private ClassCardInfo[] _cards = System.Array.Empty<ClassCardInfo>();

        [Header("HUD 에셋")]
        [SerializeField] private Sprite _background;
        [SerializeField] private Sprite _cardFrame;
        [SerializeField] private Sprite _cardPanel;

        private Font _font;
        private bool _selected;

        private void Awake()
        {
            UIKit.Use(_theme);
            _font = UIKit.Font;
            Build();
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

        private void Select(ClassType classType)
        {
            if (_selected)
                return;

            _selected = true;
            ClassSelection.Select(classType);
            GameSession.Reset();
            RunResult.Clear();
            bool hasOpening = !string.IsNullOrEmpty(_openingSceneName) && Application.CanStreamedLevelBeLoaded(_openingSceneName);
            SceneFader.Load(hasOpening ? _openingSceneName : _dungeonSceneName);
        }

        // ---------------------------------------------------------------- 화면 만들기

        private void Build()
        {
            var root = (RectTransform)transform;

            Image background = CreateImage("Background", root, _background, new Color(0.08f, 0.07f, 0.1f, 1f));
            Stretch(background.rectTransform);

            Text title = CreateText("Title", root, "직업 선택", 64, TextColor, FontStyle.Bold);
            Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(1200f, 90f));

            Text notice = CreateText("Notice", root, "고른 직업으로 시작하고, 나머지 두 직업은 던전의 감옥에서 구출할 동료가 됩니다.", 26, SubTextColor, FontStyle.Normal);
            Place(notice.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -180f), new Vector2(1400f, 40f));

            int count = _cards.Length;
            float total = count * CardWidth + Mathf.Max(0, count - 1) * CardSpacing;
            for (int i = 0; i < count; i++)
            {
                float x = -total * 0.5f + CardWidth * 0.5f + i * (CardWidth + CardSpacing);
                BuildCard(root, _cards[i], new Vector2(x, -60f));
            }
        }

        private void BuildCard(RectTransform root, ClassCardInfo info, Vector2 position)
        {
            Image frame = CreateImage("Card_" + info.Class, root, _cardFrame, FrameColor);
            Place(frame.rectTransform, new Vector2(0.5f, 0.5f), position, new Vector2(CardWidth, CardHeight));
            frame.raycastTarget = true;   // 카드 전체가 버튼

            Image panel = CreateImage("Panel", frame.rectTransform, _cardPanel, Color.white);
            Stretch(panel.rectTransform, 10f);

            Button button = frame.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            ClassType classType = info.Class;
            button.onClick.AddListener(() => Select(classType));
            frame.gameObject.AddComponent<ClassCardHover>().Setup(frame, FrameColor, FrameHoverColor, HoverScale);

            RectTransform card = frame.rectTransform;

            Image portrait = CreateImage("Portrait", card, info.Portrait, Color.white);
            portrait.preserveAspect = true;
            Place(portrait.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -40f - PortraitSize * 0.5f), new Vector2(PortraitSize, PortraitSize));

            string displayName = _config != null && _config.Companion != null && _config.Companion.TryGetProfile(info.Class, out CompanionClassProfile profile)
                ? profile.DisplayName
                : info.Class.ToString();
            Text name = CreateText("Name", card, displayName, 46, TextColor, FontStyle.Bold);
            Place(name.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -340f), new Vector2(CardWidth - 40f, 60f));

            Text positionText = CreateText("Position", card, info.Position, 26, FrameHoverColor, FontStyle.Normal);
            Place(positionText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -390f), new Vector2(CardWidth - 40f, 34f));

            Text feature = CreateText("Feature", card, info.Feature, 21, SubTextColor, FontStyle.Normal);
            feature.horizontalOverflow = HorizontalWrapMode.Wrap;
            Place(feature.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -445f), new Vector2(CardWidth - 24f, 60f));
        }

        // ---------------------------------------------------------------- UI 도우미

        private static Image CreateImage(string name, Transform parent, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            if (sprite != null && sprite.border != Vector4.zero)
                image.type = Image.Type.Sliced;
            return image;
        }

        private Text CreateText(string name, Transform parent, string content, int size, Color color, FontStyle style)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            Text text = go.GetComponent<Text>();
            text.font = _font;
            text.text = content;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            return text;
        }

        private static void Stretch(RectTransform rect, float inset = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
        }

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
