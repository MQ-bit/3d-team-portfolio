using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 상황 안내의 말풍선 (UI_Tutorial이 만든다).
/// 11/27 길잡이 안내 (송재현): 게임을 멈추지 않고 화면을 최대한 가리지 않게, 길잡이 빛 바로 옆에 글 한 줄만 띄운다.
/// 판·테두리 없이 글자 뒤에 옅은 그림자만 깔고, 클릭을 막지 않는다. 할 일을 하거나 시간이 지나면 그 자리에서 작아지며 사라진다
/// (11/27: 닫힐 때 빛을 잃은 글이 화면 오른쪽 자리로 미끄러지던 것을 멈춰 세움).
/// 11/29 (송재현): 다른 창(캐릭터 책·증강 카드·전체 지도·일시정지 등)이 게임을 멈춘 동안에는 말풍선을 숨겼다가, 창이 닫히면 다시 보인다.
/// 크기·시간 값은 모두 연출 파라미터다.
/// </summary>
public sealed class UI_TutorialCard
{
    private const int SortingOrder = 65;   // HUD(10)·특성 팝업(60) 위, 캐릭터 책(70)·증강 카드(80)·전체 지도(90) 아래 (11/29)
    private const float MaxWidth = 320f;   // 이보다 긴 글은 줄바꿈한다
    private const int TextSize = 18;
    private const float ShadeMargin = 18f; // 글자 뒤 그림자가 글보다 이만큼 넓다
    private const float FadeInSeconds = 0.2f;
    private const float FadeOutSeconds = 0.2f; // 길잡이 빛이 작아지는 시간(Wayfinder.VanishSeconds)과 맞춘다
    private const float FollowSharpness = 14f;
    private const float GuideGap = 6f;
    private const float ScreenMargin = 24f;

    // 길잡이 빛이 안 보일 때 자리: 화면 오른쪽 가운데보다 조금 위 (전투가 벌어지는 가운데를 가리지 않게)
    private static readonly Vector2 FreeOffset = new(-ScreenMargin, 90f);

    private readonly RectTransform _root;
    private readonly CanvasGroup _group;
    private readonly RectTransform _line;
    private readonly Text _text;

    private float _openTime;
    private float _closeTime = -1f;
    private bool _hasPosition;
    private Vector2 _position;
    private bool _hidden = true;
    private float _uncovered = 1f;   // 다른 창이 덮은 동안 0으로 줄어든다

    /// <summary>다 사라져 더 그릴 것이 없다 (투명도 0을 실제로 적용한 뒤에야 true가 된다).</summary>
    public bool IsClosed => _hidden;

    public UI_TutorialCard(Canvas rootCanvas, Font font, UIThemeData theme)
    {
        theme = theme != null ? theme : UIKit.Theme;

        var rootObject = new GameObject("TutorialHint", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        _root = rootObject.GetComponent<RectTransform>();
        _root.SetParent(rootCanvas.transform, false);
        UIKit.Stretch(_root);
        Canvas canvas = rootObject.GetComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = SortingOrder;
        // 게임을 멈추지 않으므로 클릭은 늘 아래로 넘긴다
        _group = rootObject.GetComponent<CanvasGroup>();
        _group.blocksRaycasts = false;
        _group.interactable = false;
        _group.alpha = 0f;

        _line = new GameObject("Line", typeof(RectTransform)).GetComponent<RectTransform>();
        _line.SetParent(_root, false);
        _line.anchorMin = _line.anchorMax = new Vector2(0.5f, 0.5f);
        _line.pivot = new Vector2(0.5f, 0.5f);

        // 글자 뒤 옅은 그림자 (판 대신)
        Image shade = UIKit.CreateImage("Shade", _line, UIKit.SoftGlow, new Color(0f, 0f, 0f, 0.55f));
        shade.raycastTarget = false;
        UIKit.Stretch(shade.rectTransform, -ShadeMargin);

        _text = UIKit.CreateText("Text", _line, string.Empty, TextSize, theme.Text, FontStyle.Bold);
        _text.font = font != null ? font : UIKit.Font;
        _text.alignment = TextAnchor.MiddleLeft;
        _text.horizontalOverflow = HorizontalWrapMode.Wrap;
        _text.verticalOverflow = VerticalWrapMode.Overflow;
        _text.supportRichText = true;
        _text.raycastTarget = false;
        _text.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
        UIKit.Stretch(_text.rectTransform);
    }

    public void Destroy()
    {
        if (_root != null)
        {
            Object.Destroy(_root.gameObject);
        }
    }

    /// <summary>새 안내를 띄운다 (앞 안내가 있으면 글만 바꿔 다시 나타난다).</summary>
    public void Show(string text)
    {
        _openTime = Time.unscaledTime;
        _closeTime = -1f;
        _hasPosition = false;
        _hidden = false;
        _line.localScale = Vector3.one;
        _text.text = text;

        // 너비는 글에 맞춘다 (긴 글은 MaxWidth에서 줄바꿈)
        _text.horizontalOverflow = HorizontalWrapMode.Overflow;
        float width = Mathf.Min(_text.preferredWidth + 2f, MaxWidth);
        _text.horizontalOverflow = HorizontalWrapMode.Wrap;
        _line.sizeDelta = new Vector2(width, 10f);
        _line.sizeDelta = new Vector2(width, _text.preferredHeight);
    }

    public void Close()
    {
        if (_closeTime < 0f)
        {
            _closeTime = Time.unscaledTime;
        }
    }

    /// <summary>연출 없이 바로 숨긴다 (안내가 꺼져 더 그려 줄 수 없을 때, 반쯤 남지 않게).</summary>
    public void HideNow()
    {
        Close();
        _group.alpha = 0f;
        _hidden = true;
    }

    /// <summary>매 프레임 (실제 시간). hasGuide·guide: 오버레이 로컬 좌표의 길잡이 빛 영역. 글은 그 오른쪽에 붙어 따라간다.</summary>
    public void Tick(bool hasGuide, Rect guide)
    {
        if (_hidden)
        {
            return;
        }

        float now = Time.unscaledTime;
        _uncovered = Mathf.MoveTowards(_uncovered, TimeControl.IsPaused ? 0f : 1f, Time.unscaledDeltaTime / FadeOutSeconds);
        float alpha = Mathf.Clamp01((now - _openTime) / FadeInSeconds) * _uncovered;
        if (_closeTime >= 0f)
        {
            // 닫히는 중: 길잡이 빛이 사라져도 따라가지 않고 그 자리에서 작아지며 사라진다
            float left = 1f - Mathf.Clamp01((now - _closeTime) / FadeOutSeconds);
            _group.alpha = alpha * left;
            _line.localScale = Vector3.one * left;
            if (left <= 0f)
            {
                _group.alpha = 0f;
                _hidden = true;
            }

            return;
        }

        _group.alpha = alpha;

        Vector2 goal = LinePosition(hasGuide, guide, _line.sizeDelta);
        _position = _hasPosition ? Vector2.Lerp(_position, goal, 1f - Mathf.Exp(-FollowSharpness * Time.unscaledDeltaTime)) : goal;
        _hasPosition = true;
        _line.anchoredPosition = _position;
    }

    private Vector2 LinePosition(bool hasGuide, Rect guide, Vector2 size)
    {
        Vector2 half = _root.rect.size * 0.5f;
        Vector2 position = hasGuide
            ? new Vector2(guide.xMax + GuideGap + size.x * 0.5f, guide.center.y)
            : new Vector2(half.x - size.x * 0.5f, 0f) + FreeOffset;

        // 화면 밖으로 나가지 않게
        Vector2 limit = half - size * 0.5f - Vector2.one * ScreenMargin;
        position.x = Mathf.Clamp(position.x, -Mathf.Max(0f, limit.x), Mathf.Max(0f, limit.x));
        position.y = Mathf.Clamp(position.y, -Mathf.Max(0f, limit.y), Mathf.Max(0f, limit.y));
        return position;
    }

    /// <summary>화면 좌표 영역을 오버레이 로컬 좌표로 바꾼다.</summary>
    public Rect ToOverlay(Vector2 screenMin, Vector2 screenMax)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, screenMin, null, out Vector2 min);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, screenMax, null, out Vector2 max);
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }
}
