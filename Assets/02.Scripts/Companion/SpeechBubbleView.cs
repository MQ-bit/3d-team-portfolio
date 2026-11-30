using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 머리 위 말풍선 UI (JU31-2). 씬에 하나 둔다.
    /// 공통 이벤트 GameEvents.Spoke를 구독해 SpeechBubbles 목록에 넣고, 목록을 화면 덮개 캔버스에 그린다.
    /// 11/26: 임시 흰 상자(IMGUI)를 HUD와 같은 어두운 판 + 청동 테두리 말풍선으로 바꿨다. 아래로 꼬리가 달려 말한 사람을 가리키고,
    /// 뜰 때 살짝 튀어나오며 사라질 때 흐려진다. 테두리는 말 종류 색(핑 색·직업색 등), 기본은 청동 그대로.
    /// 말하는 대상에 모양(SpeechBubbles.SpeakerStyle)이 있으면 초상화를 왼쪽에 넣고, 화면 밖이면 그쪽 가장자리에 붙인 뒤
    /// 꼬리 대신 화살표로 방향을 가리킨다 (감옥에 갇힌 동료가 구출을 부를 때).
    /// 겹치면 위로 쌓는다(플레이어 말이 제자리, 그다음 먼저 뜬 순서). 크기는 1920×1080 기준이다.
    /// </summary>
    [DefaultExecutionOrder(150)]   // 카메라 뒤로 빼기(PartyCameraPullback, 100)가 LateUpdate에서 위치를 옮긴 뒤에 화면 좌표를 구한다
    public class SpeechBubbleView : MonoBehaviour
    {
        // 연출 값 (1920×1080 기준 픽셀, 초)
        private const int CanvasSortingOrder = 3;          // 구출 안내(4)·상호작용 안내(5) 아래, HUD(10) 아래
        private static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);
        private const int FontSize = 24;
        private const int SmallFontSize = 19;
        private const float PaddingX = 20f;
        private const float PaddingY = 11f;
        private const float PortraitSize = 46f;
        private const float PortraitGap = 10f;
        private const float TailWidth = 22f;
        private const float TailHeight = 14f;
        private const float ArrowSize = 26f;
        private const float EdgeMargin = 24f;
        private const float BubbleGap = 6f;
        private const float PopSeconds = 0.18f;
        private const float PopOvershoot = 1.08f;
        private const float FadeSeconds = 0.25f;
        private const float SliceScale = 2.2f;
        private const float StoneFrameMultiplier = 26f;   // 돌 액자(9-slice 96) 두께 약 3.7 UI
        private Sprite _stoneFrame;
        private static readonly Color Ivory = new Color(0.96f, 0.92f, 0.82f);
        private static readonly Color Muted = new Color(0.72f, 0.7f, 0.66f);
        private static readonly Color PanelColor = new Color(1f, 1f, 1f, 0.94f);
        private static readonly Color PanelFallbackColor = new Color(0.09f, 0.08f, 0.08f, 0.94f);

        [SerializeField] private float _headHeight = 2.4f;
        [Tooltip("말풍선 바탕 (HUD_Panel_Dark, 9칸 자르기). 비우면 UI 테마의 판")]
        [SerializeField] private Sprite _panel;
        [Tooltip("말풍선 테두리 (HUD_Frame_Box, 9칸 자르기). 비우면 UI 테마의 테두리")]
        [SerializeField] private Sprite _frame;
        [Tooltip("초상화 뒤 둥근 바탕 (HUD_Circle). 비우면 UI 테마의 원")]
        [SerializeField] private Sprite _circle;

        private readonly List<Widget> _pool = new List<Widget>();
        private readonly List<Placed> _layout = new List<Placed>();
        private PingType? _lastPingType;
        private int _lastPingFrame = -1;
        private Canvas _canvas;
        private Sprite _tail;

        private sealed class Widget
        {
            public RectTransform Root;
            public CanvasGroup Group;
            public Image Frame;
            public Image Tail;
            public Image TailRim;
            public Image Arrow;
            public RectTransform PortraitRoot;
            public Image Portrait;
            public Text Label;
        }

        private struct Placed
        {
            public SpeechBubbles.Bubble Bubble;
            public Vector2 Size;     // 픽셀
            public Vector2 Head;     // 머리 위 (픽셀, 아래가 0)
            public Rect Rect;        // 말풍선 판 (픽셀, 아래가 0)
            public bool Pinned;
            public Vector2 PinDirection;
        }

        private void Awake()
        {
            _panel = _panel != null ? _panel : UIKit.Theme.Panel;
            // 하단 HUD 스킬 칸과 같은 돌 액자를 얇게 두른다 (그림이 없으면 연결된 틀이나 테마 틀)
            _stoneFrame = Resources.Load<Sprite>("HUD_PlateFrame");
            _frame = _stoneFrame != null ? _stoneFrame : _frame != null ? _frame : UIKit.Theme.Frame;
            _circle = _circle != null ? _circle : UIKit.Theme.Circle;
            _tail = MakeTail();
            _canvas = UIKit.CreateCanvas("SpeechBubbleCanvas", transform, CanvasSortingOrder, out CanvasGroup group);
            group.interactable = false;
            group.blocksRaycasts = false;
            CanvasScaler scaler = _canvas.GetComponent<CanvasScaler>();
            if (scaler != null)
            {
                scaler.referenceResolution = ReferenceResolution;
            }
        }

        private void OnEnable()
        {
            GameEvents.Spoke += OnSpoke;
            GameEvents.PingIssued += OnPingIssued;
        }

        private void OnDisable()
        {
            GameEvents.Spoke -= OnSpoke;
            GameEvents.PingIssued -= OnPingIssued;
        }

        // 핑 시스템은 핑을 올린 직후(같은 프레임) 플레이어 말을 올린다. 그 말을 핑 색으로 칠하려고 마지막 핑 종류를 기억한다
        private void OnPingIssued(PingInfo ping)
        {
            _lastPingType = ping.Type;
            _lastPingFrame = Time.frameCount;
        }

        private void OnSpoke(GameObject speaker, SpeechKind kind, string text)
        {
            if (speaker == null)
                return;

            // 같은 프레임에 핑이 올라왔을 때만 핑 색. 숫자 키 지시(JU30)처럼 핑 없는 플레이어 말은 기본색
            Color tint = kind == SpeechKind.Player && _lastPingType.HasValue && _lastPingFrame == Time.frameCount
                ? PingNames.ColorOf(_lastPingType.Value)
                : SpeechBubbles.DefaultTint(kind);
            SpeechBubbles.Show(speaker.transform, text, kind, tint);
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam == null || _canvas == null)
            {
                HideFrom(0);
                return;
            }

            float scale = _canvas.scaleFactor;
            float now = Time.unscaledTime;
            IReadOnlyList<SpeechBubbles.Bubble> bubbles = SpeechBubbles.Bubbles;
            while (_pool.Count < bubbles.Count)
            {
                _pool.Add(CreateWidget());
            }

            // 1) 크기와 원래 자리(머리 위, 화면 밖이면 가장자리)
            _layout.Clear();
            for (int i = 0; i < bubbles.Count; i++)
            {
                SpeechBubbles.Bubble bubble = bubbles[i];
                if ((bubble.Anchor == null && !bubble.Ended) || now < bubble.ShowAt)
                    continue;

                Widget widget = _pool[_layout.Count];
                Vector2 size = Fill(widget, bubble) * scale;
                Vector3 screen = cam.WorldToScreenPoint(bubble.Position + Vector3.up * _headHeight);
                var placed = new Placed { Bubble = bubble, Size = size, Head = screen };
                if (!PlaceOnScreen(ref placed, screen, scale))
                    continue;

                _layout.Add(placed);
            }

            // 2) 겹치면 위로 쌓는다. 플레이어 말풍선이 제자리, 그다음 먼저 뜬 순서
            _layout.Sort((a, b) =>
            {
                int player = (b.Bubble.Kind == SpeechKind.Player).CompareTo(a.Bubble.Kind == SpeechKind.Player);
                return player != 0 ? player : a.Bubble.ShowAt.CompareTo(b.Bubble.ShowAt);
            });

            for (int i = 0; i < _layout.Count; i++)
            {
                Placed current = _layout[i];
                for (int guard = 0; guard < 8; guard++)
                {
                    bool overlapped = false;
                    for (int j = 0; j < i; j++)
                    {
                        Rect other = _layout[j].Rect;
                        if (!current.Rect.Overlaps(other))
                            continue;

                        current.Rect.y = other.yMax + BubbleGap * scale;
                        overlapped = true;
                    }

                    if (!overlapped)
                        break;
                }

                // 화면 끝에 걸치면 안쪽으로 밀어 넣는다 (꼬리는 그대로 머리 쪽을 가리킨다)
                float margin = EdgeMargin * scale;
                current.Rect.x = Mathf.Clamp(current.Rect.x, margin, Mathf.Max(margin, Screen.width - margin - current.Rect.width));
                current.Rect.y = Mathf.Clamp(current.Rect.y, margin, Mathf.Max(margin, Screen.height - margin - current.Rect.height));
                _layout[i] = current;
            }

            // 3) 그리기. 크기를 다시 채운 위젯 순서가 정렬로 바뀌었으니 말풍선마다 다시 채운다
            for (int i = 0; i < _layout.Count; i++)
            {
                Draw(_pool[i], _layout[i], scale, now);
            }

            HideFrom(_layout.Count);
        }

        // 화면 안이면 머리 위(꼬리 아래 끝이 머리), 가장자리에 붙일 말풍선이 화면 밖이면 가장자리. 그릴 수 없으면 false
        private bool PlaceOnScreen(ref Placed placed, Vector3 screen, float scale)
        {
            float tail = TailHeight * scale;
            bool behind = screen.z < 0f;
            var rect = new Rect(screen.x - placed.Size.x * 0.5f, screen.y + tail, placed.Size.x, placed.Size.y);
            var screenRect = new Rect(0f, 0f, Screen.width, Screen.height);
            bool visible = !behind && screenRect.Contains(new Vector2(screen.x, screen.y));
            if (visible || !placed.Bubble.PinToEdge)
            {
                placed.Rect = rect;
                return !behind;
            }

            // 카메라 뒤는 투영이 뒤집히므로 화면 가운데를 기준으로 되돌린다
            if (behind)
            {
                screen.x = Screen.width - screen.x;
                screen.y = Screen.height - screen.y;
            }

            float margin = (EdgeMargin + ArrowSize) * scale;
            var center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            var half = new Vector2(
                Mathf.Max(1f, center.x - margin - placed.Size.x * 0.5f),
                Mathf.Max(1f, center.y - margin - placed.Size.y * 0.5f));
            Vector2 offset = (Vector2)screen - center;
            if (offset.sqrMagnitude < 1f)
                offset = Vector2.down;

            float k = Mathf.Min(half.x / Mathf.Max(Mathf.Abs(offset.x), 0.001f), half.y / Mathf.Max(Mathf.Abs(offset.y), 0.001f));
            Vector2 middle = center + offset * Mathf.Min(1f, k);
            placed.Rect = new Rect(middle.x - placed.Size.x * 0.5f, middle.y - placed.Size.y * 0.5f, placed.Size.x, placed.Size.y);
            placed.Pinned = true;
            placed.PinDirection = offset.normalized;
            return true;
        }

        // 글자·초상화를 채우고 말풍선 판 크기(캔버스 단위)를 돌려준다
        private Vector2 Fill(Widget widget, SpeechBubbles.Bubble bubble)
        {
            bool small = bubble.Kind == SpeechKind.Done;
            widget.Label.fontSize = small ? SmallFontSize : FontSize;
            widget.Label.text = bubble.Text;
            bool muted = bubble.Kind == SpeechKind.Unable || bubble.Kind == SpeechKind.Question;
            widget.Label.color = muted ? Muted : Ivory;

            bool hasPortrait = bubble.Portrait != null;
            widget.PortraitRoot.gameObject.SetActive(hasPortrait);
            if (hasPortrait)
                widget.Portrait.sprite = bubble.Portrait;

            float textWidth = Mathf.Ceil(widget.Label.preferredWidth);
            float textHeight = Mathf.Ceil(widget.Label.preferredHeight);
            float left = hasPortrait ? PortraitSize + PortraitGap : 0f;
            float height = Mathf.Max(textHeight, hasPortrait ? PortraitSize : 0f) + PaddingY * 2f;
            var size = new Vector2(textWidth + left + PaddingX * 2f, height);

            widget.Root.sizeDelta = size;
            RectTransform label = widget.Label.rectTransform;
            label.anchoredPosition = new Vector2(left * 0.5f, 0f);
            label.sizeDelta = new Vector2(textWidth + 2f, textHeight);
            widget.PortraitRoot.anchoredPosition = new Vector2(-size.x * 0.5f + PaddingX + PortraitSize * 0.5f, 0f);
            return size;
        }

        private void Draw(Widget widget, Placed placed, float scale, float now)
        {
            // Fill은 정렬 전 순서로 했으니 이 위젯에 이 말풍선을 다시 채운다
            Fill(widget, placed.Bubble);
            if (!widget.Root.gameObject.activeSelf)
                widget.Root.gameObject.SetActive(true);

            widget.Root.position = placed.Rect.center;
            Color rim = RimColor(placed.Bubble.Tint);
            widget.Frame.color = rim;
            widget.TailRim.color = rim;
            widget.Arrow.color = rim;

            // 꼬리: 판 아래 가운데에서 머리 쪽으로. 위로 밀려난 말풍선은 꼬리를 머리 x에 맞춘다 (판 안쪽까지만)
            // 화면 위 끝에 밀려 머리보다 아래로 내려온 말풍선은 꼬리가 엉뚱한 곳을 가리키니 뺀다
            bool tail = !placed.Pinned && placed.Head.y <= placed.Rect.y + 1f;
            widget.Tail.gameObject.SetActive(tail);
            widget.TailRim.gameObject.SetActive(tail);
            widget.Arrow.gameObject.SetActive(placed.Pinned);
            Vector2 sizeUnits = placed.Size / scale;
            if (tail)
            {
                float limit = sizeUnits.x * 0.5f - TailWidth;
                float x = Mathf.Clamp((placed.Head.x - placed.Rect.center.x) / scale, -limit, limit);
                var position = new Vector2(x, -sizeUnits.y * 0.5f - TailHeight * 0.5f + 2f);
                widget.Tail.rectTransform.anchoredPosition = position + Vector2.up * 2f;
                widget.TailRim.rectTransform.anchoredPosition = position;
            }
            else
            {
                Vector2 dir = placed.PinDirection;
                float reach = Mathf.Min(
                    Mathf.Abs(dir.x) > 0.001f ? sizeUnits.x * 0.5f / Mathf.Abs(dir.x) : float.MaxValue,
                    Mathf.Abs(dir.y) > 0.001f ? sizeUnits.y * 0.5f / Mathf.Abs(dir.y) : float.MaxValue);
                widget.Arrow.rectTransform.anchoredPosition = dir * (reach + ArrowSize * 0.5f);
                widget.Arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg + 90f);
            }

            // 뜰 때 튀어나오고, 끝날 때 흐려진다
            float age = now - placed.Bubble.ShowAt;
            float pop = age < PopSeconds ? EasePop(age / PopSeconds) : 1f;
            widget.Root.localScale = Vector3.one * pop;
            float left = placed.Bubble.HideAt - now;
            widget.Group.alpha = Mathf.Clamp01(left / FadeSeconds) * Mathf.Clamp01(age / (PopSeconds * 0.5f));
        }

        // 0 → 넘침 → 1
        private static float EasePop(float t)
        {
            t = Mathf.Clamp01(t);
            return t < 0.7f ? Mathf.Lerp(0.6f, PopOvershoot, t / 0.7f) : Mathf.Lerp(PopOvershoot, 1f, (t - 0.7f) / 0.3f);
        }

        // 기본(흰색) 말은 청동 테두리 그대로, 색이 있는 말은 그 색으로 물들인다
        private static Color RimColor(Color tint)
        {
            bool plain = tint.r > 0.95f && tint.g > 0.95f && tint.b > 0.95f;
            return plain ? Color.white : Color.Lerp(Color.white, new Color(tint.r, tint.g, tint.b, 1f), 0.85f);
        }

        private void HideFrom(int index)
        {
            for (int i = index; i < _pool.Count; i++)
            {
                if (_pool[i].Root.gameObject.activeSelf)
                    _pool[i].Root.gameObject.SetActive(false);
            }
        }

        private Widget CreateWidget()
        {
            var widget = new Widget();
            var root = new GameObject("Bubble", typeof(RectTransform), typeof(CanvasGroup));
            widget.Root = (RectTransform)root.transform;
            widget.Root.SetParent(_canvas.transform, false);
            widget.Group = root.GetComponent<CanvasGroup>();
            widget.Group.blocksRaycasts = false;

            // 꼬리는 판 뒤에 그려 이음매가 판에 덮이게 한다: 테두리색 꼬리 → 어두운 꼬리(조금 위) → 판 → 테두리
            widget.TailRim = CreateImage("TailRim", widget.Root, _tail, Color.white, new Vector2(TailWidth + 6f, TailHeight + 4f), false);
            widget.Tail = CreateImage("Tail", widget.Root, _tail, new Color(0.09f, 0.08f, 0.08f, 0.96f), new Vector2(TailWidth, TailHeight), false);
            // 판 그림이 없으면(테마를 아직 못 읽은 씬) 흰 사각형이 되지 않게 꼬리와 같은 어두운 색으로 칠한다
            Image back = CreateImage("Panel", widget.Root, _panel, _panel != null ? PanelColor : PanelFallbackColor, Vector2.zero, true);
            UIKit.Stretch(back.rectTransform);
            widget.Frame = CreateImage("Frame", widget.Root, _frame, Color.white, Vector2.zero, true);
            if (_frame == _stoneFrame && _stoneFrame != null)
            {
                widget.Frame.fillCenter = false;
                widget.Frame.pixelsPerUnitMultiplier = StoneFrameMultiplier;
            }
            UIKit.Stretch(widget.Frame.rectTransform, -2f);
            widget.Arrow = CreateImage("Arrow", widget.Root, _tail, Color.white, new Vector2(ArrowSize, ArrowSize * 0.7f), false);

            Image ring = CreateImage("Portrait", widget.Root, _circle, new Color(0.05f, 0.04f, 0.04f, 1f), new Vector2(PortraitSize, PortraitSize), false);
            widget.PortraitRoot = ring.rectTransform;
            widget.Portrait = CreateImage("Face", widget.PortraitRoot, null, Color.white, new Vector2(PortraitSize - 6f, PortraitSize - 6f), false);
            widget.Portrait.preserveAspect = true;

            widget.Label = UIKit.CreateText("Text", widget.Root, string.Empty, FontSize, Ivory, FontStyle.Bold);
            widget.Label.alignment = TextAnchor.MiddleCenter;
            widget.Label.horizontalOverflow = HorizontalWrapMode.Overflow;
            widget.Label.verticalOverflow = VerticalWrapMode.Overflow;
            Shadow shadow = widget.Label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
            root.SetActive(false);
            return widget;
        }

        private static Image CreateImage(string objectName, Transform parent, Sprite sprite, Color color, Vector2 size, bool sliced)
        {
            Image image = UIKit.CreateImage(objectName, parent, sprite, color);
            image.raycastTarget = false;
            if (sliced && sprite != null)
            {
                image.type = Image.Type.Sliced;
                // 테두리 그림(96px, 자르는 폭 30px)이 한 줄 말풍선 높이에 비해 굵어서 절반 굵기로 그린다
                image.pixelsPerUnitMultiplier = SliceScale;
            }

            image.rectTransform.sizeDelta = size;
            return image;
        }

        // 아래를 가리키는 꼬리 (흰 삼각형, 색은 Image 색으로)
        private static Sprite MakeTail()
        {
            const int width = 32;
            const int height = 24;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "SpeechBubbleTail",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                // 위(y = height - 1)가 넓고 아래(y = 0)가 뾰족하다
                float halfWidth = (y + 0.5f) / height * width * 0.5f;
                for (int x = 0; x < width; x++)
                {
                    float d = halfWidth - Mathf.Abs(x + 0.5f - width * 0.5f);
                    byte a = (byte)(Mathf.Clamp01(d) * 255f);
                    pixels[y * width + x] = new Color32(255, 255, 255, a);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f));
        }
    }
}
