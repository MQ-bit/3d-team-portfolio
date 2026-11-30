using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 붙잡힘 연타 안내 (JU42, 11/25). 조종 중인 캐릭터가 붙잡혀 연타해야 할 때(PlayerGrabEscape.IsActive) 실제 머리 위치 위에
/// 스킬 슬롯의 회색 금속 프레임을 쓴 Space 키와 그 아래 탈출 게이지만 띄운다. 게이지는 PlayerGrabEscape.Progress를 읽는다.
/// 누를 때마다 키가 눌렸다 튀어나오고 막대가 밝게 번쩍인다. 풀려나면 막대가 꽉 찬 채로 번쩍이고 사라진다.
/// HUD 프리팹을 고치지 않도록 UI_InteractionPrompt처럼 첫 씬을 불러올 때 스스로 생기고, 캔버스와 그림을 코드로 만든다
/// (키 테두리는 스킬 HUD, 글자색은 UIKit 테마를 같이 쓴다). 수치는 모두 연출 값이다.
/// </summary>
public sealed class UI_GrabEscapePrompt : MonoBehaviour
{
    // ── 연출 값 (1920×1080 기준 픽셀, m, 초) ──
    private const int CanvasSortingOrder = 6;                 // F 안내(5) 위, HUD(10) 아래
    private static readonly Vector2 ReferenceResolution = new(1920f, 1080f);
    private const float BodyScreenGap = 90f;                 // 머리 위로 띄워 UI 아래 끝도 몸에 겹치지 않게 한다 (기준 해상도 px)
    private const float FallbackBodyHeight = 0.25f;
    private const float KeyWidth = 104f;
    private const float KeyHeight = 52f;
    private const float KeyFontSize = 21f;
    private const float BarWidth = 144f;
    private const float BarHeight = 14f;
    private const float BarInset = 4f;
    private const float FadeSeconds = 0.12f;
    private const float PressScale = 0.92f;
    private const float PressRecover = 9f;
    private const float FlashDecay = 5f;

    private static readonly Color BarFill = new(0.62f, 0.20f, 0.16f, 1f);
    private static readonly Color BarFlash = new(1f, 0.76f, 0.60f, 1f);
    private Sprite _grooveSprite;
    private Sprite _liquidSprite;

    private Canvas _canvas;
    private RectTransform _canvasRect;
    private RectTransform _root;
    private CanvasGroup _group;
    private RectTransform _key;
    private RectTransform _fill;
    private Image _fillImage;
    private Image _keyFrame;
    private Image _keyGlow;
    private Image _fillTip;
    private Color _frameColor;
    private Image _hudFrame;
    private float _nextStyleSearch;
    private float _escapedUntil;

    private Camera _camera;
    private GameObject _controlled;
    private Transform _chest;
    private Transform _hips;
    private Transform _head;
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
        ReleaseSprite(_grooveSprite);
        ReleaseSprite(_liquidSprite);
    }

    private void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        FollowHudStyle();
        GameObject controlled = FindControlled();
        if (controlled != _controlled)
        {
            _controlled = controlled;
            BindBodyAnchor(controlled);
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
        bool linger = _escaped && Time.unscaledTime < _escapedUntil && Place();
        _alpha = Mathf.MoveTowards(_alpha, show || linger ? 1f : 0f, dt / FadeSeconds);
        SetAlpha(_alpha);
        if (_alpha <= 0f)
        {
            _shownProgress = 0f;
            return;
        }

        _flash = Mathf.MoveTowards(_flash, 0f, dt * FlashDecay);
        _fill.sizeDelta = new Vector2((BarWidth - BarInset * 2f) * Mathf.Clamp01(_shownProgress), BarHeight - BarInset * 2f);
        _fillImage.color = Color.Lerp(BarFill, BarFlash, _flash);
        _keyFrame.color = Color.Lerp(_frameColor, Color.white, _flash * 0.6f);
        _keyGlow.color = new Color(BarFill.r, BarFill.g, BarFill.b, _flash * 0.25f);
        _fillTip.enabled = _shownProgress > 0.015f;
        _fillTip.color = Color.Lerp(new Color(0.9f, 0.74f, 0.59f), BarFlash, _flash);
        _key.localScale = Vector3.one * Mathf.MoveTowards(_key.localScale.x, 1f, dt * PressRecover);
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
        _escapedUntil = 0f;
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
        // 누를 때마다 뼈가 덜그럭, 게이지가 찰수록 음이 올라간다 (11/30, 연출 값)
        float progress = required > 0 ? Mathf.Clamp01((float)count / required) : 0f;
        Vector3 at = _controlled != null ? _controlled.transform.position : Vector3.zero;
        SoundManager.PlayTuned(SoundId.UI_MashPress, at, null, Mathf.Lerp(0.92f, 1.3f, progress), 1f);
    }

    private void OnEscaped()
    {
        SoundManager.Play(SoundId.UI_MashEscape);
        _escaped = true;
        _escapedUntil = Time.unscaledTime + 0.22f;
        _shownProgress = 1f;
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

        // 넘어진 자세의 머리를 따라간다. 머리 본이 없을 때만 몸통으로 대체한다.
        Vector3 body = _head != null ? _head.position
            : _chest != null && _hips != null ? (_chest.position + _hips.position) * 0.5f
            : _chest != null ? _chest.position
            : _hips != null ? _hips.position
            : _controlled.transform.position + Vector3.up * FallbackBodyHeight;
        Vector3 screen = _camera.WorldToScreenPoint(body);
        if (screen.z <= 0f || screen.x < 0f || screen.x > Screen.width || screen.y < 0f || screen.y > Screen.height
            || !RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screen, null, out Vector2 local))
        {
            return false;
        }

        // 월드 높이 대신 화면 여백을 쓰므로 카메라 거리와 누운 방향에 관계없이 몸 가까이에 뜬다.
        _root.anchoredPosition = local + Vector2.up * BodyScreenGap;
        return true;
    }

    private void BindBodyAnchor(GameObject controlled)
    {
        _chest = null;
        _hips = null;
        _head = null;
        if (controlled == null) return;

        Animator animator = controlled.GetComponentInChildren<Animator>();
        if (animator != null && animator.isHuman)
        {
            _chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            if (_chest == null) _chest = animator.GetBoneTransform(HumanBodyBones.Spine);
            _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            _head = animator.GetBoneTransform(HumanBodyBones.Head);
            return;
        }

        // 모델에 예비 리그가 함께 들어 있을 수 있다. 실제로 표시 중인 스킨 메시의 리그를 우선한다.
        foreach (SkinnedMeshRenderer mesh in controlled.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!mesh.enabled || !mesh.gameObject.activeInHierarchy || mesh.rootBone == null) continue;
            FindTorsoBones(mesh.rootBone);
            if (_chest != null && _hips != null) return;
        }

        // 스킨 메시가 없는 테스트 모델의 대체 경로. 조종 캐릭터가 바뀔 때만 탐색한다.
        FindTorsoBones(animator != null ? animator.transform : controlled.transform);
    }

    private void FindTorsoBones(Transform skeleton)
    {
        _chest = null;
        _hips = null;
        _head = null;
        Transform spine = null;
        foreach (Transform bone in skeleton.GetComponentsInChildren<Transform>(true))
        {
            if (_chest == null && string.Equals(bone.name, "chest", System.StringComparison.OrdinalIgnoreCase)) _chest = bone;
            else if (spine == null && string.Equals(bone.name, "spine", System.StringComparison.OrdinalIgnoreCase)) spine = bone;
            else if (_hips == null && string.Equals(bone.name, "hips", System.StringComparison.OrdinalIgnoreCase)) _hips = bone;
            else if (_head == null && string.Equals(bone.name, "head", System.StringComparison.OrdinalIgnoreCase)) _head = bone;
        }
        if (_chest == null) _chest = spine;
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

        Font font = UIKit.Font;
        UIThemeData theme = UIKit.Theme;
        _key = NewRect("Key", _root, new Vector2(KeyWidth, KeyHeight));
        _key.anchoredPosition = new Vector2(0f, 10f);
        _keyGlow = NewImage("PressGlow", _key, new Vector2(128f, 88f), UIKit.SoftGlow, Color.clear);
        NewImage("Recess", _key, new Vector2(KeyWidth - 4f, KeyHeight - 4f), null, new Color(0.035f, 0.029f, 0.032f));
        _frameColor = new Color(0.76f, 0.76f, 0.76f);
        _keyFrame = NewImage("Cap", _key, new Vector2(KeyWidth, KeyHeight), null, _frameColor);
        // HUD가 없는 씬의 대체 테두리도 속은 비워 둔다.
        NewImage("Inset", _keyFrame.transform, new Vector2(KeyWidth - 4f, KeyHeight - 4f), null, new Color(0.035f, 0.029f, 0.032f));
        Text keyText = NewText("Space", _key, new Vector2(KeyWidth, KeyHeight), font, KeyFontSize);
        keyText.text = "Space";
        keyText.fontStyle = UIKit.Style(FontStyle.Bold);
        keyText.color = theme.Text;

        RectTransform bar = NewRect("Bar", _root, new Vector2(BarWidth, BarHeight));
        bar.anchoredPosition = new Vector2(0f, -29f);
        _grooveSprite = DrawBar(false);
        _liquidSprite = DrawBar(true);
        Image groove = NewImage("CarvedGroove", bar, new Vector2(BarWidth, BarHeight), _grooveSprite, Color.white);
        groove.type = Image.Type.Sliced;
        _fillImage = NewImage("Fill", bar, new Vector2(0f, BarHeight - BarInset * 2f), _liquidSprite, BarFill);
        _fill = _fillImage.rectTransform;
        // 왼쪽 끝에서 오른쪽으로 자란다
        _fill.anchorMin = new Vector2(0f, 0.5f);
        _fill.anchorMax = new Vector2(0f, 0.5f);
        _fill.pivot = new Vector2(0f, 0.5f);
        _fill.anchoredPosition = new Vector2(BarInset, 0f);
        _fillTip = NewImage("LeadingEdge", _fill, new Vector2(2f, BarHeight - BarInset * 2f), null, BarFlash);
        _fillTip.rectTransform.anchorMin = _fillTip.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        _fillTip.rectTransform.anchoredPosition = new Vector2(-1f, 0f);

    }

    // 첫 씬에 HUD가 없어도 다음 씬에서 연결한다. 탐색은 초당 한 번만 한다.
    private void FollowHudStyle()
    {
        if (_hudFrame != null || Time.unscaledTime < _nextStyleSearch) return;
        _nextStyleSearch = Time.unscaledTime + 1f;
        UI_SkillBar bar = FindFirstObjectByType<UI_SkillBar>();
        if (bar == null) return;
        // 스킬 칸과 같은 돌 액자 테두리를 같은 두께로 쓴다 (11/29: HUD에서 HUD_Frame_Stone 틀이 빠졌다)
        foreach (UI_SkillSlot slot in bar.GetComponentsInChildren<UI_SkillSlot>())
        {
            if (slot.Slot == SkillSlot.Passive) continue;
            Transform border = slot.transform.Find("Border");
            if (border == null || !border.TryGetComponent(out Image source) || source.sprite == null) continue;
            ApplyHudFrame(source, source.pixelsPerUnitMultiplier);
            break;
        }
    }

    private void ApplyHudFrame(Image source, float density)
    {
        _hudFrame = source;
        _keyFrame.sprite = source.sprite;
        _keyFrame.material = source.material;
        _keyFrame.type = Image.Type.Sliced;
        _keyFrame.pixelsPerUnitMultiplier = density;
        _keyFrame.fillCenter = source.fillCenter;   // 칸 테두리는 속이 비어 있다. 키 안쪽은 아래 Recess가 어둡게 채운다
        _frameColor = source.color;
        _keyFrame.transform.Find("Inset").gameObject.SetActive(false);
    }

    // 홈의 바깥쪽은 닳은 은회색 석재, 안쪽은 검게 파인 틈. 채움에도 HUD 구슬 같은 명암을 넣는다.
    private static Sprite DrawBar(bool liquid)
    {
        const int width = 288;
        const int height = 28;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave,
        };
        var pixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float v = (y + 0.5f) / height;
                float grain = UIKit.StoneGrain(x / 36f, y / 10f);
                float edge = Mathf.Min(Mathf.Min(x, width - 1 - x), Mathf.Min(y, height - 1 - y));
                float corner = Mathf.Min(x, width - 1 - x) + Mathf.Min(y, height - 1 - y);
                Color color;
                if (liquid)
                {
                    float shine = Mathf.Exp(-Mathf.Pow((v - 0.72f) * 8f, 2f));
                    float value = 0.34f + grain * 0.34f + shine * 0.28f;
                    color = new Color(value, value, value, 1f);
                }
                else
                {
                    float value = edge < 1f ? 0.025f : edge < 3f ? (v > 0.5f ? 0.43f : 0.19f) + grain * 0.14f
                        : edge < 6f ? 0.10f + grain * 0.13f : 0.018f + grain * 0.025f;
                    color = new Color(value, value, value, corner < 4f ? 0f : 1f);
                }
                pixels[y * width + x] = color;
            }
        }
        texture.SetPixels(pixels);
        texture.Apply();
        var sprite = Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, liquid ? Vector4.zero : new Vector4(8f, 8f, 8f, 8f));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    private static void ReleaseSprite(Sprite sprite)
    {
        if (sprite == null) return;
        if (Application.isPlaying)
        {
            Destroy(sprite.texture);
            Destroy(sprite);
        }
        else
        {
            DestroyImmediate(sprite.texture);
            DestroyImmediate(sprite);
        }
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
        outline.effectDistance = new Vector2(1f, -1f);
        return text;
    }

}
