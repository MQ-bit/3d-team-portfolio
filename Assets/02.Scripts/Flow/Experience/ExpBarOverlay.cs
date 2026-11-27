using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 임시 경험치 바와 레벨 글자 (JH23-1). 플레이어의 PlayerLeveling을 읽어 스킬 바 위에 가는 바로 그린다.
    /// HUD 프리팹을 고치지 않도록 스스로 만든 오버레이 캔버스에 그린다 (BoneCounter와 같은 방식).
    /// 정식 경험치 바가 HUD에 생기면 이 컴포넌트를 지운다.
    /// </summary>
    public sealed class ExpBarOverlay : MonoBehaviour
    {
        // 아래는 연출 값이다 (게임플레이 수치 아님)
        [Tooltip("화면 아래 가운데 기준 위치 (1920×1080 기준 px). 스킬 바 바로 위")]
        [SerializeField] private Vector2 _offset = new Vector2(0f, 128f);
        [SerializeField] private Vector2 _size = new Vector2(780f, 10f);
        [SerializeField] private Color _backColor = new Color(0f, 0f, 0f, 0.55f);
        [SerializeField] private Color _fillColor = new Color(0.95f, 0.88f, 0.62f, 1f);
        [SerializeField] private Color _textColor = new Color(0.95f, 0.88f, 0.62f, 1f);
        [Tooltip("비우면 Unity 기본 폰트(LegacyRuntime)")]
        [SerializeField] private Font _font;
        [SerializeField] private int _fontSize = 22;
        [Tooltip("HUD(10) 위, 결과 화면(100) 아래")]
        [SerializeField] private int _sortingOrder = 15;
        [Tooltip("바가 목표 값까지 따라가는 속도 (1초에 채우는 비율)")]
        [SerializeField] private float _fillSpeed = 3f;

        private RectTransform _fill;

        /// <summary>경험치 바 영역 (튜토리얼 테두리용).</summary>
        public RectTransform BarRect { get; private set; }
        private Text _label;
        private float _shown;
        private int _shownLevel;

        private void Awake()
        {
            BuildCanvas();
        }

        private void LateUpdate()
        {
            bool visible = Party.HasPlayer && Party.Player.Leveling is PlayerLeveling;
            _fill.parent.gameObject.SetActive(visible);
            if (!visible)
            {
                return;
            }

            var leveling = (PlayerLeveling)Party.Player.Leveling;
            // 레벨이 오르면 끝까지 채운 뒤 0부터 다시 채운다
            if (leveling.Level != _shownLevel)
            {
                _shown = _shownLevel == 0 ? leveling.LevelProgress : 0f;
                _shownLevel = leveling.Level;
                _label.text = $"Lv. {leveling.Level}";
            }

            _shown = Mathf.MoveTowards(_shown, leveling.LevelProgress, _fillSpeed * Time.unscaledDeltaTime);
            _fill.anchorMax = new Vector2(_shown, 1f);
        }

        // 클릭을 받지 않는 오버레이 캔버스에 배경·채움·레벨 글자를 만든다
        private void BuildCanvas()
        {
            var canvasObject = new GameObject("ExpBarCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = _sortingOrder;
            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            Image back = CreateImage("ExpBar", canvasObject.transform, _backColor);
            RectTransform backRect = back.rectTransform;
            BarRect = backRect;
            backRect.anchorMin = backRect.anchorMax = new Vector2(0.5f, 0f);
            backRect.pivot = new Vector2(0.5f, 0f);
            backRect.anchoredPosition = _offset;
            backRect.sizeDelta = _size;

            Image fill = CreateImage("Fill", backRect, _fillColor);
            _fill = fill.rectTransform;
            _fill.anchorMin = Vector2.zero;
            _fill.anchorMax = new Vector2(0f, 1f);
            _fill.offsetMin = _fill.offsetMax = Vector2.zero;

            var textObject = new GameObject("Level", typeof(RectTransform), typeof(Text), typeof(Outline));
            textObject.transform.SetParent(backRect, false);
            RectTransform textRect = textObject.GetComponent<RectTransform>();
            textRect.anchorMin = textRect.anchorMax = new Vector2(0f, 0.5f);
            textRect.pivot = new Vector2(1f, 0.5f);
            textRect.anchoredPosition = new Vector2(-10f, 0f);
            textRect.sizeDelta = new Vector2(120f, _fontSize * 1.5f);
            _label = textObject.GetComponent<Text>();
            _label.font = _font != null ? _font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _label.fontSize = _fontSize;
            _label.fontStyle = FontStyle.Bold;
            _label.alignment = TextAnchor.MiddleRight;
            _label.color = _textColor;
            _label.raycastTarget = false;
            textObject.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
        }

        private static Image CreateImage(string name, Transform parent, Color color)
        {
            var imageObject = new GameObject(name, typeof(RectTransform), typeof(Image));
            imageObject.transform.SetParent(parent, false);
            Image image = imageObject.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }
    }
}
