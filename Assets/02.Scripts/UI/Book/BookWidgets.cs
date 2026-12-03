using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 책 페이지에 그리는 작은 UI 조각(판, 글자, 설명 칸, 마름모, 빛)과 책에서 쓰는 색.
/// 좌표는 페이지 왼쪽 위 기준이다. 틀 그림(돌·금속·테마)은 책 프리팹에서 받아 판을 그릴 때 쓴다.
/// </summary>
internal sealed class BookWidgets
{
    // ---- 연출 파라미터 (게임플레이 수치 아님)
    internal const float ThinCardFrame = 11f;   // 책 전용 틀 두께 배율: 클수록 얇다 (틀 그림 테두리 80 ÷ 11 = 약 7픽셀)
    internal const float BoxFrame = 15f;        // 설명 칸 틀 두께 배율 (칸이 커서 슬롯보다 얇게, 약 5픽셀)

    internal static readonly Color Gunmetal = new(0.66f, 0.72f, 0.78f);
    internal static readonly Color SelectGold = new(0.95f, 0.76f, 0.36f);   // 켜진 특성·마름모·수치 강조 ([F] 링 게이지와 같은 금색)
    internal static readonly Color PaperInk = new(0.075f, 0.060f, 0.050f);
    internal static readonly Color PaperSubText = new(0.095f, 0.073f, 0.056f);
    internal static readonly Color DarkFill = new(0.12f, 0.095f, 0.075f);
    internal static readonly Color CardFill = new(0.19f, 0.15f, 0.115f);
    internal static readonly Color CardHover = new(0.27f, 0.21f, 0.16f);

    private static Sprite _bookFrame;
    private static Sprite _glowSprite;

    private readonly UIThemeData _theme;
    private readonly Sprite _stoneFrame;
    private readonly Sprite _metalFrame;

    internal BookWidgets(UIThemeData theme, Sprite stoneFrame, Sprite metalFrame)
    {
        _theme = theme;
        _stoneFrame = stoneFrame;
        _metalFrame = metalFrame;
    }

    internal UIThemeData Theme => _theme != null ? _theme : UIKit.Theme;

    // 지운 UI는 즉시 꺼야 책장 사진에 찍히지 않는다 (Destroy는 프레임 끝에 일어난다)
    internal static void Clear(RectTransform content)
    {
        for (int i = content.childCount - 1; i >= 0; i--)
        {
            GameObject child = content.GetChild(i).gameObject;
            child.SetActive(false);
            Object.Destroy(child);
        }
    }

    internal static void Anchor(RectTransform rect, float x, float y, float w, float h)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(w, h);
    }

    // card가 true이면 HUD 스킬 칸·레벨업 카드와 같은 청동 카드 틀(UILevelUpCard)을 얇게 두른다 (두께는 틀 그림 테두리 ÷ ThinCardFrame)
    internal Image Panel(Transform parent, string objectName, float x, float y, float w, float h, Color fill, Color? border, bool metal = false, bool card = false, float cardMultiplier = 0f)
    {
        Image image = UIKit.CreateImage(objectName, parent, null, fill);
        Anchor(image.rectTransform, x, y, w, h);
        // 얇게 써도 금속으로 읽히도록 카드 틀에서 금속 띠만 모아 밝게 만든 책 전용 틀(UIBookFrame, 9-slice 80)을 쓴다
        _bookFrame ??= Resources.Load<Sprite>("UIBookFrame");
        bool useCard = card && _bookFrame != null;
        bool useMetal = !useCard && metal && _metalFrame != null;
        Sprite frameSprite = useCard ? _bookFrame : useMetal ? _metalFrame : _stoneFrame != null ? _stoneFrame : Theme.Frame;
        if (border.HasValue && frameSprite != null)
        {
            var agedMetal = new Color(0.88f, 0.82f, 0.73f);
            // 틀은 청동색이라 직업색은 살짝만 섞고, 선택되지 않은 칸(Gunmetal)은 그림 색 그대로 둔다
            Color frameColor = useCard ? Color.Lerp(Color.white, border.Value, border.Value == Gunmetal ? 0f : 0.35f)
                : useMetal ? Color.Lerp(agedMetal, border.Value, 0.25f) : border.Value;
            Image frame = UIKit.CreateImage("Frame", image.transform, frameSprite, frameColor);
            frame.fillCenter = false;
            if (useCard)
            {
                frame.type = Image.Type.Sliced;
                // 밝은 청동이 양피지에 묻히지 않도록 바깥에 어두운 윤곽을 얇게 두른다
                Outline contour = frame.gameObject.AddComponent<Outline>();
                contour.effectColor = new Color(0.10f, 0.07f, 0.04f, 0.8f);
                contour.effectDistance = new Vector2(1f, 1f);
            }

            frame.pixelsPerUnitMultiplier = useCard ? (cardMultiplier > 0f ? cardMultiplier : ThinCardFrame) : useMetal ? Mathf.Max(20f, 800f / Mathf.Min(w, h)) : 6f;
            UIKit.Stretch(frame.rectTransform);
        }

        return image;
    }

    internal void PaperPanel(Transform parent, string objectName, float x, float y, float width, float height)
    {
        var rule = new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.26f);
        Panel(parent, objectName + "Rule", x, y + height, width, 1f, rule, null);
    }

    // 설명 칸: 양피지 위에 옅게 깔고 얇은 카드 틀을 두른다. tint가 있으면 틀과 바탕에 그 색을 살짝 입힌다
    internal void FrameBox(RectTransform root, string objectName, float x, float y, float w, float h, Color? tint)
    {
        Color fill = tint.HasValue
            ? new Color(tint.Value.r, tint.Value.g, tint.Value.b, 0.13f)
            : new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.055f);
        Image box = Panel(root, objectName, x, y, w, h, fill, tint ?? Gunmetal, card: true, cardMultiplier: BoxFrame);
        box.raycastTarget = false;
    }

    internal void Title(Transform parent, string content, float x, float y, float w)
    {
        Label(parent, content, x + 2f, y, w - 4f, 32f, 20, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        Panel(parent, "TitleRule", x, y + 32f, w, 1f, new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.42f), null);
    }

    internal static Text Label(Transform parent, string content, float x, float y, float w, float h, int size, Color color, TextAnchor anchor, FontStyle style)
    {
        Text text = UIKit.CreateText("Text", parent, content, size, color, style);
        Anchor(text.rectTransform, x, y, w, h);
        text.alignment = anchor;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        if (style == FontStyle.Normal)
        {
            // 가는 글씨는 양피지 위에서 흐려 보여서, 같은 색의 얇은 외곽선으로 획을 굵게 한다
            Outline stroke = text.gameObject.AddComponent<Outline>();
            stroke.effectColor = new Color(color.r, color.g, color.b, color.a * 0.55f);
            stroke.effectDistance = new Vector2(0.6f, 0.6f);
        }

        return text;
    }

    internal static void Description(Transform parent, string content, float x, float y, float width, float height, int minSize,
        TextAnchor anchor = TextAnchor.UpperLeft)
    {
        const int fontSize = 18;
        Text text = Label(parent, content, x, y, width, height, fontSize, PaperSubText, anchor, FontStyle.Normal);
        text.lineSpacing = 1.18f;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = minSize;
        text.resizeTextMaxSize = fontSize;
    }

    // 중심 (cx, cy)에 놓는 작은 마름모 보석: 어두운 테두리 위에 색을 얹는다
    internal static void DiamondMark(RectTransform root, string objectName, float cx, float cy, float size, Color color)
    {
        for (int i = 0; i < 2; i++)
        {
            bool outline = i == 0;
            Image diamond = UIKit.CreateImage(outline ? objectName + "Outline" : objectName, root, null,
                outline ? new Color(0.06f, 0.05f, 0.05f, 0.9f) : Color.Lerp(color, Color.white, 0.2f));
            diamond.raycastTarget = false;
            RectTransform rect = diamond.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(cx, -cy);
            rect.sizeDelta = Vector2.one * (outline ? size + 3.5f : size);
            rect.localRotation = Quaternion.Euler(0f, 0f, 45f);
        }
    }

    // 가운데가 밝고 가장자리로 부드럽게 사라지는 방사형 그림 (초상화 빛과 선택 칸 빛에 같이 쓴다)
    internal static Sprite GlowSprite()
    {
        return _glowSprite ??= UI_StarShine.DrawSprite(64, (x, y) =>
        {
            float edge = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y));
            return new Color(1f, 1f, 1f, edge * edge * (3f - 2f * edge));
        });
    }
}
