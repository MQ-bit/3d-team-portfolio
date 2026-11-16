using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>직업 카드에 보일 그림과 한 줄 소개. 수치·스킬은 GameConfig의 직업 데이터에서 읽는다.</summary>
    [System.Serializable]
    public struct ClassCardInfo
    {
        public ClassType Class;
        public Sprite Portrait;
        [Tooltip("카드의 한 줄 소개 (예: 근접 · 적진 돌파)")]
        public string Role;
    }

    /// <summary>
    /// 직업 선택 화면. 직업 카드 세 장을 직업 데이터(GameConfig)와 HUD 에셋으로 만들고, 카드를 누르면 선택을 저장하고 던전 씬을 불러온다.
    /// 카드의 스킬 이름·아이콘·체력·이동 속도는 데이터에서 읽으므로 스킬이 바뀌어도 화면을 고치지 않아도 된다.
    /// UI는 이 컴포넌트가 붙은 Canvas 아래에 실행할 때 만든다 (배치·크기는 연출 값).
    /// </summary>
    public class ClassSelectScreen : MonoBehaviour
    {
        // 연출 값 (기준 해상도 1920×1080)
        private const float CardWidth = 440f;
        private const float CardHeight = 690f;
        private const float CardSpacing = 56f;
        private const float PortraitSize = 190f;
        private const float IconSize = 54f;
        private const float HoverScale = 1.05f;

        private static readonly Color TextColor = new Color(0.93f, 0.9f, 0.82f);
        private static readonly Color SubTextColor = new Color(0.68f, 0.65f, 0.6f);
        private static readonly Color FrameColor = new Color(0.62f, 0.6f, 0.58f);
        private static readonly Color FrameHoverColor = new Color(1f, 0.82f, 0.45f);

        [Tooltip("선택 후 불러올 던전 씬 이름 (Build Settings에 들어 있어야 한다)")]
        [SerializeField] private string _dungeonSceneName = "Dungeon";
        [Tooltip("직업 수치와 스킬(이름·아이콘)을 읽는다")]
        [SerializeField] private GameConfig _config;
        [SerializeField] private ClassCardInfo[] _cards = System.Array.Empty<ClassCardInfo>();

        [Header("HUD 에셋")]
        [SerializeField] private Sprite _background;
        [SerializeField] private Sprite _cardFrame;
        [SerializeField] private Sprite _cardPanel;
        [SerializeField] private Sprite _portraitFrame;
        [SerializeField] private Sprite _iconFrame;

        private Font _font;
        private bool _selected;

        private void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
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
            SceneManager.LoadScene(_dungeonSceneName);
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
                BuildCard(root, _cards[i], new Vector2(x, -70f));
            }
        }

        private void BuildCard(RectTransform root, ClassCardInfo info, Vector2 position)
        {
            ClassStatsData stats = _config != null ? _config.GetClass(info.Class) : null;

            Image frame = CreateImage("Card_" + info.Class, root, _cardFrame, FrameColor);
            Place(frame.rectTransform, new Vector2(0.5f, 0.5f), position, new Vector2(CardWidth, CardHeight));
            frame.raycastTarget = true;   // 카드 전체가 버튼

            Image panel = CreateImage("Panel", frame.rectTransform, _cardPanel, Color.white);
            Stretch(panel.rectTransform, 10f);
            panel.raycastTarget = false;

            Button button = frame.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            ClassType classType = info.Class;
            button.onClick.AddListener(() => Select(classType));
            frame.gameObject.AddComponent<ClassCardHover>().Setup(frame, FrameColor, FrameHoverColor, HoverScale);

            RectTransform card = frame.rectTransform;

            Image ring = CreateImage("PortraitFrame", card, _portraitFrame, FrameColor);
            Place(ring.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -40f - PortraitSize * 0.5f), new Vector2(PortraitSize + 24f, PortraitSize + 24f));
            Image portrait = CreateImage("Portrait", card, info.Portrait, Color.white);
            portrait.preserveAspect = true;
            Place(portrait.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -40f - PortraitSize * 0.5f), new Vector2(PortraitSize, PortraitSize));

            string displayName = stats != null && _config.Companion != null && _config.Companion.TryGetProfile(info.Class, out CompanionClassProfile profile)
                ? profile.DisplayName
                : info.Class.ToString();
            Text name = CreateText("Name", card, displayName, 44, TextColor, FontStyle.Bold);
            Place(name.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -290f), new Vector2(CardWidth - 40f, 56f));

            Text role = CreateText("Role", card, info.Role, 24, SubTextColor, FontStyle.Normal);
            Place(role.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -334f), new Vector2(CardWidth - 40f, 32f));

            if (stats == null)
                return;

            Text numbers = CreateText("Stats", card, $"체력 {stats.MaxHp:0}   ·   이동 {stats.MoveSpeed:0.0}", 22, SubTextColor, FontStyle.Normal);
            Place(numbers.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -370f), new Vector2(CardWidth - 40f, 30f));

            float y = -420f;
            if (stats.Passive != null)
            {
                AddSkillRow(card, "패시브", stats.Passive.Icon, stats.Passive.DisplayName, y);
                y -= IconSize + 10f;
            }

            AddSkillRow(card, "Q", stats.GetSkill(SkillSlot.Q), y);
            y -= IconSize + 10f;
            AddSkillRow(card, "E", stats.GetSkill(SkillSlot.E), y);
            y -= IconSize + 10f;
            AddSkillRow(card, "R", stats.GetSkill(SkillSlot.R), y);
        }

        private void AddSkillRow(RectTransform card, string key, SkillData skill, float y)
        {
            if (skill != null)
                AddSkillRow(card, key, skill.Icon, skill.DisplayName, y);
        }

        private void AddSkillRow(RectTransform card, string key, Sprite icon, string skillName, float y)
        {
            const float left = 44f;
            Image iconFrame = CreateImage("IconFrame_" + key, card, _iconFrame, FrameColor);
            PlaceLeft(iconFrame.rectTransform, new Vector2(left, y), new Vector2(IconSize, IconSize));
            Image image = CreateImage("Icon_" + key, iconFrame.rectTransform, icon, Color.white);
            image.preserveAspect = true;
            Stretch(image.rectTransform, 5f);

            Text keyText = CreateText("Key_" + key, card, key, 20, FrameHoverColor, FontStyle.Bold);
            keyText.alignment = TextAnchor.MiddleLeft;
            PlaceLeft(keyText.rectTransform, new Vector2(left + IconSize + 16f, y), new Vector2(80f, IconSize));

            Text nameText = CreateText("SkillName_" + key, card, skillName, 24, TextColor, FontStyle.Normal);
            nameText.alignment = TextAnchor.MiddleLeft;
            PlaceLeft(nameText.rectTransform, new Vector2(left + IconSize + 96f, y), new Vector2(CardWidth - IconSize - 160f, IconSize));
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

        private static void PlaceLeft(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
