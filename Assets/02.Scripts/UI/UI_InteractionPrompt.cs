using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 상호작용 안내 (F 키 표시와 진행 게이지). 조종 중인 캐릭터의 PlayerInteraction을 매 프레임 읽어
/// 지금 F로 상호작용할 대상(감옥 구출, 붙잡힌 동료 구출·일으키기, 막힌 벽 열기, 탈출구 레버 등) 위에 [F] 키와 문구를 띄운다.
/// 길게 눌러야 하는 대상(HoldSeconds > 0)이면 키 둘레에 링 게이지를 두르고 HoldProgress만큼 채운다.
/// 읽는 값과 숨기는 조건은 Docs/UI_연결점.md 1장을 따른다 (CurrentTarget이 null이면 숨김).
///
/// 위치: 대상 아래의 Interactable 레이어 트리거(상호작용 영역) 위쪽. 영역이 없으면 대상 위치 위쪽.
/// HUD 프리팹을 고치지 않도록 GameCursor처럼 첫 씬을 불러올 때 스스로 생기고, 자기 화면 덮개 캔버스와 그림(키 칸·링)을 코드로 만든다.
/// 슬로모션 중에도 같은 속도로 보이도록 실제 시간으로 움직인다. 수치는 모두 연출 값이다.
/// </summary>
public sealed class UI_InteractionPrompt : MonoBehaviour
{
    // ── 연출 값 (1920×1080 기준 픽셀, m, 초) ──
    private const int CanvasSortingOrder = 5;                 // HUD(10) 아래, 데미지 숫자(-1) 위
    private static readonly Vector2 ReferenceResolution = new(1920f, 1080f);
    private const float KeySize = 60f;
    private const float RingSize = 92f;
    private const float LabelHeight = 44f;
    private const float LabelGap = 10f;
    private const float FontSize = 28f;
    private const float KeyFontSize = 30f;
    private const float HeightAboveArea = 0.5f;               // 상호작용 영역 꼭대기 위로 띄우는 높이
    private const float MinHeightAboveTarget = 1.7f;          // 영역이 낮아도 이보다는 위에 띄운다
    private const float ScreenMargin = 70f;
    private const float FadeSeconds = 0.12f;
    private const float PopScale = 0.85f;

    private static readonly Color KeyFill = new(0.10f, 0.081f, 0.079f, 0.96f);
    private static readonly Color LabelFill = new(0.058f, 0.044f, 0.043f, 0.86f);
    private static readonly Color RingTrack = new(0.23f, 0.19f, 0.18f, 0.95f);
    private static readonly Color RingFill = new(0.95f, 0.76f, 0.36f, 1f);   // 레벨업 글자·뼈 장식과 같은 따뜻한 금색 (형광 노랑은 돌 톤과 겉돈다)
    private static readonly Color RingFull = new(1f, 0.76f, 0.62f, 1f);

    private readonly List<Object> _owned = new();
    private readonly List<Collider> _areas = new();

    private Canvas _canvas;
    private RectTransform _canvasRect;
    private RectTransform _root;
    private CanvasGroup _group;
    private RectTransform _key;
    private Image _keyCap;    // 한 번 누르는 대상: 뼈 모서리 돌 테두리
    private Image _keyDisc;   // 길게 누르는 대상: 링 안쪽 어두운 원판
    private const float KeyFrameMultiplier = 7f;   // HUD_KeyFrame(9-slice 96) ÷ 7 ≈ 14px
    private const float KeyDiscSize = 62f;         // 게이지 띠(반지름 0.66) 안쪽에 맞춘다
    private static readonly Color KeyDiscColor = new Color(0.11f, 0.10f, 0.10f, 0.95f);
    private RectTransform _ringRoot;
    private Image _ringFill;
    private RectTransform _label;
    private Text _labelText;

    private Camera _camera;
    private GameObject _controlled;
    private PlayerInteraction _interaction;
    private Transform _target;
    private float _alpha;
    private float _lastProgress;
    private float _completeFlash;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (FindFirstObjectByType<UI_InteractionPrompt>() != null)
        {
            return;
        }

        var go = new GameObject(nameof(UI_InteractionPrompt));
        DontDestroyOnLoad(go);
        go.AddComponent<UI_InteractionPrompt>();
    }

    private void Awake()
    {
        Build();
        SetAlpha(0f);
    }

    private void OnDestroy()
    {
        foreach (Object owned in _owned)
        {
            Destroy(owned);
        }
    }

    private void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        PlayerInteraction interaction = GetInteraction();
        IInteractable target = interaction != null ? interaction.CurrentTarget : null;
        Transform targetTransform = target != null ? interaction.TargetTransform : null;

        if (targetTransform != null)
        {
            if (targetTransform != _target)
            {
                _target = targetTransform;
                CollectAreas(_target);
                _alpha = 0f;
                _lastProgress = 0f;
            }

            UpdateContent(interaction, dt);
        }

        // 대상이 없어지면 마지막 자리에서 사라진다
        float goal = targetTransform != null ? 1f : 0f;
        _alpha = Mathf.MoveTowards(_alpha, goal, dt / FadeSeconds);
        if (_alpha <= 0f && targetTransform == null)
        {
            _target = null;
        }

        SetAlpha(_alpha);
        if (_alpha > 0f && _target != null)
        {
            Place(interaction);
        }
    }

    private PlayerInteraction GetInteraction()
    {
        GameObject controlled = PartyControl.Controlled;
        if (controlled != _controlled)
        {
            _controlled = controlled;
            _interaction = controlled != null ? controlled.GetComponent<PlayerInteraction>() : null;
        }

        return _interaction;
    }

    private void UpdateContent(PlayerInteraction interaction, float dt)
    {
        _labelText.text = interaction.Prompt;
        float width = _labelText.preferredWidth + 36f;
        _label.sizeDelta = new Vector2(width, LabelHeight);

        bool hold = interaction.HoldSeconds > 0f;
        float progress = hold ? interaction.HoldProgress : 0f;
        _ringRoot.gameObject.SetActive(hold);
        _keyCap.gameObject.SetActive(!hold);
        _keyDisc.gameObject.SetActive(hold);
        _ringFill.fillAmount = progress;

        // 다 채우는 순간 링이 밝게 번쩍인다
        if (progress >= 0.999f && _lastProgress < 0.999f)
        {
            _completeFlash = 1f;
        }

        _completeFlash = Mathf.MoveTowards(_completeFlash, 0f, dt * 4f);
        _ringFill.color = Color.Lerp(RingFill, RingFull, _completeFlash);
        _lastProgress = progress;
        PlayHoldTick(progress, interaction.transform.position);

        // 누르는 동안 키가 살짝 눌려 들어간다
        float pressed = progress > 0f ? 0.92f : 1f;
        float scale = Mathf.Lerp(PopScale, 1f, 1f - (1f - _alpha) * (1f - _alpha));
        _root.localScale = Vector3.one * scale;
        _key.localScale = Vector3.one * Mathf.MoveTowards(_key.localScale.x, pressed, dt * 3f);
    }

    // 11/30 소리: 길게 누르는 동안 게이지가 1/3 찰 때마다 삐걱, 갈수록 조금 높게 (누르는 시간이 대상마다 달라도 칸 수는 같다).
    // 다 채운 순간은 감옥·레버·벽이 자기 소리를 낸다
    private const int HoldTickCount = 3;
    private int _holdStep = -1;

    private void PlayHoldTick(float progress, Vector3 position)
    {
        if (progress <= 0f)
        {
            _holdStep = -1;
            return;
        }

        int step = Mathf.Min(HoldTickCount - 1, Mathf.FloorToInt(progress * HoldTickCount));
        if (step > _holdStep && progress < 0.999f)
        {
            _holdStep = step;
            float pitch = 1f + 0.09f * step;
            SoundManager.PlayTuned(SoundId.UI_HoldTick, position, null, pitch, 1f);
        }
    }

    // ── 위치 ──

    // 대상 아래의 상호작용 영역(Interactable 레이어 트리거). 감옥처럼 대상 원점과 영역이 떨어져 있는 경우를 위해 영역 위에 띄운다
    private void CollectAreas(Transform target)
    {
        _areas.Clear();
        foreach (Collider area in target.GetComponentsInChildren<Collider>(true))
        {
            if (area.isTrigger && area.gameObject.layer == GameLayers.Interactable)
            {
                _areas.Add(area);
            }
        }
    }

    private Vector3 Anchor(PlayerInteraction interaction)
    {
        Vector3 basePosition = _target.position;
        Vector3 from = interaction != null ? interaction.transform.position : basePosition;
        Collider nearest = null;
        float nearestDistance = float.PositiveInfinity;
        foreach (Collider area in _areas)
        {
            if (area == null || !area.enabled || !area.gameObject.activeInHierarchy)
            {
                continue;
            }

            float distance = (area.bounds.center - from).sqrMagnitude;
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearest = area;
            }
        }

        if (nearest == null)
        {
            return basePosition + Vector3.up * MinHeightAboveTarget;
        }

        Bounds bounds = nearest.bounds;
        float height = Mathf.Max(bounds.max.y + HeightAboveArea, basePosition.y + MinHeightAboveTarget);
        return new Vector3(bounds.center.x, height, bounds.center.z);
    }

    private void Place(PlayerInteraction interaction)
    {
        if (_camera == null || !_camera.isActiveAndEnabled)
        {
            _camera = Camera.main;
            if (_camera == null)
            {
                return;
            }
        }

        Vector3 screen = _camera.WorldToScreenPoint(Anchor(interaction));
        if (screen.z <= 0f)
        {
            _root.gameObject.SetActive(false);
            return;
        }

        _root.gameObject.SetActive(true);
        Camera canvasCamera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screen, canvasCamera, out Vector2 local))
        {
            return;
        }

        // 화면 밖으로 나가지 않게 가장자리 안쪽으로 붙인다
        Vector2 half = _canvasRect.rect.size * 0.5f - new Vector2(ScreenMargin + _label.sizeDelta.x * 0.5f, ScreenMargin);
        local.x = Mathf.Clamp(local.x, -half.x, half.x);
        local.y = Mathf.Clamp(local.y, -half.y, half.y);
        _root.anchoredPosition = local;
    }

    private void SetAlpha(float alpha)
    {
        _group.alpha = alpha;
        _canvas.enabled = alpha > 0f;
    }

    // ── UI 만들기 ──

    private void Build()
    {
        var canvasObject = new GameObject("InteractionPromptCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);
        _canvas = canvasObject.GetComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = CanvasSortingOrder;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = ReferenceResolution;
        scaler.matchWidthOrHeight = 0.5f;
        _canvasRect = (RectTransform)canvasObject.transform;

        _root = NewRect("Prompt", _canvasRect, Vector2.zero);
        _group = _root.gameObject.AddComponent<CanvasGroup>();
        _group.blocksRaycasts = false;
        _group.interactable = false;

        Font font = UIKit.Font;

        // 링 게이지 (길게 누르는 대상만): 어두운 바탕 링 위에 위쪽부터 시계 방향으로 채운다
        // 구슬 둘레와 같은 굵은 돌 링(HUD_KeyRing) 안쪽에 한 톤 게이지 띠가 찬다
        Sprite ring = Own(UI_StarShine.DrawSprite(256, FlatRingPixel));
        _ringRoot = NewRect("Ring", _root, new Vector2(RingSize, RingSize));
        Image track = NewImage("Track", _ringRoot, new Vector2(RingSize, RingSize), ring, RingTrack);
        track.type = Image.Type.Simple;
        _ringFill = NewImage("Fill", _ringRoot, new Vector2(RingSize, RingSize), ring, RingFill);
        _ringFill.type = Image.Type.Filled;
        _ringFill.fillMethod = Image.FillMethod.Radial360;
        _ringFill.fillOrigin = (int)Image.Origin360.Top;
        _ringFill.fillClockwise = true;
        _ringFill.fillAmount = 0f;
        Sprite stoneRing = Resources.Load<Sprite>("HUD_KeyRing");
        if (stoneRing != null)
        {
            NewImage("StoneRing", _ringRoot, Vector2.one * RingSize, stoneRing, Color.white);
        }

        // [F] 키: 미니맵·타이틀 메뉴 돌 테두리에서 모서리 뼈만 지운 그림 (속은 테두리의 어두운 바탕). 그림이 없으면 예전 금속 키캡
        // 길게 누르는 대상은 둥근 링 안이라 네모 대신 어두운 원판으로 바꾼다 (Refresh에서 고른다)
        Sprite stoneCap = Resources.Load<Sprite>("HUD_KeyFrame");
        Sprite keyCap = stoneCap != null ? stoneCap : Own(Sprite.Create(DrawKeyCap(64), new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(18f, 18f, 18f, 18f)));
        _key = NewRect("Key", _root, new Vector2(KeySize, KeySize));
        _keyCap = NewImage("Cap", _key, new Vector2(KeySize, KeySize), keyCap, Color.white);
        _keyCap.type = Image.Type.Sliced;
        if (stoneCap != null)
        {
            _keyCap.pixelsPerUnitMultiplier = KeyFrameMultiplier;
        }
        _keyDisc = NewImage("Disc", _key, Vector2.one * KeyDiscSize, Own(UI_StarShine.DrawSprite(128, DiscPixel)), KeyDiscColor);
        _keyDisc.gameObject.SetActive(false);
        Text keyText = NewText("F", _key, new Vector2(KeySize, KeySize), font, KeyFontSize, TextAnchor.MiddleCenter);
        keyText.text = "F";
        keyText.fontStyle = UIKit.Style(FontStyle.Bold);
        // 두꺼운 외곽선은 글자가 두 겹으로 번져 보여서, 새긴 듯한 얕은 그림자로 바꾼다
        Destroy(keyText.GetComponent<Outline>());
        Shadow engrave = keyText.gameObject.AddComponent<Shadow>();
        engrave.effectColor = new Color(0f, 0f, 0f, 0.85f);
        engrave.effectDistance = new Vector2(1.5f, -1.5f);

        // 문구: 키 오른쪽 반투명 띠
        Sprite pill = Own(Sprite.Create(DrawPill(64), new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(24f, 24f, 24f, 24f)));
        _label = NewRect("Label", _root, new Vector2(160f, LabelHeight));
        _label.pivot = new Vector2(0f, 0.5f);
        _label.anchoredPosition = new Vector2(RingSize * 0.5f + LabelGap, 0f);
        _label.SetAsFirstSibling();
        Image labelImage = NewImage("Back", _label, Vector2.zero, pill, LabelFill);
        labelImage.type = Image.Type.Sliced;
        Stretch(labelImage.rectTransform);
        _labelText = NewText("Text", _label, Vector2.zero, font, FontSize, TextAnchor.MiddleCenter);
        Stretch(_labelText.rectTransform);
        _labelText.horizontalOverflow = HorizontalWrapMode.Overflow;
        _labelText.verticalOverflow = VerticalWrapMode.Overflow;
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

    private static Text NewText(string objectName, Transform parent, Vector2 size, Font font, float fontSize, TextAnchor alignment)
    {
        RectTransform rect = NewRect(objectName, parent, size);
        Text text = rect.gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = Mathf.RoundToInt(fontSize);
        text.alignment = alignment;
        text.color = new Color(0.96f, 0.94f, 0.88f);
        text.raycastTarget = false;
        Outline outline = rect.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
        outline.effectDistance = new Vector2(2f, -2f);
        return text;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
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

    // ── 그림 그리기 ──

    private static Texture2D NewTexture(int size, Color[] pixels)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave,
        };
        texture.SetPixels(pixels);
        texture.Apply(false);
        return texture;
    }

    // 둥근 칸: 어두운 속, 위가 밝고 아래가 어두운 은빛 테두리, 안쪽 아래 그림자
    // 돌 링(HUD_KeyRing 띠 반지름 0.82~0.985) 바로 안쪽 게이지 띠. 돌 링 밑으로 조금 들어가 틈이 안 보이게 0.84까지. 명암 없이 흰색 (색은 Image가 칠한다)
    private static Color FlatRingPixel(float x, float y)
    {
        float radius = Mathf.Sqrt(x * x + y * y);
        return new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Min(radius - 0.66f, 0.84f - radius) * 200f));
    }

    // 가장자리만 부드럽게 흐린 흰 원판 (색은 Image가 칠한다)
    private static Color DiscPixel(float x, float y)
    {
        float edge = 1f - Mathf.Sqrt(x * x + y * y);
        return new Color(1f, 1f, 1f, Mathf.Clamp01(edge * 40f));
    }

    internal static Texture2D DrawKeyCap(int size)
    {
        var pixels = new Color[size * size];
        const float radius = 8f;
        const float border = 4f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f);
                float d = RoundedBox(p, new Vector2(size * 0.5f - 1f, size * 0.5f - 1f), radius);
                float coverage = Mathf.Clamp01(0.5f - d);
                if (coverage <= 0f)
                {
                    continue;
                }

                float height = (y + 0.5f) / size;
                Color color;
                if (d > -border)
                {
                    float shine = Mathf.Lerp(0.45f, 0.85f, height);
                    color = new Color(shine, shine, shine * 1.04f) * (d > -1.2f ? 0.55f : 1f);
                }
                else
                {
                    color = Color.Lerp(KeyFill * 0.8f, KeyFill * 1.25f, height);
                }

                float grain = Mathf.PerlinNoise(x * 0.32f + 9f, y * 0.28f + 13f);
                color *= Mathf.Lerp(0.77f, 1.08f, grain);
                color.a = coverage * (d > -border ? 1f : KeyFill.a);
                pixels[y * size + x] = color;
            }
        }

        return NewTexture(size, pixels);
    }

    internal static Texture2D DrawPill(int size)
    {
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f);
                float d = RoundedBox(p, new Vector2(size * 0.5f - 1f, size * 0.5f - 1f), 7f);
                pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d));
            }
        }

        return NewTexture(size, pixels);
    }

    private static float RoundedBox(Vector2 p, Vector2 half, float radius)
    {
        Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - half + Vector2.one * radius;
        return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
    }
}
