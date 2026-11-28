using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 배속 중 표시 (11/28 송재현). 오프닝(직업 선택 이야기)·오프닝 컷신·엔딩·후일담에서 마우스를 눌러 2배속으로 흐르는 동안
/// 화면 오른쪽 위에 "▶▶ 2배속 중" 판을 띄운다. 배속 중인 연출이 매 프레임 Report(true)를 부르고, 한 프레임이라도 끊기면 사라진다
/// (여러 연출이 같은 프레임에 불러도 하나라도 배속 중이면 뜬다). 처음 부를 때 그 씬에 맨 위 캔버스를 하나 만든다. 값은 모두 연출 값이다.
/// </summary>
public sealed class UI_SpeedBadge : MonoBehaviour
{
    private const string Label = "▶▶ 2배속 중";
    private const int SortingOrder = 1000;
    private const float FadeSpeed = 8f;
    private static readonly Vector2 Size = new(230f, 58f);
    private static readonly Vector2 Margin = new(36f, 32f);
    private static readonly Color Fill = new(0.06f, 0.05f, 0.05f, 0.82f);
    private static readonly Color Border = new(0.62f, 0.55f, 0.45f, 0.9f);

    private static UI_SpeedBadge _instance;
    private static int _fastFrame = -10;
    private CanvasGroup _group;

    /// <summary>지금 배속 중인지 알린다. 배속 중인 동안 매 프레임 부른다.</summary>
    public static void Report(bool fast)
    {
        if (!fast)
        {
            return;
        }

        _fastFrame = Time.frameCount;
        if (_instance == null)
        {
            Create();
        }
    }

    private static void Create()
    {
        var go = new GameObject("SpeedBadge", typeof(RectTransform));
        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;
        CanvasScaler scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        Image border = UIKit.CreateImage("Badge", go.transform, null, Border);
        border.raycastTarget = false;
        RectTransform badge = border.rectTransform;
        badge.anchorMin = badge.anchorMax = badge.pivot = new Vector2(1f, 1f);
        badge.anchoredPosition = -Margin;
        badge.sizeDelta = Size;
        Image fill = UIKit.CreateImage("Fill", badge, null, Fill);
        fill.raycastTarget = false;
        UIKit.Stretch(fill.rectTransform, 2f);
        Text text = UIKit.CreateText("Text", badge, Label, UIKit.Theme.SmallSize + 4, UIKit.Theme.Text, FontStyle.Bold);
        text.raycastTarget = false;
        text.alignment = TextAnchor.MiddleCenter;
        UIKit.Stretch(text.rectTransform, 4f);

        _instance = go.AddComponent<UI_SpeedBadge>();
        _instance._group = badge.gameObject.AddComponent<CanvasGroup>();
        _instance._group.alpha = 0f;
        _instance._group.blocksRaycasts = false;
    }

    private void Update()
    {
        // 지난 프레임까지 누가 알렸으면 켠다 (부르는 쪽과 이 Update의 순서와 상관없이)
        float target = Time.frameCount - _fastFrame <= 1 ? 1f : 0f;
        _group.alpha = Mathf.MoveTowards(_group.alpha, target, Time.unscaledDeltaTime * FadeSpeed);
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }
}
