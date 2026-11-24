using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 처음 플레이할 때 한 번만 나오는 조작 키·화면 안내. 따로 화면을 만들지 않고 HUD 캔버스 위에 팝업을 차례로 띄운다.
/// 단계마다 화면을 어둡게 하고 설명하는 HUD(체력 바, 스킬 칸 등)만 밝게 남겨 금색 테두리를 두른다.
/// 안내 중에는 게임을 멈춘다(TimeControl). 클릭이나 Enter로 다음 단계, Esc로 건너뛴다. Space는 회피 키라 쓰지 않는다.
/// 끝까지 보거나 건너뛰면 PlayerPrefs(TutorialData.SeenKey)에 기록해 다음 플레이부터는 나오지 않는다.
/// HUD_Canvas 안에 붙인다. 팝업은 같은 캔버스 아래 정렬 순서만 올린 하위 캔버스에 코드로 만든다 (따로 넣을 에셋 없음).
/// 단계 내용은 TutorialData(06.ScriptableObjects/UI/TutorialData)에서 읽는다.
/// </summary>
public class UI_Tutorial : MonoBehaviour
{
    // ---- 연출 파라미터 (게임플레이 수치 아님)
    // 씬이 열리고 카메라가 자리를 잡은 뒤 띄우기까지 기다리는 실제 시간 (초)
    private const float StartDelaySeconds = 0.8f;
    // 카메라가 한 프레임에 이보다 덜 움직이면 자리를 잡았다고 본다 (m). 그래도 이 시간이 지나면 연다 (초)
    private const float CameraSettleDistance = 0.005f;
    private const float MaxCameraWaitSeconds = 4f;
    private const float FadeSeconds = 0.2f;
    // 단계가 바뀐 직후 입력을 받지 않는 시간. 연타로 두 단계를 한꺼번에 넘기지 않게 한다
    private const float InputLockSeconds = 0.2f;
    private const float SlideDistance = 20f;
    private const float PulseSpeed = 5f;
    private const float KeyPressInterval = 0.45f;
    private const int SortingOrder = 90; // HUD(10)·경험치(15)·부순 뼈(20) 위, 결과 화면(100) 아래
    private const float HolePadding = 10f;
    private const float PopupGap = 26f;
    private const float ScreenMargin = 24f;
    private const float Padding = 30f;
    private const float MinPanelWidth = 500f;
    private const int TitleSize = 28;
    private const int BodySize = 22;
    private const int KeySize = 22;
    private const int SmallSize = 18;
    private const float BodyLineSpacing = 1.15f;
    private const float KeyHeight = 44f;
    private const float KeyMinWidth = 50f;
    private const float KeyGap = 12f;
    private const float FooterHeight = 58f;
    private const float PlayerFallbackHeight = 2f;

    private static readonly Color DimColor = new(0.03f, 0.02f, 0.05f, 0.6f);
    private static readonly Color PanelColor = new(0.11f, 0.094f, 0.125f, 0.94f);
    private static readonly Color Gold = new(0.77f, 0.66f, 0.44f, 1f);
    private static readonly Color Cream = new(0.93f, 0.89f, 0.8f, 1f);
    private static readonly Color Muted = new(0.63f, 0.59f, 0.53f, 1f);
    private static readonly Color Accent = new(1f, 0.77f, 0.27f, 1f);
    private static readonly Color KeyCapColor = new(0.89f, 0.84f, 0.74f, 1f);
    private static readonly Color KeyBaseColor = new(0.35f, 0.31f, 0.26f, 1f);
    private static readonly Color KeyPressedColor = new(1f, 0.82f, 0.43f, 1f);
    private static readonly Color KeyTextColor = new(0.16f, 0.125f, 0.1f, 1f);
    private static readonly Color BadgeColor = new(0.27f, 0.235f, 0.19f, 0.8f);
    private static readonly Color ButtonColor = new(0.47f, 0.33f, 0.16f, 1f);

    [Tooltip("안내 단계 목록과 본 적 있는지 기억하는 키 (06.ScriptableObjects/UI/TutorialData)")]
    [SerializeField] private TutorialData _data;
    [Tooltip("비우면 Unity 기본 폰트(LegacyRuntime)")]
    [SerializeField] private Font _font;

    private static Sprite _roundSprite;
    private static Sprite _ringSprite;
    private static Sprite _holeSprite;

    private struct KeyCap
    {
        public RectTransform Cap;
        public Image Image;
        public float RestY;
    }

    private RectTransform _overlay;
    private CanvasGroup _group;
    private readonly Image[] _dims = new Image[4];
    private RectTransform _hole;
    private Image _holeOutline;
    private Image _holeGlow;
    private RectTransform _panel;
    private Text _title;
    private Text _badge;
    private RectTransform _badgeRect;
    private Text _body;
    private RectTransform _keyRow;
    private RectTransform _footer;
    private Text _skip;
    private Text _hint;
    private Text _buttonLabel;
    private RectTransform _button;
    private readonly List<KeyCap> _keys = new List<KeyCap>();

    // 단계 대상
    private Canvas _rootCanvas;
    private RectTransform _healthRect;
    private RectTransform _partyRect;
    private RectTransform _miniMapRect;
    private readonly List<RectTransform> _qerRects = new List<RectTransform>();
    private readonly List<RectTransform> _dodgeRects = new List<RectTransform>();
    private readonly List<RectTransform> _mouseRects = new List<RectTransform>();
    private Graphic[] _boneGraphics;
    private Graphic[] _expGraphics;

    private bool _running;
    private bool _closing;
    private int _index;
    private float _stepStartTime;
    private Vector2 _panelPosition;
    private Vector3 _lastCameraPosition;
    private bool _hasCameraSample;

    private void Start()
    {
        if (_data == null || _data.Steps == null || _data.Steps.Count == 0)
        {
            Debug.LogError($"[UI_Tutorial] {name}: TutorialData가 비어 있어 안내를 띄우지 않습니다.", this);
            enabled = false;
            return;
        }

        if (PlayerPrefs.GetInt(_data.SeenKey, 0) == 1)
        {
            enabled = false;
            return;
        }

        _rootCanvas = GetComponentInParent<Canvas>()?.rootCanvas;
        if (_rootCanvas == null)
        {
            Debug.LogError($"[UI_Tutorial] {name}: HUD 캔버스 안에 있지 않아 안내를 띄우지 않습니다.", this);
            enabled = false;
            return;
        }

        // 카메라가 자리를 잡을 때까지 실제 시간으로 기다렸다가 Update에서 연다
        _stepStartTime = Time.unscaledTime + StartDelaySeconds;
    }

    private void OnDisable()
    {
        if (_running || _closing)
        {
            TimeControl.Release(this);
            _running = false;
            _closing = false;
        }
    }

    private void Update()
    {
        if (_closing)
        {
            // 닫은 클릭이 같은 프레임에 공격으로 이어지지 않게, 한 프레임 뒤에 시간을 되돌린다
            _closing = false;
            TimeControl.Release(this);
            enabled = false;
            return;
        }

        if (!_running)
        {
            if (Time.unscaledTime >= _stepStartTime && (CameraSettled() || Time.unscaledTime >= _stepStartTime + MaxCameraWaitSeconds))
            {
                Open();
            }

            return;
        }

        float elapsed = Time.unscaledTime - _stepStartTime;
        Animate(elapsed);

        if (elapsed < InputLockSeconds)
        {
            return;
        }

        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            Close();
            return;
        }

        bool next = (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
                    || (mouse != null && mouse.leftButton.wasPressedThisFrame);
        if (next)
        {
            if (_index + 1 < _data.Steps.Count)
            {
                ShowStep(_index + 1);
            }
            else
            {
                Close();
            }
        }
    }

    // 시작할 때 카메라가 멀리서 플레이어 쪽으로 따라온다. 멈춘 채로 열면 카메라가 중간에 서 버리므로 다 따라온 뒤에 연다
    private bool CameraSettled()
    {
        Camera camera = Camera.main;
        if (camera == null)
        {
            return true;
        }

        Vector3 position = camera.transform.position;
        bool settled = _hasCameraSample && (position - _lastCameraPosition).sqrMagnitude < CameraSettleDistance * CameraSettleDistance;
        _lastCameraPosition = position;
        _hasCameraSample = true;
        return settled;
    }

    private void Open()
    {
        FindTargets();
        BuildOverlay();
        TimeControl.Set(this, 0f);
        _running = true;
        ShowStep(0);
    }

    private void Close()
    {
        PlayerPrefs.SetInt(_data.SeenKey, 1);
        PlayerPrefs.Save();
        _running = false;
        _closing = true;
        if (_overlay != null)
        {
            Destroy(_overlay.gameObject);
        }
    }

    [ContextMenu("안내 본 기록 지우기 (다음 플레이에 다시 나옴)")]
    private void ResetSeen()
    {
        if (_data != null)
        {
            PlayerPrefs.DeleteKey(_data.SeenKey);
            PlayerPrefs.Save();
        }
    }

    // ---- 대상 찾기 (안내를 열 때 한 번)

    private void FindTargets()
    {
        _healthRect = RectOf(_rootCanvas.GetComponentInChildren<UI_PlayerHealth>(true));
        _partyRect = RectOf(_rootCanvas.GetComponentInChildren<UI_Party>(true));
        _miniMapRect = RectOf(_rootCanvas.GetComponentInChildren<MinimapView>(true));

        foreach (UI_SkillSlot slot in _rootCanvas.GetComponentsInChildren<UI_SkillSlot>(true))
        {
            var rect = (RectTransform)slot.transform;
            switch (slot.Slot)
            {
                case SkillSlot.Q:
                case SkillSlot.E:
                case SkillSlot.R:
                    _qerRects.Add(rect);
                    break;
                case SkillSlot.Dodge:
                    _dodgeRects.Add(rect);
                    break;
                case SkillSlot.Basic:
                case SkillSlot.Heavy:
                    _mouseRects.Add(rect);
                    break;
            }
        }

        // 부순 뼈·경험치 바는 HUD 프리팹 밖에서 스스로 만든 캔버스에 그린다. 안내를 열 때 한 번만 찾는다
        BoneCounter bones = FindAnyObjectByType<BoneCounter>();
        _boneGraphics = bones != null && bones.HudRect != null ? bones.HudRect.GetComponentsInChildren<Graphic>() : null;
        ExpBarOverlay exp = FindAnyObjectByType<ExpBarOverlay>();
        _expGraphics = exp != null ? exp.GetComponentsInChildren<Graphic>() : null;
    }

    private static RectTransform RectOf(Component component)
    {
        return component != null ? component.transform as RectTransform : null;
    }

    // 대상의 화면 영역 (오버레이 로컬 좌표). 찾지 못했거나 보이지 않으면 false
    private bool TryGetTargetRect(TutorialTarget target, out Rect rect)
    {
        var bounds = new ScreenBounds();
        switch (target)
        {
            case TutorialTarget.Player:
                AddPlayer(ref bounds);
                break;
            case TutorialTarget.Health:
                bounds.Add(_healthRect);
                break;
            case TutorialTarget.BoneCounter:
                bounds.Add(_boneGraphics);
                break;
            case TutorialTarget.ExpBar:
                bounds.Add(_expGraphics);
                break;
            case TutorialTarget.MiniMap:
                bounds.Add(_miniMapRect);
                break;
            case TutorialTarget.Party:
                bounds.Add(_partyRect);
                break;
            case TutorialTarget.SkillQER:
                bounds.Add(_qerRects);
                break;
            case TutorialTarget.SkillDodge:
                bounds.Add(_dodgeRects);
                break;
            case TutorialTarget.SkillMouse:
                bounds.Add(_mouseRects);
                break;
        }

        if (!bounds.Valid)
        {
            rect = default;
            return false;
        }

        RectTransformUtility.ScreenPointToLocalPointInRectangle(_overlay, bounds.Min, null, out Vector2 min);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(_overlay, bounds.Max, null, out Vector2 max);
        rect = Rect.MinMaxRect(min.x - HolePadding, min.y - HolePadding, max.x + HolePadding, max.y + HolePadding);
        return true;
    }

    private static void AddPlayer(ref ScreenBounds bounds)
    {
        Camera camera = Camera.main;
        if (!Party.HasPlayer || camera == null)
        {
            return;
        }

        GameObject player = Party.Player.Object;
        Bounds world = player.TryGetComponent(out Collider collider)
            ? collider.bounds
            : new Bounds(player.transform.position + Vector3.up * PlayerFallbackHeight * 0.5f, new Vector3(1f, PlayerFallbackHeight, 1f));
        Vector3 c = world.center;
        Vector3 e = world.extents;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3(c.x + ((i & 1) == 0 ? -e.x : e.x), c.y + ((i & 2) == 0 ? -e.y : e.y), c.z + ((i & 4) == 0 ? -e.z : e.z));
            Vector3 screen = camera.WorldToScreenPoint(corner);
            if (screen.z > 0f)
            {
                bounds.Add(screen);
            }
        }
    }

    // 여러 UI 요소를 감싸는 화면 좌표 사각형
    private struct ScreenBounds
    {
        public Vector2 Min;
        public Vector2 Max;
        public bool Valid;

        public void Add(Vector2 point)
        {
            Min = Valid ? Vector2.Min(Min, point) : point;
            Max = Valid ? Vector2.Max(Max, point) : point;
            Valid = true;
        }

        public void Add(RectTransform rect)
        {
            if (rect == null || !rect.gameObject.activeInHierarchy)
            {
                return;
            }

            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            foreach (Vector3 corner in corners)
            {
                Add(RectTransformUtility.WorldToScreenPoint(null, corner));
            }
        }

        public void Add(List<RectTransform> rects)
        {
            foreach (RectTransform rect in rects)
            {
                Add(rect);
            }
        }

        // 글자는 칸 전체가 아니라 실제 글자 폭만 감싼다 (부순 뼈 글자 칸이 글자보다 넓다)
        public void Add(Graphic[] graphics)
        {
            if (graphics == null)
            {
                return;
            }

            var corners = new Vector3[4];
            foreach (Graphic graphic in graphics)
            {
                if (graphic == null || !graphic.isActiveAndEnabled)
                {
                    continue;
                }

                graphic.rectTransform.GetWorldCorners(corners);
                Vector2 min = RectTransformUtility.WorldToScreenPoint(null, corners[0]);
                Vector2 max = RectTransformUtility.WorldToScreenPoint(null, corners[2]);
                if (graphic is Text text)
                {
                    float scale = graphic.rectTransform.lossyScale.x;
                    float width = Mathf.Min(max.x - min.x, text.preferredWidth * scale);
                    float height = Mathf.Min(max.y - min.y, text.preferredHeight * scale);
                    float x = TextAnchorX(text.alignment, min.x, max.x, width);
                    float y = TextAnchorY(text.alignment, min.y, max.y, height);
                    min = new Vector2(x, y);
                    max = new Vector2(x + width, y + height);
                }

                Add(min);
                Add(max);
            }
        }

        private static float TextAnchorX(TextAnchor anchor, float left, float right, float width)
        {
            switch (anchor)
            {
                case TextAnchor.UpperLeft:
                case TextAnchor.MiddleLeft:
                case TextAnchor.LowerLeft:
                    return left;
                case TextAnchor.UpperRight:
                case TextAnchor.MiddleRight:
                case TextAnchor.LowerRight:
                    return right - width;
                default:
                    return (left + right - width) * 0.5f;
            }
        }

        private static float TextAnchorY(TextAnchor anchor, float bottom, float top, float height)
        {
            switch (anchor)
            {
                case TextAnchor.UpperLeft:
                case TextAnchor.UpperCenter:
                case TextAnchor.UpperRight:
                    return top - height;
                case TextAnchor.LowerLeft:
                case TextAnchor.LowerCenter:
                case TextAnchor.LowerRight:
                    return bottom;
                default:
                    return (bottom + top - height) * 0.5f;
            }
        }
    }

    // ---- 단계 표시

    private void ShowStep(int index)
    {
        _index = index;
        _stepStartTime = Time.unscaledTime;
        TutorialData.Step step = _data.Steps[index];
        bool last = index == _data.Steps.Count - 1;

        _title.text = step.Title;
        _badge.text = $"{index + 1} / {_data.Steps.Count}";
        _body.text = step.Body;
        _skip.gameObject.SetActive(!last);
        _buttonLabel.text = last ? "시작하기  ▶" : "다음  ▶";
        BuildKeys(step.Keys);

        // 팝업 크기: 제목·설명·키 줄 중 가장 넓은 것에 맞춘다
        float badgeWidth = _badge.preferredWidth + 20f;
        _badgeRect.sizeDelta = new Vector2(badgeWidth, 28f);
        float keysWidth = 0f;
        foreach (KeyCap key in _keys)
        {
            keysWidth += key.Cap.sizeDelta.x + KeyGap;
        }

        float contentWidth = Mathf.Max(MinPanelWidth, _title.preferredWidth + badgeWidth + 24f, _body.preferredWidth, keysWidth);
        float bodyHeight = _body.preferredHeight;
        float height = Padding + 36f + 14f + bodyHeight + (_keys.Count > 0 ? 18f + KeyHeight + 4f : 0f) + 18f + FooterHeight;
        float width = contentWidth + Padding * 2f;
        _panel.sizeDelta = new Vector2(width, height);

        float y = -Padding;
        Place(_title.rectTransform, Padding, y, contentWidth, 36f);
        _badgeRect.anchoredPosition = new Vector2(-Padding, y - 4f);
        y -= 36f + 14f;
        Place(_body.rectTransform, Padding, y, contentWidth, bodyHeight);
        y -= bodyHeight;
        if (_keys.Count > 0)
        {
            y -= 18f;
            Place(_keyRow, Padding, y, contentWidth, KeyHeight + 4f);
        }

        _keyRow.gameObject.SetActive(_keys.Count > 0);

        // 대상 영역과 팝업 위치
        bool hasTarget = TryGetTargetRect(step.Target, out Rect target);
        SetHole(hasTarget, target);
        _panelPosition = PanelPosition(step.Placement, hasTarget, target, _panel.sizeDelta);
        Animate(0f);
    }

    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private void BuildKeys(string[] keys)
    {
        foreach (KeyCap key in _keys)
        {
            Destroy(key.Cap.parent.gameObject);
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

            RectTransform root = new GameObject("Key_" + label, typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(_keyRow, false);

            Text measure = CreateText("Label", root, label, KeySize, FontStyle.Bold, KeyTextColor, TextAnchor.MiddleCenter);
            float width = Mathf.Max(KeyMinWidth, measure.preferredWidth + 28f);
            Place(root, x, 0f, width, KeyHeight + 4f);

            Image baseImage = CreateImage("Base", root, _roundSprite, KeyBaseColor);
            Place(baseImage.rectTransform, 0f, -4f, width, KeyHeight);
            Image cap = CreateImage("Cap", root, _roundSprite, KeyCapColor);
            Place(cap.rectTransform, 0f, 0f, width, KeyHeight);
            measure.transform.SetParent(cap.transform, false);
            Stretch(measure.rectTransform);

            _keys.Add(new KeyCap { Cap = cap.rectTransform, Image = cap, RestY = 0f });
            x += width + KeyGap;
        }
    }

    private void SetHole(bool visible, Rect hole)
    {
        Vector2 size = _overlay.rect.size;
        float left = -size.x * 0.5f;
        float right = size.x * 0.5f;
        float bottom = -size.y * 0.5f;
        float top = size.y * 0.5f;

        if (!visible)
        {
            SetDim(_dims[0], left, bottom, right, top);
            for (int i = 1; i < _dims.Length; i++)
            {
                _dims[i].enabled = false;
            }

            _hole.gameObject.SetActive(false);
            return;
        }

        SetDim(_dims[0], left, hole.yMax, right, top);
        SetDim(_dims[1], left, bottom, right, hole.yMin);
        SetDim(_dims[2], left, hole.yMin, hole.xMin, hole.yMax);
        SetDim(_dims[3], hole.xMax, hole.yMin, right, hole.yMax);
        _hole.gameObject.SetActive(true);
        _hole.anchoredPosition = hole.center;
        _hole.sizeDelta = hole.size;
    }

    private static void SetDim(Image image, float xMin, float yMin, float xMax, float yMax)
    {
        image.enabled = xMax > xMin && yMax > yMin;
        RectTransform rect = image.rectTransform;
        rect.anchoredPosition = new Vector2((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f);
        rect.sizeDelta = new Vector2(xMax - xMin, yMax - yMin);
    }

    private Vector2 PanelPosition(TutorialPlacement placement, bool hasTarget, Rect target, Vector2 panel)
    {
        Vector2 position = Vector2.zero;
        if (hasTarget)
        {
            if (placement == TutorialPlacement.Auto)
            {
                placement = target.center.y < 0f ? TutorialPlacement.Above : TutorialPlacement.Below;
            }

            switch (placement)
            {
                case TutorialPlacement.Above:
                    position = new Vector2(target.center.x, target.yMax + PopupGap + panel.y * 0.5f);
                    break;
                case TutorialPlacement.Below:
                    position = new Vector2(target.center.x, target.yMin - PopupGap - panel.y * 0.5f);
                    break;
                case TutorialPlacement.Left:
                    position = new Vector2(target.xMin - PopupGap - panel.x * 0.5f, target.center.y);
                    break;
                case TutorialPlacement.Right:
                    position = new Vector2(target.xMax + PopupGap + panel.x * 0.5f, target.center.y);
                    break;
            }
        }

        // 화면 밖으로 나가지 않게
        Vector2 half = _overlay.rect.size * 0.5f - panel * 0.5f - Vector2.one * ScreenMargin;
        position.x = Mathf.Clamp(position.x, -Mathf.Max(0f, half.x), Mathf.Max(0f, half.x));
        position.y = Mathf.Clamp(position.y, -Mathf.Max(0f, half.y), Mathf.Max(0f, half.y));
        return position;
    }

    private void Animate(float elapsed)
    {
        float t = Mathf.Clamp01(elapsed / FadeSeconds);
        float eased = 1f - (1f - t) * (1f - t);
        _group.alpha = eased;
        _panel.anchoredPosition = _panelPosition + Vector2.down * (SlideDistance * (1f - eased));

        float pulse = 0.55f + 0.45f * Mathf.Sin(elapsed * PulseSpeed);
        _holeOutline.color = new Color(Accent.r, Accent.g, Accent.b, pulse);
        _holeGlow.color = new Color(Accent.r, Accent.g, Accent.b, 0.35f * pulse);

        // 키가 차례로 눌리는 연출. 한 바퀴 돈 뒤 한 박자 쉰다
        int pressed = _keys.Count > 0 ? Mathf.FloorToInt(elapsed / KeyPressInterval) % (_keys.Count + 1) : -1;
        for (int i = 0; i < _keys.Count; i++)
        {
            bool down = i == pressed;
            KeyCap key = _keys[i];
            key.Image.color = down ? KeyPressedColor : KeyCapColor;
            Vector2 position = key.Cap.anchoredPosition;
            position.y = key.RestY - (down ? 4f : 0f);
            key.Cap.anchoredPosition = position;
        }
    }

    // ---- 화면 구성 (안내를 열 때 한 번)

    private void BuildOverlay()
    {
        CreateSprites();

        var overlayObject = new GameObject("TutorialOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        _overlay = overlayObject.GetComponent<RectTransform>();
        _overlay.SetParent(_rootCanvas.transform, false);
        Stretch(_overlay);
        Canvas canvas = overlayObject.GetComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = SortingOrder;
        _group = overlayObject.GetComponent<CanvasGroup>();
        _group.blocksRaycasts = false;
        _group.interactable = false;

        for (int i = 0; i < _dims.Length; i++)
        {
            _dims[i] = CreateImage("Dim", _overlay, null, DimColor);
            Center(_dims[i].rectTransform);
        }

        _hole = new GameObject("Hole", typeof(RectTransform)).GetComponent<RectTransform>();
        _hole.SetParent(_overlay, false);
        Center(_hole);
        Image corners = CreateImage("Corners", _hole, _holeSprite, DimColor);
        corners.fillCenter = false;
        Stretch(corners.rectTransform);
        _holeGlow = CreateImage("Glow", _hole, _ringSprite, Accent);
        Stretch(_holeGlow.rectTransform, -4f);
        _holeOutline = CreateImage("Outline", _hole, _ringSprite, Accent);
        Stretch(_holeOutline.rectTransform);

        Image panel = CreateImage("Popup", _overlay, _roundSprite, PanelColor);
        _panel = panel.rectTransform;
        Center(_panel);
        Image border = CreateImage("Border", _panel, _ringSprite, Gold);
        Stretch(border.rectTransform);

        _title = CreateText("Title", _panel, "", TitleSize, FontStyle.Bold, Accent, TextAnchor.UpperLeft);

        Image badge = CreateImage("Badge", _panel, _roundSprite, BadgeColor);
        _badgeRect = badge.rectTransform;
        _badgeRect.anchorMin = _badgeRect.anchorMax = new Vector2(1f, 1f);
        _badgeRect.pivot = new Vector2(1f, 1f);
        _badge = CreateText("Text", _badgeRect, "", SmallSize, FontStyle.Bold, Cream, TextAnchor.MiddleCenter);
        Stretch(_badge.rectTransform);

        _body = CreateText("Body", _panel, "", BodySize, FontStyle.Normal, Cream, TextAnchor.UpperLeft);
        _body.lineSpacing = BodyLineSpacing;

        _keyRow = new GameObject("Keys", typeof(RectTransform)).GetComponent<RectTransform>();
        _keyRow.SetParent(_panel, false);

        // 아래 줄: 구분선, 건너뛰기, 다음 버튼
        _footer = new GameObject("Footer", typeof(RectTransform)).GetComponent<RectTransform>();
        _footer.SetParent(_panel, false);
        _footer.anchorMin = new Vector2(0f, 0f);
        _footer.anchorMax = new Vector2(1f, 0f);
        _footer.pivot = new Vector2(0.5f, 0f);
        _footer.anchoredPosition = Vector2.zero;
        _footer.sizeDelta = new Vector2(0f, FooterHeight);

        Image line = CreateImage("Line", _footer, null, new Color(Gold.r, Gold.g, Gold.b, 0.35f));
        RectTransform lineRect = line.rectTransform;
        lineRect.anchorMin = new Vector2(0f, 1f);
        lineRect.anchorMax = new Vector2(1f, 1f);
        lineRect.pivot = new Vector2(0.5f, 1f);
        lineRect.anchoredPosition = Vector2.zero;
        lineRect.sizeDelta = new Vector2(-Padding, 1.5f);

        _skip = CreateText("Skip", _footer, "Esc   건너뛰기", SmallSize, FontStyle.Normal, Muted, TextAnchor.MiddleLeft);
        RectTransform skipRect = _skip.rectTransform;
        skipRect.anchorMin = new Vector2(0f, 0f);
        skipRect.anchorMax = new Vector2(0.5f, 1f);
        skipRect.offsetMin = new Vector2(Padding, 0f);
        skipRect.offsetMax = Vector2.zero;

        Image button = CreateImage("Next", _footer, _roundSprite, ButtonColor);
        _button = button.rectTransform;
        _button.anchorMin = _button.anchorMax = new Vector2(1f, 0.5f);
        _button.pivot = new Vector2(1f, 0.5f);
        _button.anchoredPosition = new Vector2(-Padding * 0.7f, -2f);
        _button.sizeDelta = new Vector2(150f, 40f);
        Image buttonBorder = CreateImage("Border", _button, _ringSprite, Gold);
        Stretch(buttonBorder.rectTransform);
        _buttonLabel = CreateText("Label", _button, "", BodySize, FontStyle.Bold, Cream, TextAnchor.MiddleCenter);
        Stretch(_buttonLabel.rectTransform);

        _hint = CreateText("Hint", _footer, "클릭 / Enter", SmallSize, FontStyle.Normal, Muted, TextAnchor.MiddleRight);
        RectTransform hintRect = _hint.rectTransform;
        hintRect.anchorMin = hintRect.anchorMax = new Vector2(1f, 0.5f);
        hintRect.pivot = new Vector2(1f, 0.5f);
        hintRect.anchoredPosition = new Vector2(-Padding * 0.7f - 150f - 14f, -2f);
        hintRect.sizeDelta = new Vector2(200f, 40f);
    }

    private Image CreateImage(string objectName, Transform parent, Sprite sprite, Color color)
    {
        var imageObject = new GameObject(objectName, typeof(RectTransform), typeof(Image));
        imageObject.transform.SetParent(parent, false);
        Image image = imageObject.GetComponent<Image>();
        image.sprite = sprite;
        image.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private Text CreateText(string objectName, Transform parent, string value, int size, FontStyle style, Color color, TextAnchor alignment)
    {
        var textObject = new GameObject(objectName, typeof(RectTransform), typeof(Text));
        textObject.transform.SetParent(parent, false);
        Text text = textObject.GetComponent<Text>();
        text.font = _font != null ? _font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = size;
        text.fontStyle = style;
        text.color = color;
        text.alignment = alignment;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        text.text = value;
        return text;
    }

    private static void Stretch(RectTransform rect, float inset = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = new Vector2(inset, inset);
        rect.offsetMax = new Vector2(-inset, -inset);
    }

    private static void Center(RectTransform rect)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
    }

    // ---- 코드로 그리는 둥근 사각형 스프라이트 (9분할)

    private const int SpriteSize = 48;
    private const float SpriteRadius = 14f;
    private const float RingThickness = 2.5f;

    private static void CreateSprites()
    {
        if (_roundSprite != null)
        {
            return;
        }

        _roundSprite = MakeSprite("TutorialRound", d => Mathf.Clamp01(0.5f - d));
        _ringSprite = MakeSprite("TutorialRing", d => Mathf.Clamp01(RingThickness * 0.5f + 0.5f - Mathf.Abs(d + RingThickness * 0.5f)));
        _holeSprite = MakeSprite("TutorialHole", d => 1f - Mathf.Clamp01(0.5f - d));
    }

    private static Sprite MakeSprite(string spriteName, System.Func<float, float> alphaFromDistance)
    {
        var texture = new Texture2D(SpriteSize, SpriteSize, TextureFormat.RGBA32, false)
        {
            name = spriteName,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };

        float half = SpriteSize * 0.5f;
        var pixels = new Color32[SpriteSize * SpriteSize];
        for (int y = 0; y < SpriteSize; y++)
        {
            for (int x = 0; x < SpriteSize; x++)
            {
                // 둥근 사각형까지의 거리 (안쪽은 음수)
                float px = Mathf.Abs(x + 0.5f - half) - (half - SpriteRadius);
                float py = Mathf.Abs(y + 0.5f - half) - (half - SpriteRadius);
                float outside = new Vector2(Mathf.Max(px, 0f), Mathf.Max(py, 0f)).magnitude;
                float distance = outside + Mathf.Min(Mathf.Max(px, py), 0f) - SpriteRadius;
                byte alpha = (byte)(alphaFromDistance(distance) * 255f);
                pixels[y * SpriteSize + x] = new Color32(255, 255, 255, alpha);
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply();
        float border = SpriteRadius + 2f;
        return Sprite.Create(texture, new Rect(0f, 0f, SpriteSize, SpriteSize), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(border, border, border, border));
    }
}
