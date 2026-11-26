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

        /// <summary>테마 글꼴. 테마에 없으면 Unity 기본 글꼴.</summary>
        public static Font Font => Theme.Font != null ? Theme.Font : BuiltinFont;

        private static Font BuiltinFont => _font != null ? _font : _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        private const int BoneIconSize = 128;
        private static Sprite _boneIcon;

        /// <summary>
        /// 뼈 재화 아이콘 (11/23): 어두운 둥근 바탕(가는 청동 테두리) 위에 크게 놓인 상아색 뼈 하나.
        /// 바닥에 떨어지는 뼈와 같은 색감으로 맞췄다. 처음 쓸 때 한 번 그린다. 글자 "뼈" 대신 숫자 옆에 붙인다. 정사각형.
        /// </summary>
        public static Sprite BoneIcon
        {
            get
            {
                if (_boneIcon != null)
                {
                    return _boneIcon;
                }

                const int n = BoneIconSize;
                var texture = new Texture2D(n, n, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                var pixels = new Color32[n * n];
                var ink = new Color(0.07f, 0.05f, 0.05f);
                var rimLight = new Color(0.78f, 0.62f, 0.36f);
                var rimDark = new Color(0.42f, 0.3f, 0.16f);
                var baseLight = new Color(0.24f, 0.2f, 0.22f);
                var baseDark = new Color(0.1f, 0.08f, 0.09f);
                var ivory = new Color(1f, 0.96f, 0.86f);
                var ivoryShade = new Color(0.78f, 0.68f, 0.5f);
                var light = new Vector2(-0.6f, 0.8f);   // 빛이 오는 쪽 (왼쪽 위)
                const float radius = 0.45f;
                const float rimWidth = 0.035f;
                float outline = 0.03f;
                float aa = 1.5f / n;
                float cos = Mathf.Cos(35f * Mathf.Deg2Rad);
                float sin = Mathf.Sin(35f * Mathf.Deg2Rad);
                var shadowOffset = new Vector2(0.02f, -0.03f);
                for (int y = 0; y < n; y++)
                {
                    for (int x = 0; x < n; x++)
                    {
                        // 가운데가 0인 좌표
                        var p = new Vector2((x + 0.5f) / n - 0.5f, (y + 0.5f) / n - 0.5f);
                        float badge = p.magnitude - radius;
                        if (badge > outline + aa)
                        {
                            pixels[y * n + x] = Color.clear;
                            continue;
                        }

                        float lit = Vector2.Dot(p.normalized, light) * 0.5f + 0.5f;   // 0~1, 빛 쪽이 1
                        Color color;
                        if (badge > 0f)
                        {
                            color = ink;
                        }
                        else if (badge > -rimWidth)
                        {
                            color = Color.Lerp(rimDark, rimLight, lit);
                        }
                        else
                        {
                            float t = Vector2.Dot(p / radius, light) * 0.5f + 0.5f;
                            color = Color.Lerp(baseDark, baseLight, t);

                            // 뼈 그림자 → 뼈 (35도 기울임)
                            if (BoneShape(p - shadowOffset, cos, sin, out _) < outline)
                            {
                                color = Color.Lerp(color, ink, 0.6f);
                            }

                            float bone = BoneShape(p, cos, sin, out Vector2 q);
                            if (bone < 0f)
                            {
                                // 위쪽이 밝고, 몸통 위에 가는 하이라이트
                                color = Color.Lerp(ivoryShade, ivory, Mathf.Clamp01(0.45f + q.y * 7f));
                                if (Mathf.Abs(q.y - 0.025f) < 0.012f && Mathf.Abs(q.x) < 0.15f)
                                {
                                    color = Color.Lerp(color, Color.white, 0.6f);
                                }
                            }
                            else if (bone < outline)
                            {
                                color = ink;
                            }
                        }

                        color.a = Mathf.Clamp01((outline + aa - badge) / aa);
                        pixels[y * n + x] = color;
                    }
                }

                texture.SetPixels32(pixels);
                texture.Apply();
                _boneIcon = Sprite.Create(texture, new Rect(0f, 0f, n, n), new Vector2(0.5f, 0.5f));
                _boneIcon.hideFlags = HideFlags.HideAndDontSave;
                return _boneIcon;
            }
        }

        // 뼈 모양까지의 거리: 몸통 캡슐 + 양 끝 혹 2개씩. q는 뼈 방향으로 돌린 좌표
        private static float BoneShape(Vector2 p, float cos, float sin, out Vector2 q)
        {
            q = new Vector2(p.x * cos + p.y * sin, -p.x * sin + p.y * cos);
            float shaft = Capsule(q, 0.19f, 0.058f);
            var end = new Vector2(Mathf.Abs(q.x), Mathf.Abs(q.y));
            float knob = new Vector2(end.x - 0.2f, end.y - 0.064f).magnitude - 0.078f;
            return Mathf.Min(shaft, knob);
        }

        // 가로 캡슐까지의 거리 (반길이 half, 굵기 반지름 r)
        private static float Capsule(Vector2 p, float half, float r) => new Vector2(Mathf.Max(Mathf.Abs(p.x) - half, 0f), p.y).magnitude - r;

        /// <summary>뼈 재화 아이콘 이미지 (정사각형 size).</summary>
        public static Image CreateBoneIcon(Transform parent, float size)
        {
            Image icon = CreateImage("BoneIcon", parent, BoneIcon, Color.white);
            icon.preserveAspect = true;
            icon.rectTransform.sizeDelta = new Vector2(size, size);
            return icon;
        }

        private const int SoftGlowSize = 128;
        private static Sprite _softGlow;

        /// <summary>가운데가 밝고 가장자리로 부드럽게 사라지는 둥근 빛 (뒤 빛·불티용). 처음 쓸 때 한 번 만든다.</summary>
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

        public static Text CreateText(string name, Transform parent, string content, int size, Color color, FontStyle style = FontStyle.Normal)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            Text text = go.GetComponent<Text>();
            text.font = Font;
            text.text = content;
            text.fontSize = size;
            text.fontStyle = style;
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

        /// <summary>제목 아래 가는 강조색 줄.</summary>
        public static Image CreateDivider(Transform parent, float width, float alpha = 0.45f)
        {
            Color accent = Theme.Accent;
            Image divider = CreateImage("Divider", parent, null, new Color(accent.r, accent.g, accent.b, alpha));
            divider.rectTransform.sizeDelta = new Vector2(width, 2f);
            return divider;
        }

        /// <summary>화면 위(top) 또는 아래를 가로로 덮는 어두운 띠. 3D 화면 위 글자를 읽기 쉽게 한다.</summary>
        public static Image CreateShadeBand(string name, Transform parent, bool top, float height)
        {
            Image band = CreateImage(name, parent, null, Theme.Shade);
            RectTransform rect = band.rectTransform;
            float y = top ? 1f : 0f;
            rect.anchorMin = new Vector2(0f, y);
            rect.anchorMax = new Vector2(1f, y);
            rect.pivot = new Vector2(0.5f, y);
            rect.sizeDelta = new Vector2(0f, height);
            rect.anchoredPosition = Vector2.zero;
            return band;
        }

        private const float StoneInset = 14f;   // 돌 테두리 안쪽으로 돌결 판이 들어가는 정도
        private const float SlotInset = 5f;     // 칸 테두리 안쪽 어두운 바탕

        /// <summary>
        /// 인게임 HUD와 같은 돌 판: 스킬바의 돌결 판 위에 미니맵과 같은 돌 테두리를 얹는다. 반환값은 판(바깥) 이미지이고,
        /// 그 아래에 붙인 내용은 테두리 위에 그려진다. 테마에 HUD 돌 그림이 없으면 예전 테두리 + 어두운 판으로 만든다.
        /// </summary>
        public static Image CreateFramedPanel(string name, Transform parent, Vector2 position, Vector2 size)
        {
            UIThemeData theme = Theme;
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
            Image frame = CreateImage(name, parent, theme.SlotFrame != null ? theme.SlotFrame : theme.Frame, theme.StoneTint);
            Place(frame.rectTransform, new Vector2(0.5f, 0.5f), position, size);
            Image fill = CreateImage("Fill", frame.rectTransform, null, theme.SlotFill);
            Stretch(fill.rectTransform, SlotInset);
            return frame;
        }

        /// <summary>스킬 칸 테두리 버튼. 마우스를 올리면 테두리가 체력 구슬의 붉은색이 되고 살짝 커진다.</summary>
        public static Button CreateButton(string label, Transform parent, Vector2 position, UnityAction onClick)
        {
            UIThemeData theme = Theme;
            Image frame = CreateSlot("Button_" + label, parent, position, theme.ButtonSize2);
            frame.raycastTarget = true;
            Button button = frame.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(onClick);
            frame.gameObject.AddComponent<UIHoverFrame>().Setup(frame, theme.StoneTint, theme.HudRed, theme.HoverScale);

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
