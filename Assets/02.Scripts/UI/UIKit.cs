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

        public static Font Font => _font != null ? _font : _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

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

        /// <summary>돌 테두리 + 어두운 판. 반환값은 테두리(바깥) 이미지.</summary>
        public static Image CreateFramedPanel(string name, Transform parent, Vector2 position, Vector2 size)
        {
            UIThemeData theme = Theme;
            Image frame = CreateImage(name, parent, theme.Frame, theme.Frame != null ? theme.FrameNormal : theme.Background);
            Place(frame.rectTransform, new Vector2(0.5f, 0.5f), position, size);
            Image panel = CreateImage("Panel", frame.rectTransform, theme.Panel, theme.Panel != null ? Color.white : theme.Background);
            Stretch(panel.rectTransform, 8f);
            return frame;
        }

        /// <summary>직업 카드와 같은 돌 테두리 버튼. 마우스를 올리면 테두리가 강조색이 되고 살짝 커진다.</summary>
        public static Button CreateButton(string label, Transform parent, Vector2 position, UnityAction onClick)
        {
            UIThemeData theme = Theme;
            Image frame = CreateFramedPanel("Button_" + label, parent, position, theme.ButtonSize2);
            frame.raycastTarget = true;
            Button button = frame.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(onClick);
            frame.gameObject.AddComponent<UIHoverFrame>().Setup(frame, theme.FrameNormal, theme.Accent, theme.HoverScale);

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
