using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 붙잡힘 연타 안내 (JU42, 11/25). 조종 중인 캐릭터가 붙잡혀 연타해야 할 때(PlayerGrabEscape.IsActive) 머리 위에
/// F 상호작용과 같은 키 칸과 오른쪽 문구 띠, 아래에 탈출 게이지를 띄운다. 게이지는 PlayerGrabEscape.Progress를 읽는다.
/// 누를 때마다 키가 눌렸다 튀어나오고 막대가 밝게 번쩍인다. 풀려나면 막대가 꽉 찬 채로 번쩍이고 사라진다.
/// HUD 프리팹을 고치지 않도록 UI_InteractionPrompt처럼 첫 씬을 불러올 때 스스로 생기고, 캔버스와 그림을 코드로 만든다
/// (키 칸·둥근 띠 그림은 UI_InteractionPrompt의 것을 같이 쓴다). 수치는 모두 연출 값이다.
/// </summary>
public sealed class UI_GrabEscapePrompt : MonoBehaviour
{
    // ── 연출 값 (1920×1080 기준 픽셀, m, 초) ──
    private const int CanvasSortingOrder = 6;                 // F 안내(5) 위, HUD(10) 아래
    private static readonly Vector2 ReferenceResolution = new(1920f, 1080f);
    private const float HeadHeight = 1.9f;
    private const float KeyWidth = 150f;
    private const float KeyHeight = 58f;
    private const float KeyFontSize = 30f;
    private const float LabelFontSize = 26f;
    private const float LabelHeight = 44f;
    private const float BarWidth = 230f;
    private const float BarHeight = 18f;
    private const float BarInset = 3f;
    private const float Spacing = 10f;
    private const float FadeSeconds = 0.12f;
    private const float PressScale = 0.82f;
    private const float PressRecover = 9f;
    private const float FlashDecay = 5f;
    private const float WobbleDegrees = 4f;
    private const float WobbleSpeed = 22f;

    private static readonly Color BarTrack = new(0.04f, 0.04f, 0.05f, 0.9f);
    private static readonly Color BarBorder = new(0.78f, 0.78f, 0.82f, 1f);
    private static readonly Color BarFill = new(1f, 0.8f, 0.32f, 1f);
    private static readonly Color BarFlash = new(1f, 0.97f, 0.82f, 1f);
    private static readonly Color LabelFill = new(0.058f, 0.044f, 0.043f, 0.86f);

    private readonly List<Object> _owned = new();

    private Canvas _canvas;
    private RectTransform _canvasRect;
    private RectTransform _root;
    private CanvasGroup _group;
    private RectTransform _key;
    private RectTransform _fill;
    private Image _fillImage;

    private Camera _camera;
    private GameObject _controlled;
    private PlayerGrabEscape _escape;
    private float _alpha;
    private float _flash;
    private float _shownProgress;
    private bool _escaped;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (FindFirstObjectByType<UI_GrabEscapePrompt>() != null)
        {
            return;
        }

        var go = new GameObject(nameof(UI_GrabEscapePrompt));
        DontDestroyOnLoad(go);
        go.AddComponent<UI_GrabEscapePrompt>();
    }

    private void Awake()
    {
        Build();
        SetAlpha(0f);
    }

    private void OnDestroy()
    {
        Bind(null);
        foreach (Object owned in _owned)
        {
            Destroy(owned);
        }
    }

    private void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        GameObject controlled = FindControlled();
        if (controlled != _controlled)
        {
            _controlled = controlled;
            Bind(controlled != null ? controlled.GetComponent<PlayerGrabEscape>() : null);
        }

        bool show = _escape != null && _escape.isActiveAndEnabled && _escape.IsActive && Place();
        if (show)
        {
            _escaped = false;
        }

        // 풀려난 순간에는 꽉 찬 막대를 잠깐 보여 주며 사라진다
        float progress = _escaped ? 1f : _escape != null ? _escape.Progress : 0f;
        _shownProgress = Mathf.MoveTowards(_shownProgress, progress, dt * 6f);
        _alpha = Mathf.MoveTowards(_alpha, show ? 1f : 0f, dt / FadeSeconds);
        SetAlpha(_alpha);
        if (_alpha <= 0f)
        {
            _shownProgress = 0f;
            return;
        }

        _flash = Mathf.MoveTowards(_flash, 0f, dt * FlashDecay);
        _fill.sizeDelta = new Vector2((BarWidth - BarInset * 2f) * Mathf.Clamp01(_shownProgress), BarHeight - BarInset * 2f);
        _fillImage.color = Color.Lerp(BarFill, BarFlash, _flash);
        _key.localScale = Vector3.one * Mathf.MoveTowards(_key.localScale.x, 1f, dt * PressRecover);
        // 버둥거리는 느낌으로 키가 좌우로 흔들린다
        _key.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.unscaledTime * WobbleSpeed) * WobbleDegrees * (1f - _shownProgress));
    }

    // 테스트 씬에서 파티 등록보다 조종 모드가 먼저 정해져도 Space 안내를 연결한다.
    private static GameObject FindControlled()
    {
        if (PartyControl.Controlled != null)
        {
            return PartyControl.Controlled;
        }

        foreach (CharacterControl control in CharacterControl.All)
        {
            if (control != null && control.isActiveAndEnabled && control.Mode == ControlMode.Player)
            {
                return control.gameObject;
            }
        }

        return null;
    }

    private void Bind(PlayerGrabEscape escape)
    {
        if (_escape != null)
        {
            _escape.Changed -= OnChanged;
            _escape.Escaped -= OnEscaped;
        }

        _escape = escape;
        _escaped = false;
        _shownProgress = 0f;
        _flash = 0f;
        _alpha = 0f;
        if (_key != null)
        {
            _key.localScale = Vector3.one;
        }
        if (_escape != null)
        {
            _escape.Changed += OnChanged;
            _escape.Escaped += OnEscaped;
        }
    }

    // 누를 때마다 키가 눌리고 막대가 번쩍인다
    private void OnChanged(int count, int required)
    {
        if (count <= 0)
        {
            return;
        }

        _key.localScale = Vector3.one * PressScale;
        _flash = 1f;
    }

    private void OnEscaped()
    {
        _escaped = true;
        _flash = 1f;
    }

    private bool Place()
    {
        if (_controlled == null)
        {
            return false;
        }

        if (_camera == null || !_camera.isActiveAndEnabled)
        {
            _camera = Camera.main;
            if (_camera == null)
            {
                return false;
            }
        }

        Vector3 screen = _camera.WorldToScreenPoint(_controlled.transform.position + Vector3.up * HeadHeight);
        if (screen.z <= 0f || screen.x < 0f || screen.x > Screen.width || screen.y < 0f || screen.y > Screen.height
            || !RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screen, null, out Vector2 local))
        {
            return false;
        }

        _root.anchoredPosition = local;
        return true;
    }

    private void SetAlpha(float alpha)
    {
        _group.alpha = alpha;
        _canvas.enabled = alpha > 0f;
    }

    // ── UI 만들기 ──

    private void Build()
    {
        var canvasObject = new GameObject("GrabEscapeCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);
        _canvas = canvasObject.GetComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = CanvasSortingOrder;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = ReferenceResolution;
        scaler.matchWidthOrHeight = 0.5f;
        _canvasRect = (RectTransform)canvasObject.transform;

        _root = NewRect("GrabEscape", _canvasRect, Vector2.zero);
        _group = _root.gameObject.AddComponent<CanvasGroup>();
        _group.blocksRaycasts = false;
        _group.interactable = false;

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Sprite keyCap = Own(Sprite.Create(UI_InteractionPrompt.DrawKeyCap(64), new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(18f, 18f, 18f, 18f)));
        Sprite pill = Own(Sprite.Create(UI_InteractionPrompt.DrawPill(64), new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(24f, 24f, 24f, 24f)));

        // F 상호작용과 같은 배치: 키 오른쪽에 어두운 문구 띠를 둔다.
        RectTransform label = NewRect("Label", _root, new Vector2(300f, LabelHeight));
        label.pivot = new Vector2(0f, 0.5f);
        label.anchoredPosition = new Vector2(KeyWidth * 0.5f + Spacing, 0f);
        Image labelBack = NewImage("Back", label, label.sizeDelta, pill, LabelFill);
        labelBack.type = Image.Type.Sliced;
        Text labelText = NewText("Text", label, label.sizeDelta, font, LabelFontSize);
        labelText.text = "연타해서 벗어나기";
        label.sizeDelta = new Vector2(labelText.preferredWidth + 36f, LabelHeight);
        labelBack.rectTransform.sizeDelta = labelText.rectTransform.sizeDelta = label.sizeDelta;

        _key = NewRect("Key", _root, new Vector2(KeyWidth, KeyHeight));
        Image keyImage = NewImage("Cap", _key, new Vector2(KeyWidth, KeyHeight), keyCap, Color.white);
        keyImage.type = Image.Type.Sliced;
        Text keyText = NewText("Space", _key, new Vector2(KeyWidth, KeyHeight), font, KeyFontSize);
        keyText.text = "Space";
        keyText.fontStyle = FontStyle.Bold;

        RectTransform bar = NewRect("Bar", _root, new Vector2(BarWidth, BarHeight));
        bar.anchoredPosition = new Vector2(0f, -(KeyHeight * 0.5f + Spacing + BarHeight * 0.5f));
        // 어두운 바닥에서도 보이게 밝은 테두리를 두른다
        Image border = NewImage("Border", bar, new Vector2(BarWidth + 4f, BarHeight + 4f), pill, BarBorder);
        border.type = Image.Type.Sliced;
        Image track = NewImage("Track", bar, new Vector2(BarWidth, BarHeight), pill, BarTrack);
        track.type = Image.Type.Sliced;
        _fillImage = NewImage("Fill", bar, new Vector2(0f, BarHeight - BarInset * 2f), pill, BarFill);
        _fillImage.type = Image.Type.Sliced;
        _fill = _fillImage.rectTransform;
        // 왼쪽 끝에서 오른쪽으로 자란다
        _fill.anchorMin = new Vector2(0f, 0.5f);
        _fill.anchorMax = new Vector2(0f, 0.5f);
        _fill.pivot = new Vector2(0f, 0.5f);
        _fill.anchoredPosition = new Vector2(BarInset, 0f);
    }

    private static RectTransform NewRect(string objectName, Transform parent, Vector2 size)
    {
        var go = new GameObject(objectName, typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        return rect;
    }

    private static Image NewImage(string objectName, Transform parent, Vector2 size, Sprite sprite, Color color)
    {
        RectTransform rect = NewRect(objectName, parent, size);
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static Text NewText(string objectName, Transform parent, Vector2 size, Font font, float fontSize)
    {
        RectTransform rect = NewRect(objectName, parent, size);
        Text text = rect.gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = Mathf.RoundToInt(fontSize);
        text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.color = Color.white;
        text.raycastTarget = false;
        Outline outline = rect.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
        outline.effectDistance = new Vector2(2f, -2f);
        return text;
    }

    private T Own<T>(T owned) where T : Object
    {
        _owned.Add(owned);
        if (owned is Sprite sprite)
        {
            _owned.Add(sprite.texture);
        }

        return owned;
    }
}
