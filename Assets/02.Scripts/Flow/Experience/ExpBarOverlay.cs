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
        [SerializeField] private Vector2 _size = new Vector2(560f, 8f);
        // 뼈색: 바탕·틀은 어두운 돌로 두고 채움은 은은하게 밝은 바랜 뼈색 (어둡지만 차오르는 부분은 빛나 보이게)
        [SerializeField] private Color _backColor = new Color(0.03f, 0.027f, 0.025f, 0.92f);
        [SerializeField] private Color _fillColor = new Color(0.74f, 0.68f, 0.55f, 1f);
        [SerializeField] private Color _textColor = new Color(0.84f, 0.79f, 0.68f, 1f);
        [Tooltip("비우면 Unity 기본 폰트(LegacyRuntime)")]
        [SerializeField] private Font _font;
        [SerializeField] private int _fontSize = 22;
        [Tooltip("HUD(10) 위, 결과 화면(100) 아래")]
        [SerializeField] private int _sortingOrder = 15;
        [Tooltip("바가 목표 값까지 따라가는 속도 (1초에 채우는 비율)")]
        [SerializeField] private float _fillSpeed = 3f;

        private RectTransform _fill;
        private RectTransform _glow;
        private Image _glowImage;
        private Image _frame;
        private CanvasGroup _group;   // 아래쪽 적이 있을 때 하단 HUD와 같이 흐려진다 (UI_BottomHudFade)
        private float _flashUntil;
        private static Sprite _glowSprite;

        // 아래는 HUD에 맞춘 꾸밈 값이다 (연출 값)
        private const int TickCount = 10;              // 눈금 칸 수
        private const float FrameMultiplier = 16f;     // 책 금속 틀(9-slice 80) 두께 배율: 80 ÷ 16 = 5px
        private const float FramePadding = 5f;
        private const float GlowSize = 22f;
        private const float LevelFlashSeconds = 0.7f;
        private const string WidestLevelText = "Lv. 99";   // 레벨 글자 칸 너비 기준 (왼쪽 정렬로 "Lv" 자리를 고정)
        private const float LabelWidthPadding = 4f;        // 외곽선 두께만큼 여유
        private const float LabelGapAboveBar = FramePadding + 1f;   // 바 테두리(FramePadding) 위로 띄운다
        // 틀은 밝은 청동 대신 HUD 돌 판에 맞춘 어두운 회청동
        private static readonly Color FrameTint = new Color(0.52f, 0.50f, 0.47f, 1f);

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

            _group.alpha = UI_BottomHudFade.CurrentAlpha;

            var leveling = (PlayerLeveling)Party.Player.Leveling;
            // 레벨이 오르면 끝까지 채운 뒤 0부터 다시 채운다
            if (leveling.Level != _shownLevel)
            {
                if (_shownLevel != 0)
                {
                    _flashUntil = Time.unscaledTime + LevelFlashSeconds;
                }

                _shown = _shownLevel == 0 ? leveling.LevelProgress : 0f;
                _shownLevel = leveling.Level;
                _label.text = $"Lv. {leveling.Level}";
            }

            _shown = Mathf.MoveTowards(_shown, leveling.LevelProgress, _fillSpeed * Time.unscaledDeltaTime);
            _fill.anchorMax = new Vector2(_shown, 1f);

            // 채움 끝에서 숨 쉬는 빛, 레벨이 오르는 순간 바·글자가 번쩍인다
            float flash = Mathf.Clamp01((_flashUntil - Time.unscaledTime) / LevelFlashSeconds);
            float breath = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.4f);
            _glow.anchorMin = _glow.anchorMax = new Vector2(_shown, 0.5f);
            Color glowColor = _fillColor;
            glowColor.a = _shown > 0.005f ? Mathf.Max(Mathf.Lerp(0.3f, 0.6f, breath), flash) : flash;
            _glowImage.color = glowColor;
            _label.rectTransform.localScale = Vector3.one * (1f + 0.25f * flash);
            _label.color = Color.Lerp(_textColor, Color.white, flash);
            if (_frame != null)
            {
                _frame.color = Color.Lerp(FrameTint, Color.white, flash);
            }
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
            _group = canvasObject.AddComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;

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

            // 채움 윗면 광택: 위쪽 절반을 옅게 밝힌다
            Image shine = CreateImage("Shine", _fill, new Color(1f, 1f, 1f, 0.17f));
            RectTransform shineRect = shine.rectTransform;
            shineRect.anchorMin = new Vector2(0f, 0.5f);
            shineRect.anchorMax = Vector2.one;
            shineRect.offsetMin = shineRect.offsetMax = Vector2.zero;

            // 10칸 눈금: 채움 위에 가는 어두운 선
            for (int i = 1; i < TickCount; i++)
            {
                Image tick = CreateImage("Tick", backRect, new Color(0f, 0f, 0f, 0.45f));
                RectTransform tickRect = tick.rectTransform;
                tickRect.anchorMin = new Vector2((float)i / TickCount, 0f);
                tickRect.anchorMax = new Vector2((float)i / TickCount, 1f);
                tickRect.sizeDelta = new Vector2(1.5f, 0f);
                tickRect.anchoredPosition = Vector2.zero;
            }

            // 채움 끝에서 숨 쉬는 둥근 빛
            // ??=는 파괴된 그림도 살아 있다고 봐서(빠른 플레이 진입에서 static이 남는다) Unity 방식으로 비교한다
            if (_glowSprite == null)
            {
                _glowSprite = CreateGlowSprite();
            }

            _glowImage = CreateImage("EndGlow", backRect, Color.clear);
            _glowImage.sprite = _glowSprite;
            _glow = _glowImage.rectTransform;
            _glow.sizeDelta = new Vector2(GlowSize, GlowSize);
            _glow.anchoredPosition = Vector2.zero;

            // HUD·책과 같은 밝은 청동 금속 틀 (그림이 없으면 틀 없이 둔다)
            Sprite frameSprite = Resources.Load<Sprite>("UIBookFrame");
            if (frameSprite != null)
            {
                _frame = CreateImage("Frame", canvasObject.transform, FrameTint);
                _frame.sprite = frameSprite;
                _frame.type = Image.Type.Sliced;
                _frame.fillCenter = false;
                _frame.pixelsPerUnitMultiplier = FrameMultiplier;
                RectTransform frameRect = _frame.rectTransform;
                frameRect.anchorMin = frameRect.anchorMax = new Vector2(0.5f, 0f);
                frameRect.pivot = new Vector2(0.5f, 0f);
                frameRect.anchoredPosition = _offset - new Vector2(0f, FramePadding);
                frameRect.sizeDelta = _size + Vector2.one * (FramePadding * 2f);
            }

            var textObject = new GameObject("Level", typeof(RectTransform), typeof(Text), typeof(Outline));
            textObject.transform.SetParent(backRect, false);
            RectTransform textRect = textObject.GetComponent<RectTransform>();
            // 11/29 (송재현): 바 위 왼쪽 끝. 오른쪽 끝에는 "[Tab] 세부 정보" 안내가 마주 선다 (UI_SkillBar)
            textRect.anchorMin = textRect.anchorMax = new Vector2(0f, 1f);
            textRect.pivot = new Vector2(0f, 0f);
            textRect.anchoredPosition = new Vector2(0f, LabelGapAboveBar);
            textRect.sizeDelta = new Vector2(120f, _fontSize * 1.5f);
            _label = textObject.GetComponent<Text>();
            _label.font = _font != null ? _font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _label.fontSize = _fontSize;
            _label.fontStyle = FontStyle.Bold;
            // 11/29 (송재현): 왼쪽 정렬. 글자 칸 너비를 가장 긴 레벨("Lv. 99")에 맞춰 두어, 레벨이 두 자리가 되어도 "Lv" 자리가 움직이지 않는다
            _label.alignment = TextAnchor.MiddleLeft;
            _label.color = _textColor;
            _label.raycastTarget = false;
            textObject.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            _label.text = WidestLevelText;
            textRect.sizeDelta = new Vector2(Mathf.Ceil(_label.preferredWidth) + LabelWidthPadding, textRect.sizeDelta.y);
            _label.text = string.Empty;
        }

        private static Sprite CreateGlowSprite()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "ExpBarGlow",
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,   // 플레이를 끝내도 지워지지 않게 (static으로 다시 쓴다)
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    float edge = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, edge * edge * (3f - 2f * edge));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            var sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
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
