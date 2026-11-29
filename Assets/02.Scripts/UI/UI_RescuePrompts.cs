using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 적(Rogue)에게 붙잡힌 동료의 F 구출 안내를 멀리서도 보여 준다 (JU42, 11/25).
/// 가까이 가야 뜨는 상호작용 안내(UI_InteractionPrompt)와 같은 모양([F] 키 + "가까이 가서 구출" 띠)을, 붙잡힌 동료가 화면 안에 있는 동안
/// 머리 위에 띄운다. 화면 밖으로 나가면 숨긴다. 가까이 가서 상호작용 안내가 그 동료를 가리키면 겹치지 않게 이쪽은 숨긴다.
/// 동료 목록은 Party.Members를 직접 돈다. 스스로 생기고 캔버스·그림을 코드로 만든다 (그림은 UI_InteractionPrompt의 것을 같이 쓴다).
/// 크기·색은 UI_InteractionPrompt와 같은 연출 값이다.
/// </summary>
public sealed class UI_RescuePrompts : MonoBehaviour
{
    // ── 연출 값 (UI_InteractionPrompt와 같게 둔다, 1920×1080 기준 픽셀, m, 초) ──
    private const int CanvasSortingOrder = 4;                 // 상호작용 안내(5) 바로 아래
    private static readonly Vector2 ReferenceResolution = new(1920f, 1080f);
    private const float KeySize = 60f;
    private const float RingSize = 92f;
    private const float LabelHeight = 44f;
    private const float LabelGap = 10f;
    private const float FontSize = 28f;
    private const float KeyFontSize = 34f;
    private const float HeightAboveVictim = 1.8f;             // 구출 지점(몸 위 0.4m, 반지름 0.9m) 꼭대기 + 0.5m와 같은 높이
    private const float FadeSeconds = 0.12f;
    private const float PromptMatchDistance = 1.5f;           // 상호작용 안내가 가리키는 구출 지점과 이 거리 안이면 같은 동료
    // 11/29 (송재현): 멀리서는 "가까이 가서 구출", 구출 가능한 거리에 들어가면 이 안내는 숨고 상호작용 안내가 "구출"로 뜬다
    private const string Label = "가까이 가서 구출";

    private static readonly Color LabelFill = new(0.05f, 0.05f, 0.07f, 0.72f);

    private readonly List<Object> _owned = new();
    private readonly Dictionary<GameObject, UI_PromptView> _prompts = new();
    private readonly List<GameObject> _stale = new();

    private Canvas _canvas;
    private RectTransform _canvasRect;
    private Sprite _keyCap;
    private Sprite _pill;
    private Font _font;
    private Camera _camera;
    private GameObject _interactionOwner;
    private PlayerInteraction _interaction;

    private sealed class UI_PromptView
    {
        public RectTransform Root;
        public CanvasGroup Group;
        public float Alpha;
        public bool Seen;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (FindFirstObjectByType<UI_RescuePrompts>() != null)
        {
            return;
        }

        var go = new GameObject(nameof(UI_RescuePrompts));
        DontDestroyOnLoad(go);
        go.AddComponent<UI_RescuePrompts>();
    }

    private void Awake()
    {
        BuildCanvas();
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
        if (_camera == null || !_camera.isActiveAndEnabled)
        {
            _camera = Camera.main;
            if (_camera == null)
            {
                return;
            }
        }

        float dt = Time.unscaledDeltaTime;
        Transform prompted = PromptedRescueTarget();
        GameObject controlled = PartyControl.Controlled;

        foreach (UI_PromptView prompt in _prompts.Values)
        {
            prompt.Seen = false;
        }

        foreach (PartyMember member in Party.Members)
        {
            GameObject victim = member.Object;
            if (victim == null || victim == controlled || member.Status == null || !member.Status.Has(StatusType.Grabbed)
                || (member.Health != null && !member.Health.IsAlive))
            {
                continue;
            }

            Vector3 screen = _camera.WorldToScreenPoint(victim.transform.position + Vector3.up * HeightAboveVictim);
            bool onScreen = screen.z > 0f && screen.x >= 0f && screen.x <= Screen.width && screen.y >= 0f && screen.y <= Screen.height;
            bool nearPrompt = prompted != null && (prompted.position - victim.transform.position).sqrMagnitude <= PromptMatchDistance * PromptMatchDistance;
            if (!_prompts.TryGetValue(victim, out UI_PromptView prompt))
            {
                prompt = CreatePrompt(victim.name);
                _prompts.Add(victim, prompt);
            }

            prompt.Seen = true;
            Fade(prompt, onScreen && !nearPrompt, dt);
            if (onScreen && RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screen, null, out Vector2 local))
            {
                prompt.Root.anchoredPosition = local;
            }
        }

        // 풀렸거나 사라진 동료의 안내는 사라지게 한다
        _stale.Clear();
        foreach (KeyValuePair<GameObject, UI_PromptView> pair in _prompts)
        {
            if (!pair.Value.Seen)
            {
                Fade(pair.Value, false, dt);
                if (pair.Key == null && pair.Value.Alpha <= 0f)
                {
                    _stale.Add(pair.Key);
                }
            }
        }

        foreach (GameObject key in _stale)
        {
            Destroy(_prompts[key].Root.gameObject);
            _prompts.Remove(key);
        }
    }

    private static void Fade(UI_PromptView prompt, bool show, float dt)
    {
        prompt.Alpha = Mathf.MoveTowards(prompt.Alpha, show ? 1f : 0f, dt / FadeSeconds);
        prompt.Group.alpha = prompt.Alpha;
        bool active = prompt.Alpha > 0f;
        if (prompt.Root.gameObject.activeSelf != active)
        {
            prompt.Root.gameObject.SetActive(active);
        }
    }

    // 조종 캐릭터의 상호작용 안내가 지금 가리키는 구출 지점 (붙잡힌 동료를 따라다닌다). 없으면 null
    private Transform PromptedRescueTarget()
    {
        GameObject controlled = PartyControl.Controlled;
        if (controlled != _interactionOwner)
        {
            _interactionOwner = controlled;
            _interaction = controlled != null ? controlled.GetComponent<PlayerInteraction>() : null;
        }

        return _interaction != null && _interaction.CurrentTarget is BoneBreaker.Enemy.RescuePoint ? _interaction.TargetTransform : null;
    }

    // ── UI 만들기 (UI_InteractionPrompt와 같은 배치: [F] 키 가운데, 오른쪽에 문구 띠) ──

    private void BuildCanvas()
    {
        var canvasObject = new GameObject("RescuePromptCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);
        _canvas = canvasObject.GetComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = CanvasSortingOrder;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = ReferenceResolution;
        scaler.matchWidthOrHeight = 0.5f;
        _canvasRect = (RectTransform)canvasObject.transform;

        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _keyCap = Own(Sprite.Create(UI_InteractionPrompt.DrawKeyCap(64), new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(18f, 18f, 18f, 18f)));
        _pill = Own(Sprite.Create(UI_InteractionPrompt.DrawPill(64), new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(24f, 24f, 24f, 24f)));
    }

    private UI_PromptView CreatePrompt(string victimName)
    {
        RectTransform root = NewRect("RescuePrompt_" + victimName, _canvasRect, Vector2.zero);
        CanvasGroup group = root.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        // 문구 띠 (키 오른쪽)
        RectTransform label = NewRect("Label", root, new Vector2(160f, LabelHeight));
        label.pivot = new Vector2(0f, 0.5f);
        label.anchoredPosition = new Vector2(RingSize * 0.5f + LabelGap, 0f);
        Image back = NewImage("Back", label, Vector2.zero, _pill, LabelFill);
        back.type = Image.Type.Sliced;
        Stretch(back.rectTransform);
        Text text = NewText("Text", label, Vector2.zero, FontSize);
        Stretch(text.rectTransform);
        text.text = Label;
        label.sizeDelta = new Vector2(text.preferredWidth + 36f, LabelHeight);

        // [F] 키
        RectTransform key = NewRect("Key", root, new Vector2(KeySize, KeySize));
        Image cap = NewImage("Cap", key, new Vector2(KeySize, KeySize), _keyCap, Color.white);
        cap.type = Image.Type.Sliced;
        Text keyText = NewText("F", key, new Vector2(KeySize, KeySize), KeyFontSize);
        keyText.text = "F";
        keyText.fontStyle = FontStyle.Bold;

        root.gameObject.SetActive(false);
        return new UI_PromptView { Root = root, Group = group };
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

    private Text NewText(string objectName, Transform parent, Vector2 size, float fontSize)
    {
        RectTransform rect = NewRect(objectName, parent, size);
        Text text = rect.gameObject.AddComponent<Text>();
        text.font = _font;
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
}
