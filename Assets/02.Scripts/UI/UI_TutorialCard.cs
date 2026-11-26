using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 상황 안내 카드 하나와 대상 테두리를 그린다 (UI_Tutorial이 만들고 움직인다).
/// 모양은 다른 화면과 맞춘다: 판은 공통 테마(UIKit.CreateFramedPanel)의 돌 테두리 + 어두운 판, 제목은 강조색,
/// 키는 상호작용 안내([F])와 같은 키캡 그림(UI_InteractionPrompt.DrawKeyCap)이다.
/// 게임을 멈추는 일은 UI_Tutorial이 한다. 카드가 떠 있는 동안은 화면 전체의 클릭을 받아 아래 HUD로 넘기지 않는다 (좌클릭은 넘기기).
/// 표시물은 모두 코드로 만든다. 아래 값은 모두 연출 값이다.
/// </summary>
public sealed class UI_TutorialCard
{
    private const int SortingOrder = 90;   // HUD(10)·특성 팝업(60)·캐릭터 책(70) 위, 결과 화면(100) 아래
    private const float CardWidth = 540f;      // 최대 너비. 이보다 긴 본문은 줄바꿈한다
    private const float MinCardWidth = 300f;
    private const float Padding = 26f;
    private const int TagSize = 17;
    private const float SpeakerSize = 30f;
    private const int TitleSize = 28;
    private const int BodySize = 21;
    private const int KeySize = 21;
    private const float KeyHeight = 42f;
    private const float KeyMinWidth = 46f;
    private const float KeyGap = 10f;
    private const int FooterSize = 16;
    private const float FooterHeight = 22f;
    private const float FadeSeconds = 0.25f;
    private const float SlideDistance = 36f;
    private const float FollowSharpness = 14f;
    private const float PulseSpeed = 4.5f;
    private const float KeyPressInterval = 0.5f;
    private const float HolePadding = 10f;
    private const float PopupGap = 22f;
    private const float ScreenMargin = 24f;
    private const float RingThickness = 3f;
    private const float RingRadius = 14f;
    private const int RingSpriteSize = 48;
    // 대상이 없을 때 카드 자리: 화면 오른쪽 가운데보다 조금 위 (전투가 벌어지는 가운데를 가리지 않게)
    private static readonly Vector2 FreeAnchor = new(1f, 0.5f);
    private static readonly Vector2 FreeOffset = new(-ScreenMargin, 90f);

    private static Sprite _ringSprite;
    private static Sprite _keySprite;

    private struct KeyCap
    {
        public RectTransform Rect;
        public Image Image;
    }

    private readonly RectTransform _root;
    private readonly CanvasGroup _group;
    private readonly RectTransform _card;
    private readonly Text _tag;
    private readonly Image _speaker;
    private readonly Image _speakerCore;
    private readonly Text _title;
    private readonly Text _body;
    private readonly RectTransform _keyRow;
    private readonly Text _footer;
    private readonly RectTransform _highlight;
    private readonly Image _ring;
    private readonly Image _glow;
    private readonly List<KeyCap> _keys = new List<KeyCap>();
    private readonly Font _font;
    private readonly UIThemeData _theme;

    private float _openTime;
    private float _closeTime = -1f;
    private bool _hasPosition;
    private Vector2 _position;
    private bool _completed;
    private Color _speakerColor = Color.white;

    public bool IsClosed => _closeTime >= 0f && Time.unscaledTime - _closeTime >= FadeSeconds;

    public UI_TutorialCard(Canvas rootCanvas, Font font, UIThemeData theme)
    {
        _font = font != null ? font : UIKit.Font;
        _theme = theme != null ? theme : UIKit.Theme;
        CreateSprites();

        var rootObject = new GameObject("TutorialHint", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        _root = rootObject.GetComponent<RectTransform>();
        _root.SetParent(rootCanvas.transform, false);
        UIKit.Stretch(_root);
        Canvas canvas = rootObject.GetComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = SortingOrder;
        _group = rootObject.GetComponent<CanvasGroup>();
        _group.blocksRaycasts = false;
        _group.interactable = false;
        _group.alpha = 0f;

        // 안내가 떠 있는 동안 화면 전체의 클릭을 받아 아래 HUD(특성 칸 등)로 넘기지 않는다 (투명)
        Image blocker = UIKit.CreateImage("ClickBlocker", _root, null, Color.clear);
        blocker.raycastTarget = true;
        UIKit.Stretch(blocker.rectTransform);

        // 대상 테두리: 뒤에 번지는 빛 + 둥근 고리
        _highlight = new GameObject("Highlight", typeof(RectTransform)).GetComponent<RectTransform>();
        _highlight.SetParent(_root, false);
        Center(_highlight);
        _glow = UIKit.CreateImage("Glow", _highlight, UIKit.SoftGlow, _theme.Accent);
        UIKit.Stretch(_glow.rectTransform, -36f);
        _ring = UIKit.CreateImage("Ring", _highlight, _ringSprite, _theme.Accent);
        _ring.type = Image.Type.Sliced;
        UIKit.Stretch(_ring.rectTransform);

        // 카드: 공통 돌 테두리 판
        Image frame = UIKit.CreateFramedPanel("Card", _root, Vector2.zero, new Vector2(CardWidth, 200f));
        _card = frame.rectTransform;
        Center(_card);

        _tag = Label("Tag", TagSize, FontStyle.Bold, _theme.SubText);
        // 말하는 이 표시: 길잡이 빛과 같은 색의 작은 빛 구슬 (번지는 빛 + 하얀 심)
        _speaker = UIKit.CreateImage("Speaker", _card, UIKit.SoftGlow, Color.white);
        _speakerCore = UIKit.CreateImage("Core", _speaker.rectTransform, UIKit.SoftGlow, Color.white);
        UIKit.Stretch(_speakerCore.rectTransform, SpeakerSize * 0.3f);
        _title = Label("Title", TitleSize, FontStyle.Bold, _theme.Accent);
        _title.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.7f);
        _body = Label("Body", BodySize, FontStyle.Normal, _theme.Text);
        _body.horizontalOverflow = HorizontalWrapMode.Wrap;
        _body.lineSpacing = 1.15f;

        _keyRow = new GameObject("Keys", typeof(RectTransform)).GetComponent<RectTransform>();
        _keyRow.SetParent(_card, false);

        // 넘기는 법: 카드 오른쪽 아래
        _footer = Label("Footer", FooterSize, FontStyle.Bold, _theme.SubText);
        _footer.alignment = TextAnchor.LowerRight;
        _footer.text = "좌클릭  ▶";
    }

    public void Destroy()
    {
        if (_root != null)
        {
            Object.Destroy(_root.gameObject);
        }
    }

    /// <summary>
    /// 새 안내를 띄운다 (앞 안내가 있으면 내용만 바꿔 다시 나타난다).
    /// speaker: 길잡이가 말하는 안내면 그 빛 색. 없으면(길잡이가 없는 씬) null.
    /// </summary>
    public void Show(string tag, string title, string body, string[] keys, Color? speaker)
    {
        _openTime = Time.unscaledTime;
        _closeTime = -1f;
        _completed = false;
        _hasPosition = false;

        _speaker.gameObject.SetActive(speaker.HasValue);
        _speakerColor = speaker ?? Color.white;
        _tag.text = speaker.HasValue ? "길잡이  ·  " + tag : tag;
        _title.text = title;
        _body.text = body;
        BuildKeys(keys);

        // 카드 너비는 내용에 맞춘다 (짧은 안내는 작게, 긴 안내는 MaxCardWidth에서 줄바꿈)
        _body.horizontalOverflow = HorizontalWrapMode.Overflow;
        float keysWidth = 0f;
        foreach (KeyCap key in _keys)
        {
            keysWidth += key.Rect.sizeDelta.x + KeyGap;
        }

        float tagWidth = _tag.preferredWidth + (speaker.HasValue ? SpeakerSize : 0f);
        float natural = Mathf.Max(_title.preferredWidth, string.IsNullOrEmpty(body) ? 0f : _body.preferredWidth, keysWidth, tagWidth);
        float cardWidth = Mathf.Clamp(natural + Padding * 2f + 8f, MinCardWidth, CardWidth);
        float contentWidth = cardWidth - Padding * 2f;
        _body.horizontalOverflow = HorizontalWrapMode.Wrap;
        _body.rectTransform.sizeDelta = new Vector2(contentWidth, 10f);
        float bodyHeight = string.IsNullOrEmpty(body) ? 0f : _body.preferredHeight;

        float y = -Padding + 4f;
        float tagX = Padding;
        if (speaker.HasValue)
        {
            Place(_speaker.rectTransform, Padding - 6f, y + 4f, SpeakerSize, SpeakerSize);
            tagX += SpeakerSize - 2f;
        }

        Place(_tag.rectTransform, tagX, y, contentWidth - (tagX - Padding), 22f);
        y -= 24f;
        Place(_title.rectTransform, Padding, y, contentWidth, 36f);
        y -= 44f;
        Place(_body.rectTransform, Padding, y, contentWidth, bodyHeight);
        y -= bodyHeight;
        _keyRow.gameObject.SetActive(_keys.Count > 0);
        if (_keys.Count > 0)
        {
            y -= 16f;
            Place(_keyRow, Padding, y, contentWidth, KeyHeight + 4f);
            y -= KeyHeight + 4f;
        }

        y -= 8f;
        Place(_footer.rectTransform, Padding, y, contentWidth, FooterHeight);
        y -= FooterHeight;

        float height = -y + Padding - 8f;
        _card.sizeDelta = new Vector2(cardWidth, height);
        _group.blocksRaycasts = true;
    }

    /// <summary>할 일을 해서 닫는다: 테두리가 한 번 밝게 번쩍이고 사라진다.</summary>
    public void Complete()
    {
        _completed = true;
        Close();
    }

    public void Close()
    {
        _group.blocksRaycasts = false;
        if (_closeTime < 0f)
        {
            _closeTime = Time.unscaledTime;
        }
    }

    /// <summary>
    /// 매 프레임 (실제 시간, 게임이 멈춰 있어도 돈다). hasTarget·target: 오버레이 로컬 좌표의 대상 영역.
    /// ring: 대상에 테두리를 두를지. 길잡이 빛 옆에 붙일 때는 빛 자체가 보이므로 두르지 않는다.
    /// </summary>
    public void Tick(bool hasTarget, Rect target, TutorialPlacement placement, bool ring)
    {
        float now = Time.unscaledTime;
        float shown = Mathf.Clamp01((now - _openTime) / FadeSeconds);
        float eased = 1f - (1f - shown) * (1f - shown);
        float alpha = eased;
        if (_closeTime >= 0f)
        {
            alpha *= 1f - Mathf.Clamp01((now - _closeTime) / FadeSeconds);
        }

        _group.alpha = alpha;

        // 카드 자리: 대상 옆, 대상이 움직이면(플레이어) 부드럽게 따라간다. 처음 뜰 때 옆에서 미끄러져 들어온다
        Vector2 goal = CardPosition(placement, hasTarget, target, _card.sizeDelta);
        _position = _hasPosition ? Vector2.Lerp(_position, goal, 1f - Mathf.Exp(-FollowSharpness * Time.unscaledDeltaTime)) : goal;
        _hasPosition = true;
        _card.anchoredPosition = _position + Vector2.right * (SlideDistance * (1f - eased));

        // 말하는 이 구슬: 길잡이 빛처럼 은은하게 숨 쉰다
        if (_speaker.gameObject.activeSelf)
        {
            float breath = 0.75f + 0.25f * Mathf.Sin((now - _openTime) * PulseSpeed * 0.7f);
            _speaker.color = new Color(_speakerColor.r, _speakerColor.g, _speakerColor.b, breath);
            _speakerCore.color = new Color(1f, 1f, 1f, 0.6f + 0.4f * breath);
        }

        _highlight.gameObject.SetActive(hasTarget && ring);
        if (hasTarget && ring)
        {
            _highlight.anchoredPosition = target.center;
            _highlight.sizeDelta = target.size;
            float pulse = 0.55f + 0.45f * Mathf.Sin((now - _openTime) * PulseSpeed);
            if (_completed && _closeTime >= 0f)
            {
                pulse = 1f + 0.6f * (1f - Mathf.Clamp01((now - _closeTime) / FadeSeconds));
                _highlight.localScale = Vector3.one * (1f + 0.08f * Mathf.Clamp01((now - _closeTime) / FadeSeconds));
            }
            else
            {
                _highlight.localScale = Vector3.one;
            }

            Color accent = _theme.Accent;
            _ring.color = new Color(accent.r, accent.g, accent.b, Mathf.Clamp01(pulse));
            _glow.color = new Color(accent.r, accent.g, accent.b, 0.22f * pulse);
        }

        // 키가 차례로 눌리는 연출. 한 바퀴 돈 뒤 한 박자 쉰다
        int pressed = _keys.Count > 0 ? Mathf.FloorToInt((now - _openTime) / KeyPressInterval) % (_keys.Count + 1) : -1;
        for (int i = 0; i < _keys.Count; i++)
        {
            bool down = i == pressed;
            KeyCap key = _keys[i];
            key.Image.color = down ? Color.Lerp(Color.white, _theme.Accent, 0.6f) : Color.white;
            Vector2 position = key.Rect.anchoredPosition;
            position.y = down ? -3f : 0f;
            key.Rect.anchoredPosition = position;
        }
    }

    public Vector2 OverlaySize => _root.rect.size;

    public RectTransform Overlay => _root;

    private Vector2 CardPosition(TutorialPlacement placement, bool hasTarget, Rect target, Vector2 card)
    {
        Vector2 half = _root.rect.size * 0.5f;
        Vector2 position;
        if (!hasTarget || placement == TutorialPlacement.Center)
        {
            position = placement == TutorialPlacement.Center
                ? Vector2.zero
                : new Vector2((FreeAnchor.x - 0.5f) * half.x * 2f - card.x * 0.5f, 0f) + FreeOffset;
        }
        else
        {
            if (placement == TutorialPlacement.Auto)
            {
                placement = target.center.y < -half.y * 0.4f ? TutorialPlacement.Above
                    : target.center.y > half.y * 0.4f ? TutorialPlacement.Below
                    : TutorialPlacement.Right;
            }

            position = placement switch
            {
                TutorialPlacement.Above => new Vector2(target.center.x, target.yMax + PopupGap + card.y * 0.5f),
                TutorialPlacement.Below => new Vector2(target.center.x, target.yMin - PopupGap - card.y * 0.5f),
                TutorialPlacement.Left => new Vector2(target.xMin - PopupGap - card.x * 0.5f, target.center.y),
                _ => new Vector2(target.xMax + PopupGap + card.x * 0.5f, target.center.y),
            };
        }

        // 화면 밖으로 나가지 않게
        Vector2 limit = half - card * 0.5f - Vector2.one * ScreenMargin;
        position.x = Mathf.Clamp(position.x, -Mathf.Max(0f, limit.x), Mathf.Max(0f, limit.x));
        position.y = Mathf.Clamp(position.y, -Mathf.Max(0f, limit.y), Mathf.Max(0f, limit.y));
        return position;
    }

    /// <summary>대상 영역(화면 좌표)을 오버레이 로컬 좌표로 바꾸고 테두리 여백을 둔다.</summary>
    public Rect ToOverlay(Vector2 screenMin, Vector2 screenMax)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, screenMin, null, out Vector2 min);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, screenMax, null, out Vector2 max);
        return Rect.MinMaxRect(min.x - HolePadding, min.y - HolePadding, max.x + HolePadding, max.y + HolePadding);
    }

    private void BuildKeys(string[] keys)
    {
        foreach (KeyCap key in _keys)
        {
            Object.Destroy(key.Rect.parent.gameObject);
        }

        _keys.Clear();
        if (keys == null)
        {
            return;
        }

        float x = 0f;
        foreach (string label in keys)
        {
            if (string.IsNullOrEmpty(label))
            {
                continue;
            }

            RectTransform slot = new GameObject("Key_" + label, typeof(RectTransform)).GetComponent<RectTransform>();
            slot.SetParent(_keyRow, false);
            Image cap = UIKit.CreateImage("Cap", slot, _keySprite, Color.white);
            cap.type = Image.Type.Sliced;
            Text text = UIKit.CreateText("Label", cap.rectTransform, label, KeySize, _theme.Text, FontStyle.Bold);
            text.font = _font;
            UIKit.Stretch(text.rectTransform);

            float width = Mathf.Max(KeyMinWidth, text.preferredWidth + 26f);
            Place(slot, x, 0f, width, KeyHeight + 4f);
            Place(cap.rectTransform, 0f, 0f, width, KeyHeight);
            _keys.Add(new KeyCap { Rect = cap.rectTransform, Image = cap });
            x += width + KeyGap;
        }
    }

    private Text Label(string objectName, int size, FontStyle style, Color color)
    {
        Text text = UIKit.CreateText(objectName, _card, string.Empty, size, color, style);
        text.font = _font;
        text.alignment = TextAnchor.UpperLeft;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.supportRichText = true;
        return text;
    }

    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private static void Center(RectTransform rect)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
    }

    // ---- 코드로 그리는 그림 (처음 한 번)

    private static void CreateSprites()
    {
        if (_ringSprite == null)
        {
            _ringSprite = MakeRing();
        }

        if (_keySprite == null)
        {
            // 상호작용 안내 [F]와 같은 키캡
            _keySprite = Sprite.Create(UI_InteractionPrompt.DrawKeyCap(64), new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(18f, 18f, 18f, 18f));
            _keySprite.hideFlags = HideFlags.HideAndDontSave;
        }
    }

    // 둥근 사각형 고리 (9분할)
    private static Sprite MakeRing()
    {
        const int n = RingSpriteSize;
        var texture = new Texture2D(n, n, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave,
        };
        float half = n * 0.5f;
        var pixels = new Color32[n * n];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float px = Mathf.Abs(x + 0.5f - half) - (half - RingRadius);
                float py = Mathf.Abs(y + 0.5f - half) - (half - RingRadius);
                float outside = new Vector2(Mathf.Max(px, 0f), Mathf.Max(py, 0f)).magnitude;
                float d = outside + Mathf.Min(Mathf.Max(px, py), 0f) - RingRadius;
                float a = Mathf.Clamp01(RingThickness * 0.5f + 0.5f - Mathf.Abs(d + RingThickness * 0.5f + 1f));
                pixels[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply();
        float border = RingRadius + 2f;
        var sprite = Sprite.Create(texture, new Rect(0f, 0f, n, n), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }
}
