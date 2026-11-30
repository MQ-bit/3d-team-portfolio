using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 코드로 만드는 화면의 공통 부품 (11/23). 같은 테마(UIThemeData)로 캔버스·글자·돌 테두리 판·버튼을 만든다.
    /// 테마는 그 화면의 컴포넌트가 인스펙터로 받아 UIKit.Theme에 넘긴다. 아무도 넘기지 않았으면 기본값(그림 없음)을 쓴다.
    /// </summary>
    public static class UIKit
    {
        private static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);

        private static UIThemeData _theme;
        private static UIThemeData _fallback;
        private static Font _font;

        /// <summary>지금 쓰는 테마. 테마를 가진 화면이 처음 켜질 때 넣어 둔다.</summary>
        public static UIThemeData Theme
        {
            get
            {
                if (_theme != null)
                {
                    return _theme;
                }

                if (_fallback == null)
                {
                    _fallback = ScriptableObject.CreateInstance<UIThemeData>();
                    _fallback.hideFlags = HideFlags.HideAndDontSave;
                }

                return _fallback;
            }
        }

        /// <summary>테마 글꼴. 테마에 없으면(테마를 넣는 화면 없이 씬을 바로 켠 경우) 게임 글꼴(Resources/Jua-Regular), 그것도 없으면 Unity 기본 글꼴.</summary>
        public static Font Font => Theme.Font != null ? Theme.Font : GameFont;

        private const string GameFontName = "Jua-Regular";   // 07.Fonts/Resources (SIL OFL 1.1, 07.Fonts/Jua-OFL.txt)

        private static Font GameFont => _font != null ? _font : _font = Resources.Load<Font>(GameFontName) ?? BuiltinFont;

        private static Font BuiltinFont => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        /// <summary>게임 글꼴(주아체)은 굵은 체가 따로 없어 굵게를 흉내 내면 글자가 번진다. 게임 글꼴일 때는 굵게를 일반으로 바꾼다 (주아체는 원래 획이 굵다).</summary>
        public static FontStyle Style(FontStyle style) => style == FontStyle.Bold && Font != BuiltinFont ? FontStyle.Normal : style;

        /// <summary>
        /// root 아래 글자 중 Unity 기본 글꼴(프리팹·씬에 저장된 것)을 쓰는 것만 게임 글꼴로 바꾼다.
        /// 코드로 만드는 글자는 처음부터 UIKit.Font를 쓰고, 프리팹·씬 글자는 저장된 값을 고치지 않고 실행할 때 바꾼다.
        /// </summary>
        public static void ApplyGameFont(Transform root)
        {
            Font builtin = BuiltinFont;
            Font font = Font;
            if (root == null || font == builtin)
            {
                return;
            }

            foreach (Text text in root.GetComponentsInChildren<Text>(true))
            {
                if (text.font == null || text.font == builtin || text.font.name == "Arial" || text.font == font)
                {
                    text.font = font;
                    text.fontStyle = Style(text.fontStyle);
                }
            }
        }

        // 씬이 열릴 때마다 그 씬의 프리팹·씬 글자(HUD, 오프닝·엔딩 자막 등)를 게임 글꼴로 바꾼다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void HookGameFont()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoadedApplyFont;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoadedApplyFont;
            OnSceneLoadedApplyFont(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), UnityEngine.SceneManagement.LoadSceneMode.Single);
        }

        private static void OnSceneLoadedApplyFont(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                ApplyGameFont(root.transform);
            }
        }

        private const int SoftGlowSize = 128;
        private static Sprite _softGlow;

        /// <summary>가운데가 밝고 가장자리로 부드럽게 사라지는 둥근 빛 (뒤 빛·불티용). 처음 쓸 때 한 번 만든다.</summary>
        private static Sprite _barFill;

        /// <summary>
        /// 가는 진행 막대 채움 질감 (미니맵 밑 탈출 카운트다운·습격 진행). 흰 바탕에 위 가장자리 빛줄, 아래로 짙어지는 명암, 옅은 가로 결.
        /// 색은 Image가 칠한다.
        /// </summary>
        public static Sprite BarFill => _barFill ??= UI_StarShine.DrawSprite(64, (x, y) =>
        {
            float v = (y + 1f) * 0.5f;                                   // 0 아래 ~ 1 위
            float shade = Mathf.Lerp(0.62f, 1f, Mathf.SmoothStep(0f, 1f, v));
            float rim = Mathf.Clamp01(1f - Mathf.Abs(v - 0.82f) * 9f) * 0.35f;   // 위쪽 빛줄
            float grain = (Mathf.PerlinNoise(x * 9f + 3f, y * 1.5f) - 0.5f) * 0.14f;   // 가로로 흐르는 결
            float light = Mathf.Clamp01(shade + rim + grain);
            return new Color(light, light, light, 1f);
        });

        public static Sprite SoftGlow
        {
            get
            {
                if (_softGlow != null)
                {
                    return _softGlow;
                }

                var texture = new Texture2D(SoftGlowSize, SoftGlowSize, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                var pixels = new Color32[SoftGlowSize * SoftGlowSize];
                float half = (SoftGlowSize - 1) * 0.5f;
                for (int y = 0; y < SoftGlowSize; y++)
                {
                    for (int x = 0; x < SoftGlowSize; x++)
                    {
                        float d = Mathf.Clamp01(new Vector2(x - half, y - half).magnitude / half);
                        float a = (1f - d) * (1f - d);   // 가장자리로 갈수록 빠르게 옅어진다
                        pixels[y * SoftGlowSize + x] = new Color(1f, 1f, 1f, a);
                    }
                }

                texture.SetPixels32(pixels);
                texture.Apply();
                _softGlow = Sprite.Create(texture, new Rect(0f, 0f, SoftGlowSize, SoftGlowSize), new Vector2(0.5f, 0.5f));
                _softGlow.hideFlags = HideFlags.HideAndDontSave;
                return _softGlow;
            }
        }

        /// <summary>화면이 인스펙터로 받은 테마를 공통 테마로 쓴다 (비어 있으면 무시).</summary>
        public static void Use(UIThemeData theme)
        {
            if (theme != null)
            {
                _theme = theme;
            }
        }

        /// <summary>화면을 덮는 캔버스 (기준 해상도 1920×1080, 가로·세로 반반 맞춤).</summary>
        public static Canvas CreateCanvas(string name, Transform parent, int sortingOrder, out CanvasGroup group)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
            go.transform.SetParent(parent, false);
            Canvas canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.matchWidthOrHeight = 0.5f;
            group = go.GetComponent<CanvasGroup>();
            return canvas;
        }

        public static Image CreateImage(string name, Transform parent, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            if (sprite != null && sprite.border != Vector4.zero)
            {
                image.type = Image.Type.Sliced;
            }

            return image;
        }

        /// <summary>
        /// 에셋 설명을 화면에 보여 줄 문장으로 바꾼다: 기획 표시용 "(가안)"·"(가안, …)"을 뺀다.
        /// 에셋에는 팀 규칙대로 가안 표시를 남기고, 플레이어 화면에서만 지운다.
        /// </summary>
        public static string PlayerText(string text)
        {
            return string.IsNullOrEmpty(text)
                ? text
                : System.Text.RegularExpressions.Regex.Replace(text, @"\s*\(가안[^)]*\)", string.Empty).Trim();
        }

        public static Text CreateText(string name, Transform parent, string content, int size, Color color, FontStyle style = FontStyle.Normal)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            Text text = go.GetComponent<Text>();
            text.font = Font;
            text.text = content;
            text.fontSize = size;
            text.fontStyle = Style(style);
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            return text;
        }

        /// <summary>화면 제목: 강조색 굵은 글자 + 어두운 테두리. size가 0이면 테마 제목 크기.</summary>
        public static Text CreateTitle(string name, Transform parent, string content, int size = 0)
        {
            UIThemeData theme = Theme;
            Text title = CreateText(name, parent, content, size > 0 ? size : theme.TitleSize, theme.Accent, FontStyle.Bold);
            title.gameObject.AddComponent<Outline>().effectColor = theme.TitleOutline;
            return title;
        }

        /// <summary>
        /// 글자 칸에 뼈 글자 그림(Resources/Word_이름)을 겹칠 Image를 만든다. 글자의 자식이라 글자의 크기·위치·팝을 같이 따른다.
        /// height는 그림 높이(px). 처음엔 숨겨 두고 SetWord가 켠다.
        /// </summary>
        public static Image CreateWordArt(Text text, float height)
        {
            Image art = CreateImage("WordArt", text.rectTransform, null, Color.white);
            art.raycastTarget = false;
            art.preserveAspect = true;
            Place(art.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(height * 6f, height));
            art.enabled = false;
            return art;
        }

        /// <summary>
        /// 뼈 글자 그림이 있으면 그림을 보이고 글자는 숨긴다 (외곽선·그림자도 같이 꺼진다). 없으면 fallback 글자를 그대로 쓴다.
        /// word가 null이면 그림을 끄고 글자만 쓴다.
        /// </summary>
        public static void SetWord(Text text, Image art, string word, string fallback)
        {
            Sprite sprite = word != null ? Resources.Load<Sprite>("Word_" + word) : null;
            text.text = fallback;
            bool useArt = sprite != null && art != null;
            text.enabled = !useArt;
            foreach (BaseMeshEffect effect in text.GetComponents<BaseMeshEffect>())
            {
                effect.enabled = !useArt;
            }

            if (art != null)
            {
                art.sprite = sprite;
                art.enabled = useArt;
            }
        }

        /// <summary>제목 아래 가는 강조색 줄.</summary>
        public static Image CreateDivider(Transform parent, float width, float alpha = 0.45f)
        {
            Color accent = Theme.Accent;
            Image divider = CreateImage("Divider", parent, null, new Color(accent.r, accent.g, accent.b, alpha));
            divider.rectTransform.sizeDelta = new Vector2(width, 2f);
            return divider;
        }

        private static Sprite _boneDivider;
        private const float BoneDividerAspect = 1024f / 128f;   // TitleMenuDivider 그림 비율
        private const float BoneDividerKnob = 120f;   // 늘려도 크기를 지키는 양 끝 뼈마디 폭 (px)
        private const float BoneDividerTexHeight = 128f * 100f / 100f;   // 그림 높이(px) × (캔버스 기준 PPU 100 / 그림 PPU 100)
        private static readonly Color BoneDividerTint = new Color(1f, 1f, 1f, 0.55f);   // 타이틀 메뉴 구분선과 같게: 글자보다 튀지 않는 반투명

        /// <summary>
        /// 타이틀 메뉴와 같은 뼈 구분선. 어두운 화면 위 큰 제목 밑에만 쓴다 (테두리 판 안에서는 답답해 보인다).
        /// 높이로 굵기를 정한다. width를 주면 양 끝 뼈마디는 그대로 두고 가운데 대만 늘려 그 폭으로,
        /// 주지 않으면 그림 비율대로. (9-slice 좌우 120px은 코드에서 만든 복사본에만, 원본 그림 설정은 그대로) 그림이 없으면 CreateDivider의 가는 금색 줄.
        /// </summary>
        public static Image CreateBoneDivider(Transform parent, float height, float width = 0f)
        {
            if (_boneDivider == null && Resources.Load<Sprite>("TitleMenuDivider") is Sprite source)
            {
                // 원본 그림(타이틀 씬이 그대로 쓴다)은 건드리지 않고, 좌우 뼈마디(120px)만 고정한 9칸 복사본을 따로 만든다
                _boneDivider = Sprite.Create(source.texture, source.rect, new Vector2(0.5f, 0.5f), source.pixelsPerUnit, 0,
                    SpriteMeshType.FullRect, new Vector4(BoneDividerKnob, 0f, BoneDividerKnob, 0f));
                _boneDivider.hideFlags = HideFlags.HideAndDontSave;
            }

            if (width <= 0f)
            {
                width = height * BoneDividerAspect;
            }

            if (_boneDivider == null)
            {
                return CreateDivider(parent, width);
            }

            Image divider = CreateImage("BoneDivider", parent, _boneDivider, BoneDividerTint);
            divider.raycastTarget = false;
            divider.type = Image.Type.Sliced;
            divider.pixelsPerUnitMultiplier = BoneDividerTexHeight / height;   // 뼈마디가 굵기에 맞는 크기가 되게
            divider.rectTransform.sizeDelta = new Vector2(width, height);
            return divider;
        }

        /// <summary>화면 위(top) 또는 아래를 가로로 덮는 어두운 띠. 3D 화면 위 글자를 읽기 쉽게 한다.</summary>
        private static Sprite _shadeFadeTop;
        private static Sprite _shadeFadeBottom;

        public static Image CreateShadeBand(string name, Transform parent, bool top, float height)
        {
            // 화면 안쪽 가장자리는 서서히 옅어진다 (단색 띠는 무대 위에 가로 경계선이 또렷하게 남는다).
            // 아래 띠는 띠를 뒤집지 않고 그림을 따로 그린다: 뒤집으면 띠와 자식(도입부 자막)이 화면 밖 아래로 나간다
            _shadeFadeTop ??= ShadeFade(true);
            _shadeFadeBottom ??= ShadeFade(false);
            Image band = CreateImage(name, parent, top ? _shadeFadeTop : _shadeFadeBottom, Theme.Shade);
            RectTransform rect = band.rectTransform;
            float y = top ? 1f : 0f;
            rect.anchorMin = new Vector2(0f, y);
            rect.anchorMax = new Vector2(1f, y);
            rect.pivot = new Vector2(0.5f, y);
            rect.sizeDelta = new Vector2(0f, height);
            rect.anchoredPosition = Vector2.zero;
            return band;
        }

        // 화면 가장자리 쪽(위 띠는 위, 아래 띠는 아래)이 짙고 안쪽으로 옅어지는 세로 그러데이션
        private static Sprite ShadeFade(bool top) =>
            UI_StarShine.DrawSprite(64, (x, v) => new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-1f, 0f, top ? v : -v))));

        private const string BoneFrameName = "LevelUpCardBoneFrame";   // 04.Art/UI/LevelUp/Resources
        private const float BoneFrameMultiplier = 2.4f;                 // 테두리 약 50 UI
        // 버튼·결과 기록 칸 테두리: 카드 돌 테두리에서 모서리 뼈를 뺀 질감 있는 그림 ([F] 키·경험치 바와 같다).
        // 작게 반복되는 칸(HUD 스킬 칸, 직업 선택 스킬 칸)은 이 함수를 쓰지 않고 밋밋한 돌 액자(HUD_PlateFrame) 그대로
        private const string SlotFrameName = "HUD_KeyFrame";            // 04.Art/UI/HUD/Resources
        private const float SlotFrameMultiplier = 8.7f;                 // 9-slice 96 ÷ 8.7 ≈ 11 UI (버튼 높이 70에 맞춘 두께)
        private const float StoneInset = 14f;   // 돌 테두리 안쪽으로 돌결 판이 들어가는 정도
        private const float SlotInset = 9f;     // 칸 테두리 안쪽 어두운 바탕 (돌 띠 약 8 안쪽부터 덮는다)

        /// <summary>
        /// 인게임 HUD와 같은 돌 판: 스킬바의 돌결 판 위에 미니맵과 같은 돌 테두리를 얹는다. 반환값은 판(바깥) 이미지이고,
        /// 그 아래에 붙인 내용은 테두리 위에 그려진다. 테마에 HUD 돌 그림이 없으면 예전 테두리 + 어두운 판으로 만든다.
        /// </summary>
        public static Image CreateFramedPanel(string name, Transform parent, Vector2 position, Vector2 size)
        {
            UIThemeData theme = Theme;
            // 레벨업 카드·Esc 메뉴와 같은 뼈 카드 테두리 한 장 (안쪽 어두운 바탕 포함). 그림이 없으면 아래 테마 판
            Sprite boneFrame = Resources.Load<Sprite>(BoneFrameName);
            if (boneFrame != null)
            {
                Image card = CreateImage(name, parent, boneFrame, Color.white);
                card.type = Image.Type.Sliced;
                card.pixelsPerUnitMultiplier = BoneFrameMultiplier;
                Place(card.rectTransform, new Vector2(0.5f, 0.5f), position, size);
                return card;
            }

            if (theme.StoneFrame == null)
            {
                Image frame = CreateImage(name, parent, theme.Frame, theme.Frame != null ? theme.FrameNormal : theme.Background);
                Place(frame.rectTransform, new Vector2(0.5f, 0.5f), position, size);
                Image panel = CreateImage("Panel", frame.rectTransform, theme.Panel, theme.Panel != null ? Color.white : theme.Background);
                Stretch(panel.rectTransform, 8f);
                return frame;
            }

            // 바깥은 투명한 판, 그 안에 돌결 → 돌 테두리 순서로 깐다 (내용은 그 뒤에 붙어 맨 위에 그려진다)
            Image root = CreateImage(name, parent, null, Color.clear);
            Place(root.rectTransform, new Vector2(0.5f, 0.5f), position, size);
            Image fill = CreateImage("Stone", root.rectTransform, theme.StoneFill != null ? theme.StoneFill : theme.Panel, theme.StoneTint);
            Stretch(fill.rectTransform, StoneInset);
            Image border = CreateImage("Frame", root.rectTransform, theme.StoneFrame, theme.StoneTint);
            Stretch(border.rectTransform);
            return root;
        }

        /// <summary>스킬 칸과 같은 칸: 칸 테두리 + 어두운 바탕. 반환값은 테두리 이미지 (마우스를 올렸을 때 색을 바꾸는 곳).</summary>
        public static Image CreateSlot(string name, Transform parent, Vector2 position, Vector2 size)
        {
            UIThemeData theme = Theme;
            // 질감 있는 카드 돌 테두리(뼈 없는 버전). 그림이 없으면 테마 칸 테두리
            Sprite stone = Resources.Load<Sprite>(SlotFrameName);
            Image frame = CreateImage(name, parent, stone != null ? stone : theme.SlotFrame != null ? theme.SlotFrame : theme.Frame, stone != null ? Color.white : theme.StoneTint);
            if (stone != null)
            {
                frame.type = Image.Type.Sliced;
                frame.fillCenter = false;
                frame.pixelsPerUnitMultiplier = SlotFrameMultiplier;
            }

            Place(frame.rectTransform, new Vector2(0.5f, 0.5f), position, size);
            Image fill = CreateImage("Fill", frame.rectTransform, null, theme.SlotFill);
            Stretch(fill.rectTransform, SlotInset);
            return frame;
        }

        /// <summary>스킬 칸 테두리 버튼. 마우스를 올리면 테두리가 제목과 같은 금색(Accent)이 되고 살짝 커진다.</summary>
        public static Button CreateButton(string label, Transform parent, Vector2 position, UnityAction onClick)
        {
            UIThemeData theme = Theme;
            Image frame = CreateSlot("Button_" + label, parent, position, theme.ButtonSize2);
            frame.raycastTarget = true;
            Button button = frame.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(onClick);
            frame.gameObject.AddComponent<UIHoverFrame>().Setup(frame, frame.color, theme.Accent, theme.HoverScale);

            Text text = CreateText("Label", frame.rectTransform, label, theme.ButtonSize, theme.Text, FontStyle.Bold);
            Stretch(text.rectTransform);
            return button;
        }

        /// <summary>버튼 클릭은 EventSystem이 있어야 받는다. 없는 씬(컷신 등)에서 만든다.</summary>
        public static void EnsureEventSystem()
        {
            if (EventSystem.current == null && Object.FindFirstObjectByType<EventSystem>() == null)
            {
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            }
        }

        internal static float StoneGrain(float x, float y)
        {
            float mottling = Mathf.PerlinNoise(17f + x * 5f, 29f + y * 7f);
            float pits = Mathf.PerlinNoise(43f + x * 24f, 11f + y * 27f);
            float chips = Mathf.PerlinNoise(3f + x * 68f, 37f + y * 71f);
            return mottling * 0.55f + pits * 0.30f + chips * 0.15f;
        }

        public static void Stretch(RectTransform rect, float inset = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
        }

        public static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }

    /// <summary>마우스를 올리면 테두리 색과 크기를 바꾼다 (직업 카드와 같은 반응).</summary>
    public class UIHoverFrame : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private Image _frame;
        private Color _normal;
        private Color _hover;
        private float _scale;

        public void Setup(Image frame, Color normal, Color hover, float scale)
        {
            _frame = frame;
            _normal = normal;
            _hover = hover;
            _scale = scale;
        }

        public void OnPointerEnter(PointerEventData eventData) => Set(true);

        public void OnPointerExit(PointerEventData eventData) => Set(false);

        private void OnDisable() => Set(false);

        private void Set(bool hover)
        {
            if (_frame != null && _frame.sprite != null)
            {
                _frame.color = hover ? _hover : _normal;
            }

            transform.localScale = Vector3.one * (hover ? _scale : 1f);
        }
    }
}
