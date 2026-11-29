using BoneBreaker;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// HUD 스킬 칸 하나: 아이콘, 쿨타임 오버레이(위에서부터 시계 반대 방향으로 줄어듦), 남은 초,
/// 테두리를 따라 차오르는 쿨타임 게이지(위에서부터 시계 방향으로 채워지고, 다 차면 반짝이며 사라짐).
/// UI_SkillBar가 아이콘과 쿨타임 출처를 넣어 준다.
/// 11/23 개선 (코드로 덧붙임, 프리팹 그대로): 키 이름을 키캡 모양 판에 올리고(LMB → 좌클릭 등 한국어),
/// 충전이 여럿인 칸(회피 2회 등)은 오른쪽 아래에 남은 충전 수를 보여 준다. 충전이 남아 있으면 쿨타임이 돌아도 쓸 수 있으므로
/// 어둡게 덮지 않고 테두리 게이지만 채운다. 다 써서 못 쓸 때만 덮고 아이콘을 어둡게 한다. 다시 쓸 수 있게 되면 칸 뒤가 금색으로 번쩍인다.
/// 패시브 칸은 같은 자리에 중첩 수를 보여 준다 (광전사 투지, 쌍석궁 증오. 최대면 밝게). 중첩이 없는 패시브(메이지 여세)는 띄우지 않는다.
/// 11/28 (송재현): 아직 잠긴 Q·E·R 칸은 아이콘 위에 해금 레벨("Lv. N", SkillRules)을 띄운다. 열리면 사라진다.
/// 11/28 (송재현): 칸에 마우스를 올리면 칸 위에 이름·키·한두 줄 설명(UI_CharacterBook.Summary)을 띄우고, 클릭하면 Tab 책을 그 칸을 고른 채로 연다.
/// 설명 판은 모든 칸이 하나를 같이 쓴다 (HUD 맨 위 캔버스에 붙는다).
/// </summary>
public class UI_SkillSlot : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    // 마우스 설명 판 (연출 값, HUD 기준 px)
    private const float TipWidth = 340f;
    private const float TipGap = 14f;
    private const int TipTitleSize = 24;
    private const int TipBodySize = 20;
    private const int TipHintSize = 16;
    private static readonly Color TipFill = new(0.06f, 0.05f, 0.05f, 0.94f);
    private static readonly Color TipBorder = new(0.62f, 0.55f, 0.45f, 0.9f);
    private const int TipSortingOrder = 300;   // HUD·안내·미니맵 전체 지도(90)보다 앞
    private static readonly Vector3[] Corners = new Vector3[4];
    private static RectTransform _tip;
    private static Text _tipText;
    private static UI_SkillSlot _tipOwner;
    private ClassType? _classType;

    // 남은 시간이 이보다 짧으면 소수점 한 자리로 표시한다
    private const float DecimalThreshold = 1f;
    // 쿨타임이 끝난 순간 게이지가 반짝이는 연출 (실제 시간 초, 가장 커졌을 때의 배율)
    private const float ReadyFlashSeconds = 0.35f;
    private const float ReadyFlashScale = 1.18f;
    // 특성이 대기시간을 줄이거나 초기화한 순간 칸 뒤가 환하게 번쩍이고 그림이 살짝 튄다 (실제 시간 초, 가장 커졌을 때의 배율)
    private const float BoostFlashSeconds = 0.45f;
    private const float BoostIconScale = 1.2f;
    private const float UnlockFlashSeconds = 3f;
    private static readonly Color UnlockGold = new(1f, 0.84f, 0.2f);
    private ISkillBook _unlockBook;
    private bool _wasLocked;
    private float _unlockFlashUntil;
    private Image _unlockFrame;
    private Text _unlockLabel;
    // 잠긴 칸 위 해금 레벨 글자 (연출 값)
    private const int LockLevelFontSize = 20;
    private Text _lockLevelLabel;

    [SerializeField] private SkillSlot _slot;
    [SerializeField] private Image _icon;
    [SerializeField] private Image _cooldownFill;
    [Tooltip("쿨타임이 흐른 만큼 테두리를 따라 차오르는 원형 게이지 (Image Type = Filled, Radial 360. 없으면 비워 둠)")]
    [SerializeField] private Image _cooldownRing;
    [SerializeField] private Text _cooldownText;
    [Tooltip("패시브처럼 꺼진 상태를 어둡게 덮는 오브젝트 (없으면 비워 둠)")]
    [SerializeField] private GameObject _inactiveOverlay;

    // 키캡·충전 표시·준비 빛 (연출 값)
    private const int CooldownFontSize = 26;
    private const int KeyFontSize = 15;
    // 칸(76×76) 아래 끝에서 키 이름(글자·마우스 그림) 가운데까지의 거리
    private const float KeyRowCenterBelow = 14f;
    private const float MouseIconSize = 22f;
    private static readonly Color UltimateKeyColor = new(1f, 0.84f, 0.42f, 1f);
    private static readonly Color LockedIconColor = new(0.38f, 0.38f, 0.42f, 1f);
    private const float ChargeBadgeSize = 26f;
    private const float ReadyGlowScale = 1.9f;
    private const float BlockedIconBrightness = 0.45f;

    // 패시브(가운데 마름모) 연출: 직업마다 색이 다르고, 중첩이 쌓일수록 환해진다
    private static readonly Color BerserkerAccent = new(0.46f, 0.12f, 0.16f, 1f);  // 투지: 검붉은 기본색
    private static readonly Color BerserkerPeakAccent = new(0.89f, 0.20f, 0.29f, 1f);
    private static readonly Color RogueAccent = new(0.43f, 0.75f, 0.64f, 1f);  // 증오: 차분한 청록
    private static readonly Color MageAccent = new(0.67f, 0.54f, 0.82f, 1f);  // 여세와 마력 구슬: 차분한 보라
    private static readonly Color PipEmptyColor = new(0.14f, 0.11f, 0.12f, 1f);
    private const float PipSide = 5f;          // 중첩 점(마름모) 한 변
    private const float PipEdgeOffset = 5f;    // 마름모 아래 두 변에서 점까지 (바깥쪽으로)
    private const string PassiveLabelText = "Passive";   // 다른 칸의 키 이름(Space·Q·E·R)처럼 영어
    private const float LabelRowBelow = 52f;   // 칸 가운데에서 "패시브" 글자 줄 가운데까지 (다른 칸의 키 이름 줄과 같은 높이)
    private const float ProcFlashSeconds = 0.6f;
    private const float RiseStacksPerSecond = 14f;   // 중첩이 쌓일 때 보이는 값이 따라가는 속도 (빠르게)
    private const float DrainSeconds = 3.5f;           // 중첩이 사라질 때 가득 찬 상태에서 비는 데 걸리는 시간 (서서히)
    private const float FillEdgeHeight = 2f;
    // 마법사 패시브: 책 아이콘(MagicSystemIcon)과 같은 모양으로, 칸에는 마법진 고리를 깔고 그 고리 위 삼각형 자리에 실제 마법 구슬을 그린다
    // 비율은 아이콘 반폭 기준: 고리 반지름 0.56, 구슬 반지름 0.21 (HUD 칸 60이면 고리 16.8, 구슬 지름 약 12.6)
    private const float MagicRingRadius = 0.56f;
    private const float MagicOrbRadius = 0.21f;
    private const float OrbCoreRatio = 0.85f;       // 바닥판 지름에 대한 알맹이 지름
    private const float HudOrbRadius = 0.36f;       // HUD 구슬 반지름 (칸 반폭 기준): 마름모 테두리에 걸치도록 책 아이콘보다 크게
    private const float VertexOrbInset = 1.1f;      // 꼭짓점 쪽 구슬을 반지름의 이만큼 안으로 들인다 (위 구슬이 덜 튀어나오게)
    private const float RingGlowSpeed = 1.8f;       // 구슬 고리 빛이 숨 쉬는 속도
    private static Sprite _ringGlowSprite;
    private static Sprite _ringLineSprite;
    private const float OrbitSpriteRadius = 0.8f;   // 고리 그림 안에서 고리 반지름 (빛이 바깥으로 번질 여백)
    private const float OrbHeldFlickerSpeed = 14f;
    private static Sprite _pipSprite;
    private static Sprite _orbDisc;
    private static Sprite _orbCore;
    private static Sprite _orbRing;
    private static Sprite _orbCostSocket;
    private static Sprite _orbCostGem;

    private sealed class UI_OrbView
    {
        public RectTransform Root;
        public Image Core;
        public Image Ring;
        public Image Progress;
    }

    private SkillCooldowns _cooldowns;
    private System.Func<int> _stacks;      // 패시브 중첩 (없으면 null)
    private System.Func<int> _maxStacks;
    private Text _chargeText;
    private Image _chargeBadge;
    private RectTransform _orbCostRow;
    private int _shownOrbCost;
    private readonly System.Collections.Generic.List<Image> _orbCostGems = new();
    // 충전이 여럿인 칸(Space 연속 구르기 등)의 충전 점: 구슬 비용 표시와 같은 돌 받침 + 보석이고, 보석 색만 직업색이다
    private static readonly System.Collections.Generic.Dictionary<ClassType, Sprite> ChargeGemSprites = new();
    private static Sprite _chargeGemDefault;
    private RectTransform _chargeRow;
    private readonly System.Collections.Generic.List<Image> _chargeGems = new();
    // 충전형 칸 (11/29, 연출 값): 쓸 수 있는 동안 도는 테두리 게이지의 투명도, 차오르는 보석 투명도, 충전이 찼을 때 보석이 튀는 크기·시간
    private const float StackRingAlpha = 0.55f;
    private const float ChargingGemAlpha = 0.75f;
    private const float GemPopScale = 1.45f;
    private const float GemPopSeconds = 0.25f;
    private int _lastChargeCount = -1;
    private int _gemPopIndex = -1;
    private float _gemPopEndTime;
    private int _shownChargeCount;
    private ClassType? _shownChargeClass;
    private Image _readyGlow;
    private Color _defaultRingColor = Color.white;
    private Color _ringColor = Color.white;
    private bool _wasCooling;
    private ISkillBook _book;
    private float _readyFlashEndTime;
    private float _boostEndTime;
    private Color _accent = new(0.98f, 0.78f, 0.36f, 1f);
    private bool _isFuryPassive;
    private System.Collections.Generic.List<Image> _pips = new();
    private Image _border;
    private Color _borderColor;
    private MageMomentum _momentum;
    private float _procEndTime;
    private RectTransform _fillRoot;      // 마름모 안, 그림 뒤에서 아래부터 차오르는 빛 (중첩 패시브만)
    private RectTransform _fillBody;
    private Image _fillImage;
    private Image _fillEdge;
    private float _fillShown;
    private float _shownStacks;           // 화면에 보여 주는 중첩 수 (쌓일 땐 빠르게 오르고, 줄어들 땐 서서히 내려간다)
    private MageOrbMana _orbMana;         // 마법사면 구슬 수를 보여 준다 (중첩 대신)
    private Image _ringGlow;              // 마법사 패시브: 구슬 고리 둘레에서 숨 쉬는 보라 빛
    private Image _ringLine;              // 마법사 패시브: 구슬 3개를 꿰는 가는 빛줄
    private Sprite _squareMaskSprite;     // 패시브 칸 원래(마름모) 바탕 그림, 원형에서 되돌릴 때 쓴다
    private static Sprite _roundMaskSprite;
    private readonly System.Collections.Generic.List<UI_OrbView> _orbs = new();

    public SkillSlot Slot => _slot;

    /// <summary>지금 캐릭터의 이 칸 스킬 이름 (예: 대지 베기). UI_SkillBar가 넣는다. 특성 설명에 키를 붙일 때 쓴다.</summary>
    public string SkillName { get; private set; }

    public void SetSkillName(string skillName) => SkillName = skillName;

    /// <summary>지금 보여 주는 스킬 아이콘 (특성 아이콘이 없을 때 대신 쓴다).</summary>
    public Sprite Icon => _icon != null ? _icon.sprite : null;

    private void Awake()
    {
        // 마우스 설명·클릭을 받는다 (아이콘이 칸을 꽉 채운다)
        if (_icon != null)
        {
            _icon.raycastTarget = true;
        }

        // 아이콘 그림이 칸(마스크)을 빈틈없이 채운다: 정사각형 그림을 칸의 긴 변에 맞춘다
        if (_icon != null)
        {
            Rect cell = ((RectTransform)transform).rect;
            RectTransform iconRect = _icon.rectTransform;
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.anchoredPosition = Vector2.zero;
            iconRect.sizeDelta = Vector2.one * Mathf.Max(cell.width, cell.height);
        }

        if (_slot == SkillSlot.Passive && _inactiveOverlay != null)
        {
            // 패시브 마름모는 늘 환하게 보인다 (꺼짐 어둡게 덮기는 쓰지 않는다)
            _inactiveOverlay.SetActive(false);
        }

        if (_cooldownRing != null)
        {
            _defaultRingColor = _ringColor = _cooldownRing.color;
            _cooldownRing.enabled = false;
        }

        if (_cooldownText != null)
        {
            _cooldownText.fontSize = CooldownFontSize;
            _cooldownText.fontStyle = FontStyle.Bold;
        }
    }

    // 테마는 다른 화면이 Awake에서 넣으므로 Start에서 꾸민다
    private void Start()
    {
        if (transform.Find("Border") is RectTransform borderRect
            && borderRect.TryGetComponent(out Image border))
        {
            Sprite frame = Resources.Load<Sprite>("UILevelUpCard");
            if (frame != null)
            {
                border.sprite = frame;
                border.material = null;
                border.type = Image.Type.Sliced;
                border.fillCenter = false;
                border.pixelsPerUnitMultiplier = _slot == SkillSlot.Passive ? 17f : 14f;
                border.color = _slot == SkillSlot.R ? Color.white : new Color(0.92f, 0.92f, 0.92f);
            }
        }


        BuildReadyGlow();
        BuildKeyCap();
        BuildChargeBadge();
        BuildUltimateStyle();
        BuildPassiveStyle();
    }

    private void OnDisable()
    {
        UIPointerBlock.Exit(this);
        HideTip();
    }

    // ---------------------------------------------------------------- 마우스 설명·클릭

    public void OnPointerEnter(PointerEventData eventData)
    {
        // 칸 위에서는 좌·우클릭이 공격으로 나가지 않는다 (UIPointerBlock)
        UIPointerBlock.Enter(this);
        ShowTip();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        UIPointerBlock.Exit(this);
        HideTip();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left)
        {
            return;
        }

        HideTip();
        UI_CharacterBook book = FindFirstObjectByType<UI_CharacterBook>();   // 누를 때만 찾는다 (씬에 하나)
        if (book != null)
        {
            book.OpenAt(_slot);
        }
    }

    private void ShowTip()
    {
        if (TimeControl.IsPaused || Time.timeScale <= 0f || string.IsNullOrEmpty(SkillName) || !EnsureTip())
        {
            return;
        }

        string key = _slot == SkillSlot.Passive ? "패시브" : KeyName(_slot);
        string text = $"<b><size={TipTitleSize}>{SkillName}</size></b>  <color=#B8AC98>{key}</color>";
        string summary = _classType.HasValue ? UI_CharacterBook.Summary(_classType.Value, _slot) : null;
        if (!string.IsNullOrEmpty(summary))
        {
            text += $"\n{summary}";
        }

        if (_book != null && !_book.IsUnlocked(_slot) && _book is SkillBook skillBook)
        {
            text += $"\n<color=#E8B04A>Lv. {skillBook.GetUnlockLevel(_slot)}에 해금</color>";
        }

        text += $"\n<size={TipHintSize}><color=#8F8678>클릭하면 자세히 (Tab)</color></size>";
        _tipText.text = text;
        _tip.sizeDelta = new Vector2(TipWidth, _tipText.preferredHeight + 22f);

        // 칸 가운데 위. 체력·자원 구슬과 받침 등 하단 HUD 전체보다 위에 띄우고, 화면 밖으로 나가지 않게 좌우를 자른다
        var slotRect = (RectTransform)transform;
        slotRect.GetWorldCorners(Corners);
        var parent = (RectTransform)_tip.parent;
        Vector2 top = parent.InverseTransformPoint((Corners[1] + Corners[2]) * 0.5f);
        top.y = Mathf.Max(top.y, BottomHudTop(parent));
        Rect bounds = parent.rect;
        float half = TipWidth * 0.5f + 8f;
        top.x = Mathf.Clamp(top.x, bounds.xMin + half, bounds.xMax - half);
        _tip.anchoredPosition = top + new Vector2(0f, TipGap);
        _tip.SetAsLastSibling();
        _tip.gameObject.SetActive(true);
        _tipOwner = this;
    }

    // 하단 HUD(맨 위 캔버스 바로 아래 자식 중 화면 아래에 붙은 것: 스킬바·체력·자원·구슬 받침)의 가장 높은 윗변 (parent 기준)
    private float BottomHudTop(RectTransform parent)
    {
        float top = float.NegativeInfinity;
        foreach (Transform child in parent)
        {
            if (child == _tip || !child.gameObject.activeInHierarchy || child is not RectTransform rect || rect.anchorMax.y > 0.01f)
            {
                continue;
            }

            rect.GetWorldCorners(Corners);
            top = Mathf.Max(top, parent.InverseTransformPoint(Corners[1]).y, parent.InverseTransformPoint(Corners[2]).y);
        }

        return top;
    }

    private void HideTip()
    {
        if (_tipOwner != this)
        {
            return;
        }

        _tipOwner = null;
        if (_tip != null)
        {
            _tip.gameObject.SetActive(false);
        }
    }

    // 설명 판은 처음 쓸 때 HUD 맨 위 캔버스에 한 번 만든다 (어두운 판 + 얇은 테두리 + 글)
    private bool EnsureTip()
    {
        if (_tip != null)
        {
            return true;
        }

        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            return false;
        }

        Transform root = canvas.rootCanvas.transform;
        Image border = UIKit.CreateImage("SkillTip", root, null, TipBorder);
        _tip = border.rectTransform;
        _tip.anchorMin = _tip.anchorMax = new Vector2(0.5f, 0.5f);
        _tip.pivot = new Vector2(0.5f, 0f);
        // 따로 맨 앞에 그린다 (다른 HUD 캔버스·안내 말풍선에 가리지 않게). 레이캐스터가 없어 마우스를 가로채지 않는다
        Canvas tipCanvas = _tip.gameObject.AddComponent<Canvas>();
        tipCanvas.overrideSorting = true;
        tipCanvas.sortingOrder = TipSortingOrder;
        Image fill = UIKit.CreateImage("Fill", _tip, null, TipFill);
        UIKit.Stretch(fill.rectTransform, 2f);
        _tipText = UIKit.CreateText("Text", _tip, string.Empty, TipBodySize, UIKit.Theme.Text);
        _tipText.alignment = TextAnchor.UpperLeft;
        _tipText.supportRichText = true;
        _tipText.horizontalOverflow = HorizontalWrapMode.Wrap;
        _tipText.verticalOverflow = VerticalWrapMode.Overflow;
        _tipText.lineSpacing = 1.1f;
        UIKit.Stretch(_tipText.rectTransform, 12f);
        _tip.gameObject.SetActive(false);
        return true;
    }

    private void OnDestroy()
    {
        _orbMana = null;
        if (_momentum != null)
        {
            _momentum.Triggered -= OnMomentum;
        }
    }

    // 패시브 마름모의 테두리를 직업 색으로 물들이려고 찾아 둔다
    private void BuildPassiveStyle()
    {
        if (_slot != SkillSlot.Passive)
        {
            return;
        }

        if (transform.Find("Border") != null && transform.Find("Border").TryGetComponent(out Image border))
        {
            _border = border;
            _borderColor = border.color;
        }

        BuildLabel();
        BuildFill();
    }

    // 마름모는 45도 돌아 있어서 칸 안의 Key 글자를 못 쓴다. 칸을 담은 셀에 "패시브" 글자를 따로 두어 다른 칸의 키 이름 줄에 맞춘다
    private void BuildLabel()
    {
        if (transform.parent is not RectTransform cell)
        {
            return;
        }

        Text label = UIKit.CreateText("PassiveLabel", cell, PassiveLabelText, KeyFontSize, UIKit.Theme.Text, FontStyle.Bold);
        label.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        label.gameObject.AddComponent<Outline>().effectColor = new Color(0.03f, 0.02f, 0.04f, 0.95f);
        label.raycastTarget = false;
        label.alignment = TextAnchor.MiddleCenter;
        RectTransform rect = label.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(84f, 22f);
        rect.anchoredPosition = new Vector2(0f, -LabelRowBelow);
    }

    // 마름모(마스크) 안에서 그림 위에 투명하게 덮이는 차오르는 층. 마름모는 45도 돌아 있으니, 층의 뿌리를 -45도로 되돌려 똑바로 세운다
    private void BuildFill()
    {
        Transform mask = transform.Find("IconMask");
        if (mask == null)
        {
            return;
        }

        if (_pipSprite == null)
        {
            _pipSprite = UI_StarShine.DrawSprite(4, (u, v) => Color.white);
        }

        _fillRoot = UI_StarShine.CreateRect("StackFillRoot", mask);
        // 그림 바로 위에 얹는다 (그림 뒤에 두면 그림의 어두운 바탕에 가려진다). 쿨타임 덮개·글자는 이 위에 그대로 있다
        _fillRoot.SetSiblingIndex(_icon != null ? _icon.transform.GetSiblingIndex() + 1 : mask.childCount);
        float diagonal = ((RectTransform)mask).rect.size.x * 1.4143f;
        _fillRoot.sizeDelta = new Vector2(diagonal, diagonal);
        _fillRoot.localRotation = Quaternion.Euler(0f, 0f, -45f);

        _fillBody = UI_StarShine.CreateRect("StackFill", _fillRoot);
        _fillBody.anchorMin = new Vector2(0f, 0f);
        _fillBody.anchorMax = new Vector2(1f, 0f);
        _fillBody.pivot = new Vector2(0.5f, 0f);
        _fillBody.anchoredPosition = Vector2.zero;
        _fillBody.sizeDelta = new Vector2(0f, 0f);
        _fillImage = _fillBody.gameObject.AddComponent<Image>();
        _fillImage.sprite = _pipSprite;
        _fillImage.raycastTarget = false;

        RectTransform edge = UI_StarShine.CreateRect("StackFillEdge", _fillBody);
        edge.anchorMin = new Vector2(0f, 1f);
        edge.anchorMax = new Vector2(1f, 1f);
        edge.pivot = new Vector2(0.5f, 1f);
        edge.anchoredPosition = Vector2.zero;
        edge.sizeDelta = new Vector2(0f, FillEdgeHeight);
        _fillEdge = edge.gameObject.AddComponent<Image>();
        _fillEdge.sprite = _pipSprite;
        _fillEdge.raycastTarget = false;
        _fillRoot.gameObject.SetActive(false);
    }

    private void BuildReadyGlow()
    {
        var rect = (RectTransform)transform;
        _readyGlow = UIKit.CreateImage("ReadyGlow", rect, UIKit.SoftGlow, Color.clear);
        _readyGlow.rectTransform.SetAsFirstSibling();
        _readyGlow.rectTransform.sizeDelta = rect.rect.size * ReadyGlowScale;
    }

    // 키 이름은 칸 테두리 바로 아래에 글자로 넣고, 좌클릭·우클릭만 마우스 그림으로 바꾼다
    private void BuildKeyCap()
    {
        Transform keyTransform = transform.Find("Key");
        if (keyTransform == null || !keyTransform.TryGetComponent(out Text key))
        {
            return;
        }

        UIThemeData theme = UIKit.Theme;
        bool mouse = _slot == SkillSlot.Basic || _slot == SkillSlot.Heavy;
        // 패시브는 가운데 마름모 칸이라 이름 글자는 여기 대신 셀에 따로 둔다 (BuildLabel)
        key.text = mouse || _slot == SkillSlot.Passive ? string.Empty : KeyLabel(_slot, key.text);
        key.fontSize = KeyFontSize;
        key.fontStyle = FontStyle.Bold;
        key.color = theme.Text;

        var keyRect = (RectTransform)keyTransform;
        keyRect.pivot = new Vector2(0.5f, 0.5f);
        keyRect.anchoredPosition = new Vector2(0f, -KeyRowCenterBelow);

        if (mouse)
        {
            Image icon = UIKit.CreateImage("MouseIcon", keyRect.parent, DrawMouse(_slot == SkillSlot.Basic), Color.white);
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = keyRect.anchorMin;
            icon.rectTransform.anchoredPosition = keyRect.anchoredPosition;
            icon.rectTransform.sizeDelta = new Vector2(MouseIconSize, MouseIconSize);
        }
    }

    // 마우스 그림: 누르는 쪽(왼쪽 또는 오른쪽) 버튼이 금색으로 채워진다
    private static Sprite DrawMouse(bool left)
    {
        var outline = new Color(0.90f, 0.82f, 0.66f);
        var body = new Color(0.20f, 0.17f, 0.18f);
        var pressed = new Color(0.98f, 0.78f, 0.36f);
        return UI_StarShine.DrawSprite(64, (u, v) =>
        {
            float x = Mathf.Abs(u) - (0.52f - 0.46f);
            float y = Mathf.Abs(v) - (0.90f - 0.46f);
            float d = new Vector2(Mathf.Max(x, 0f), Mathf.Max(y, 0f)).magnitude + Mathf.Min(Mathf.Max(x, y), 0f) - 0.46f;
            float alpha = Mathf.Clamp01(-d * 24f);
            if (alpha <= 0f)
            {
                return Color.clear;
            }

            Color color = body;
            if (d > -0.12f)
            {
                color = outline;
            }
            else if (v > 0.12f && (left ? u < -0.03f : u > 0.03f))
            {
                color = pressed;
            }
            else if ((Mathf.Abs(u) < 0.04f && v > 0.12f) || Mathf.Abs(v - 0.12f) < 0.04f)
            {
                color = outline;
            }

            color.a = alpha;
            return color;
        });
    }

    // R(궁극기) 칸은 키 이름 글자를 금색으로 해서 다른 칸과 구분한다
    private void BuildUltimateStyle()
    {
        if (_slot != SkillSlot.R)
        {
            return;
        }

        if (transform.Find("Key") != null && transform.Find("Key").TryGetComponent(out Text key))
        {
            key.color = UltimateKeyColor;
        }
    }

    // 오른쪽 아래 남은 충전 수 (충전이 여럿인 칸만)
    private void BuildChargeBadge()
    {
        if (_slot == SkillSlot.Passive)
        {
            // 패시브(마름모)는 숫자 없이 점 게이지와 차오르는 빛으로만 중첩을 보여 준다 (RebuildPips·RefreshFill)
            return;
        }

        UIThemeData theme = UIKit.Theme;
        _chargeBadge = UIKit.CreateImage("Charges", transform, theme.Circle, new Color(0.06f, 0.05f, 0.06f, 0.95f));
        RectTransform rect = _chargeBadge.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
        rect.sizeDelta = Vector2.one * ChargeBadgeSize;
        rect.anchoredPosition = new Vector2(-6f, 10f);
        _chargeText = UIKit.CreateText("Count", rect, "2", KeyFontSize + 1, theme.Accent, FontStyle.Bold);
        UIKit.Stretch(_chargeText.rectTransform);
        _chargeBadge.gameObject.SetActive(false);
    }

    private static string KeyLabel(SkillSlot slot, string fallback)
    {
        string name = KeyName(slot);
        return string.IsNullOrEmpty(name) ? fallback : name;
    }

    /// <summary>칸의 키 이름 (좌클릭·우클릭·Space·Q·E·R·패시브). 키캡과 특성 설명이 같은 이름을 쓴다.</summary>
    public static string KeyName(SkillSlot slot)
    {
        return slot switch
        {
            SkillSlot.Basic => "좌클릭",
            SkillSlot.Heavy => "우클릭",
            SkillSlot.Dodge => "Space",
            SkillSlot.Q => "Q",
            SkillSlot.E => "E",
            SkillSlot.R => "R",
            SkillSlot.Passive => "패시브",
            _ => null,
        };
    }

    private void Update()
    {
        // 책·결과 화면 등으로 게임이 멈추면 마우스 설명을 거둔다
        if (_tipOwner == this && (TimeControl.IsPaused || Time.timeScale <= 0f))
        {
            HideTip();
        }

        RefreshCooldown();
        if (_slot == SkillSlot.Q || _slot == SkillSlot.E || _slot == SkillSlot.R)
        {
            RefreshUnlockFlash();
            RefreshLockLevel();
        }
    }

    // 잠긴 칸이면 언제 배우는지 레벨을 띄운다. 해금 레벨은 SkillBook(SkillRules)에서 읽는다
    private void RefreshLockLevel()
    {
        bool locked = _book != null && !_book.IsUnlocked(_slot);
        int level = locked && _book is SkillBook skillBook ? skillBook.GetUnlockLevel(_slot) : 0;
        bool visible = level > 0;
        if (!visible && _lockLevelLabel == null)
        {
            return;
        }

        if (_lockLevelLabel == null)
        {
            _lockLevelLabel = UIKit.CreateText("SkillLockLevel", transform, string.Empty, LockLevelFontSize, UIKit.Theme.Text, FontStyle.Bold);
            _lockLevelLabel.alignment = TextAnchor.MiddleCenter;
            _lockLevelLabel.raycastTarget = false;
            UIKit.Stretch(_lockLevelLabel.rectTransform);
            _lockLevelLabel.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);
        }

        if (_lockLevelLabel.gameObject.activeSelf != visible)
        {
            _lockLevelLabel.gameObject.SetActive(visible);
        }

        if (visible)
        {
            string text = $"Lv. {level}";
            if (_lockLevelLabel.text != text)
            {
                _lockLevelLabel.text = text;
            }
        }
    }

    private void RefreshUnlockFlash()
    {
        // 11/26: 레벨이 올라 칸이 열리는 순간 금색 테두리를 띄운다 (뼈 누적 해금 → 레벨 해금)
        ISkillBook book = _book;
        bool locked = book != null && !book.IsUnlocked(_slot);
        float now = Time.unscaledTime;
        if (book != _unlockBook || book == null)
        {
            _unlockFlashUntil = 0f;
        }
        else if (_wasLocked && !locked)
        {
            _unlockFlashUntil = now + UnlockFlashSeconds;
        }

        _unlockBook = book;
        _wasLocked = locked;
        float remaining = _unlockFlashUntil - now;
        if (remaining <= 0f)
        {
            if (_unlockFrame != null)
            {
                _unlockFrame.gameObject.SetActive(false);
            }

            return;
        }

        if (_unlockFrame == null)
        {
            _unlockFrame = UIKit.CreateImage("SkillUnlockFrame", transform, UI_TraitBar.GoldFrameSprite, UnlockGold);
            _unlockFrame.type = Image.Type.Sliced;
            UIKit.Stretch(_unlockFrame.rectTransform);
            _unlockFrame.rectTransform.sizeDelta = Vector2.one * 14f;
            _unlockLabel = UIKit.CreateText("SkillUnlockLabel", _unlockFrame.transform, "스킬 해금", 16, UIKit.Theme.Text, FontStyle.Bold);
            UIKit.Place(_unlockLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, 17f), new Vector2(100f, 24f));
            _unlockLabel.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);
        }

        _unlockFrame.gameObject.SetActive(true);
        float elapsed = UnlockFlashSeconds - remaining;
        float fade = Mathf.Clamp01(remaining / 0.55f);
        Color gold = UnlockGold;
        gold.a = fade * (0.60f + 0.40f * Mathf.Cos(elapsed * 9f));
        _unlockFrame.color = gold;
        Color labelColor = UIKit.Theme.Text;
        labelColor.a *= fade;
        _unlockLabel.color = labelColor;
    }

    public void SetIcon(Sprite icon)
    {
        if (_icon == null)
        {
            return;
        }

        // 메이지 패시브: HUD는 고리만 깔고 실제 구슬을 그 위에 그린다 (책·카드는 구슬까지 그려진 아이콘)
        _icon.sprite = icon == MagicSystemIcon ? MagicSystemRing : icon;
        _icon.color = icon != null ? Color.white : Color.clear;
    }

    public void Bind(SkillCooldowns cooldowns, ClassType? classType)
    {
        _cooldowns = cooldowns;
        _classType = classType;
        _ringColor = classType switch
        {
            ClassType.Berserker => new Color(0.96f, 0.36f, 0.22f, _defaultRingColor.a),
            ClassType.Crossbow => new Color(0.36f, 0.82f, 0.69f, _defaultRingColor.a),
            ClassType.Mage => new Color(0.74f, 0.53f, 0.98f, _defaultRingColor.a),
            _ => _defaultRingColor,
        };
        _book = cooldowns != null ? cooldowns.GetComponent<ISkillBook>() : null;
        BindStacks(cooldowns);
        // 다른 캐릭터로 바뀐 것은 쿨타임이 끝난 것이 아니므로 반짝이지 않는다
        _wasCooling = false;
        _readyFlashEndTime = 0f;
        RefreshCooldown();
    }

    /// <summary>패시브 활성화 표시. false면 어둡게 덮는다.</summary>
    public void SetActive(bool isActive)
    {
        if (_inactiveOverlay != null)
        {
            _inactiveOverlay.SetActive(!isActive);
        }
    }

    private void RefreshCooldown()
    {
        float remaining = _cooldowns != null ? _cooldowns.GetRemaining(_slot) : 0f;
        float duration = _cooldowns != null ? _cooldowns.GetDuration(_slot) : 0f;
        bool usesResource = _cooldowns != null && _cooldowns.UsesResource(_slot);
        bool hasRecoveryTime = remaining > 0f && duration > 0f;
        bool isCooling = !usesResource && hasRecoveryTime;
        int maxCharges = _cooldowns != null ? _cooldowns.GetMaxCharges(_slot) : 1;
        int charges = _cooldowns != null ? _cooldowns.GetCharges(_slot) : 0;
        // 충전이 남아 있으면 쿨타임이 돌아도 지금 쓸 수 있다 → 덮지 않는다
        bool locked = _book != null && !_book.IsUnlocked(_slot);
        bool cooldownBlocked = !locked && isCooling && (maxCharges <= 1 || charges <= 0);
        bool resourceBlocked = usesResource ? charges <= 0 : _cooldowns != null && !_cooldowns.HasEnoughClassResource(_slot);

        bool resourceRecovering = usesResource && !locked && resourceBlocked && hasRecoveryTime;
        bool showsTimer = cooldownBlocked || resourceRecovering;
        float remainingRatio = hasRecoveryTime ? Mathf.Clamp01(remaining / duration) : 0f;

        if (_cooldownFill != null)
        {
            _cooldownFill.fillAmount = showsTimer ? remainingRatio : 0f;
        }

        if (_icon != null && _icon.sprite != null)
        {
            float brightness = cooldownBlocked || resourceBlocked ? BlockedIconBrightness : 1f;
            _icon.color = locked ? LockedIconColor : new Color(brightness, brightness, brightness, 1f);
        }

        RefreshOrbCost();
        RefreshCharges(maxCharges, charges);
        // 11/29 (송재현): 충전이 여럿인 칸(구르기 강화 등)은 충전이 남아 있어도 다음 충전이 도는 동안 테두리 게이지를 돌린다
        // (예전엔 충전이 모두 비었을 때만 돌아, 하나가 차면 두 번째 충전의 쿨타임이 안 보였다). 쓸 수 있는 동안은 옅게 그린다
        bool stackRecharging = isCooling && maxCharges > 1 && charges > 0 && !locked;
        RefreshRing((isCooling && (maxCharges <= 1 || charges <= 0)) || resourceRecovering || stackRecharging, 1f - remainingRatio,
            stackRecharging ? StackRingAlpha : 1f);
        RefreshReadyGlow();
        RefreshPassiveStyle();

        if (_cooldownText == null)
        {
            return;
        }

        _cooldownText.gameObject.SetActive(showsTimer);
        if (showsTimer)
        {
            _cooldownText.text = remaining < DecimalThreshold
                ? remaining.ToString("0.0")
                : Mathf.CeilToInt(remaining).ToString();
        }
    }

    // 패시브 칸이면 그 캐릭터의 중첩 패시브를 찾아 둔다 (캐릭터가 바뀔 때만)
    private void BindStacks(SkillCooldowns cooldowns)
    {
        _isFuryPassive = false;
        _stacks = null;
        _maxStacks = null;
        _orbMana = null;
        if (_slot != SkillSlot.Passive)
        {
            return;
        }

        if (_momentum != null)
        {
            _momentum.Triggered -= OnMomentum;
            _momentum = null;
        }

        if (cooldowns != null)
        {
            if (cooldowns.TryGetComponent(out BerserkerFury fury))
            {
                _stacks = () => fury.Stacks;
                _maxStacks = () => fury.MaxStacks;
                _accent = BerserkerAccent;
                _isFuryPassive = true;
            }
            else if (cooldowns.TryGetComponent(out RogueHatred hatred))
            {
                _stacks = () => hatred.Stacks;
                _maxStacks = () => hatred.MaxStacks;
                _accent = RogueAccent;
            }
            else
            {
                // 마법사: 중첩 대신 구슬 수를 보여 주고, 여세는 처치로 회복이 빨라지는 순간(Triggered)에 마름모가 번쩍인다
                if (cooldowns.TryGetComponent(out MageOrbMana mana))
                {
                    _orbMana = mana;
                    _accent = MageAccent;
                }

                if (cooldowns.TryGetComponent(out MageMomentum momentum))
                {
                    _momentum = momentum;
                    _momentum.Triggered += OnMomentum;
                    _accent = MageAccent;
                }
            }
        }

        RebuildPips(_maxStacks != null ? _maxStacks() : 0);
        RebuildOrbs(_orbMana != null ? _orbMana.Max : 0);
        if (_icon != null)
        {
            // 마법사도 아이콘(마법진 고리)을 보여 주고 그 위에 구슬을 올린다
            _icon.enabled = true;
        }

        ApplyRoundPassive(_orbMana != null);
        _shownStacks = _stacks != null ? _stacks() : _orbMana != null ? _orbMana.Count + _orbMana.ReservedCount : 0;
    }

    private void OnMomentum(float reduced)
    {
        _procEndTime = Time.unscaledTime + ProcFlashSeconds;
    }

    // 중첩 수만큼 마름모 점을 칸 아래에 늘어놓는다 (점의 부모는 칸이 아니라 칸을 담은 셀이라, 칸을 돌려도 똑바로 선다)
    private void RebuildPips(int count)
    {
        foreach (Image pip in _pips)
        {
            if (pip != null)
            {
                Destroy(pip.gameObject);
            }
        }

        _pips.Clear();
        if (count <= 0 || transform.parent is not RectTransform cell)
        {
            return;
        }

        if (_pipSprite == null)
        {
            _pipSprite = UI_StarShine.DrawSprite(4, (u, v) => Color.white);
        }

        // 점은 마름모 아래 두 변 바깥에 늘어놓는다: 왼쪽 꼭짓점 → 아래 꼭짓점 → 오른쪽 꼭짓점 순으로 켜진다
        float half = ((RectTransform)transform).rect.size.x * 0.7071f;
        var left = new Vector2(-half, 0f);
        var bottom = new Vector2(0f, -half);
        var right = new Vector2(half, 0f);
        Vector2 leftNormal = new Vector2(-1f, -1f).normalized;
        Vector2 rightNormal = new Vector2(1f, -1f).normalized;
        for (int i = 0; i < count; i++)
        {
            Image pip = UIKit.CreateImage("PassivePip", cell, _pipSprite, PipEmptyColor);
            // 셀의 레이아웃 그룹이 점 위치를 건드리지 않게 한다
            pip.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            RectTransform rect = pip.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = Vector2.one * PipSide;
            float along = (i + 0.5f) / count * 2f;
            rect.anchoredPosition = along < 1f
                ? Vector2.Lerp(left, bottom, along) + leftNormal * PipEdgeOffset
                : Vector2.Lerp(bottom, right, along - 1f) + rightNormal * PipEdgeOffset;
            rect.localRotation = Quaternion.Euler(0f, 0f, 45f);
            _pips.Add(pip);
        }
    }

    // 구슬 자리: 책 아이콘과 같은 방향(3개면 위·왼쪽 아래·오른쪽 아래)으로, 마름모 테두리(|x|+|y| = 반대각선) 위에 걸친다.
    // 꼭짓점 방향(위)은 테두리가 뾰족해 많이 튀어나오므로, 꼭짓점에 가까울수록 구슬 반지름만큼 안으로 들인다
    private static Vector2 OrbPosition(int index, int count, float diamondHalf, float orbRadius)
    {
        float angle = (90f + index * 360f / Mathf.Max(count, 1)) * Mathf.Deg2Rad;
        var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        float spread = Mathf.Abs(direction.x) + Mathf.Abs(direction.y);   // 꼭짓점 방향 1, 변 가운데 방향 √2
        float vertexness = Mathf.Clamp01(1f - (spread - 1f) / 0.4142f);
        return direction * (diamondHalf / spread - orbRadius * VertexOrbInset * vertexness);
    }

    private static Sprite _magicSystemIcon;
    private static Sprite _magicSystemRing;

    /// <summary>
    /// 마법 시스템(메이지 패시브) 아이콘: 빛나는 마법진 고리 위에 마법 구슬 3개가 삼각형으로 놓인 문양.
    /// 다른 스킬 아이콘처럼 투명 바탕의 빛나는 보라 문양이라 아이콘 칸(어두운 판) 안에 그대로 들어간다.
    /// </summary>
    internal static Sprite MagicSystemIcon => _magicSystemIcon ??= UI_StarShine.DrawSprite(128, (u, v) => MagicSystemIconPixel(u, v, true));

    // HUD 패시브 칸용: 고리만 그리고 구슬은 실제 구슬 수(켜짐·깜박임·충전)를 그 자리에 올린다
    private static Sprite MagicSystemRing => _magicSystemRing ??= UI_StarShine.DrawSprite(128, (u, v) => MagicSystemIconPixel(u, v, false));

    private static Color MagicSystemIconPixel(float u, float v, bool withOrbs)
    {
        const float orbRadius = MagicOrbRadius;
        const float ringRadius = MagicRingRadius;
        const float ringWidth = 0.035f;
        // 코드로 만든 텍스처는 선형 색으로 읽혀 밝게 뜨므로, 다른 아이콘 색과 같아 보이도록 .linear로 바꿔 쓴다
        Color line = Color.Lerp(MageAccent, Color.white, withOrbs ? 0.25f : 0.45f).linear;
        float r = Mathf.Sqrt(u * u + v * v);

        // 마법진 고리: 가는 빛줄과 둘레로 번지는 옅은 빛, 안쪽에 더 옅은 고리 하나.
        // HUD용은 큰 고리를 칸 테두리 위 별도 층(RebuildOrbs의 _ringLine)에 그려 구슬을 꿰므로 여기선 빼고 안쪽 무늬만 그린다
        float ring = withOrbs ? Mathf.Clamp01(1f - Mathf.Abs(r - ringRadius) / ringWidth) : 0f;
        float ringGlow = withOrbs ? Mathf.Clamp01(1f - Mathf.Abs(r - ringRadius) / 0.16f) : 0f;
        // 안쪽 옅은 고리: 아이콘은 큰 고리의 0.62, HUD는 원래 고리 자리(MagicRingRadius)
        float innerRadius = withOrbs ? ringRadius * 0.62f : MagicRingRadius;
        float inner = Mathf.Clamp01(1f - Mathf.Abs(r - innerRadius) / (withOrbs ? 0.02f : 0.03f)) * (withOrbs ? 0.45f : 0.6f);
        float centerGlow = Mathf.Clamp01(1f - r / 0.32f);
        float alpha = Mathf.Max(ring, ringGlow * ringGlow * 0.35f, inner, centerGlow * centerGlow * 0.5f);
        Color color = line;

        // 구슬 3개: 위·왼쪽 아래·오른쪽 아래 (고리 위), 둘레로 빛이 번진다
        for (int i = 0; withOrbs && i < 3; i++)
        {
            float angle = (90f + i * 120f) * Mathf.Deg2Rad;
            float du = u - Mathf.Cos(angle) * ringRadius;
            float dv = v - Mathf.Sin(angle) * ringRadius;
            float d = Mathf.Sqrt(du * du + dv * dv);
            float halo = Mathf.Clamp01(1f - d / (orbRadius * 1.7f));
            alpha = Mathf.Max(alpha, halo * halo * 0.6f);
            if (d > orbRadius)
            {
                continue;
            }

            // 가운데가 밝고 왼쪽 위에 반짝임이 있는 알맹이, 가장자리는 밝은 테두리
            float t = d / orbRadius;
            float highlight = Mathf.Clamp01(1f - Mathf.Sqrt((du / orbRadius + 0.32f) * (du / orbRadius + 0.32f)
                + (dv / orbRadius - 0.34f) * (dv / orbRadius - 0.34f)) / 0.36f);
            float shade = Mathf.Lerp(0.8f, 1f, 1f - t);
            color = t > 0.86f
                ? Color.Lerp(MageAccent, Color.white, 0.55f).linear
                : Color.Lerp(Color.Lerp(MageAccent, Color.white, 0.2f) * shade, Color.white, highlight * 0.6f).linear;
            alpha = 1f;
        }

        color.a = alpha;
        return color;
    }

    private static void EnsureOrbSprites()
    {
        if (_orbDisc != null)
        {
            return;
        }

        _orbDisc = UI_StarShine.DrawSprite(64, (u, v) =>
        {
            float r = Mathf.Sqrt(u * u + v * v);
            return new Color(1f, 1f, 1f, Mathf.Clamp01((1f - r) * 24f));
        });
        // 구슬 알맹이: 가운데가 밝고 왼쪽 위에 반짝이는 점이 있다 (직업 색을 곱해 쓴다)
        _orbCore = UI_StarShine.DrawSprite(64, (u, v) =>
        {
            float r = Mathf.Sqrt(u * u + v * v);
            float highlight = Mathf.Clamp01(1f - Mathf.Sqrt((u + 0.32f) * (u + 0.32f) + (v - 0.34f) * (v - 0.34f)) / 0.36f) * 0.55f;
            float c = Mathf.Clamp01(Mathf.Lerp(0.6f, 1f, 1f - r) + highlight);
            return new Color(c, c, c, Mathf.Clamp01((1f - r) * 24f));
        });
        _orbRing = UI_StarShine.DrawSprite(64, (u, v) =>
        {
            float r = Mathf.Sqrt(u * u + v * v);
            return new Color(1f, 1f, 1f, Mathf.Clamp01((1f - r) * 24f) * Mathf.Clamp01((r - 0.78f) * 24f));
        });
    }

    private void RebuildOrbs(int count)
    {
        foreach (UI_OrbView view in _orbs)
        {
            if (view.Root != null)
            {
                Destroy(view.Root.gameObject);
            }
        }

        _orbs.Clear();
        bool show = count > 0 && transform.parent is RectTransform;
        if (_ringLine != null)
        {
            _ringLine.enabled = _ringGlow.enabled = show;
        }

        if (!show || transform.parent is not RectTransform cell)
        {
            return;
        }

        EnsureOrbSprites();
        // 칸은 45도 돌아 있어 셀 기준 마름모 반대각선은 반폭 × √2다. 구슬은 그 테두리 위에 걸친다
        float half = ((RectTransform)transform).rect.size.x * 0.5f;
        float reach = half * 1.4142f;
        float orbBaseSize = half * HudOrbRadius * 2f;
        float orbSize = orbBaseSize * OrbCoreRatio;

        // 구슬들을 꿰는 원형 고리: 구슬 중심까지의 평균 거리를 반지름으로, 칸(테두리)보다 위·구슬보다 아래에 깐다
        float orbit = 0f;
        for (int i = 0; i < count; i++)
        {
            orbit += OrbPosition(i, count, reach, orbBaseSize * 0.5f).magnitude / count;
        }

        EnsureOrbitRing(cell, orbit);
        for (int i = 0; i < count; i++)
        {
            RectTransform root = UI_StarShine.CreateRect("PassiveOrb", cell);
            root.sizeDelta = Vector2.one * orbBaseSize;
            root.anchoredPosition = OrbPosition(i, count, reach, orbBaseSize * 0.5f);

            // 어두운 바닥판 위에 알맹이·테두리·회복 진행 테두리를 쌓는다
            Image back = UI_StarShine.CreateImage("Base", root, _orbDisc);
            back.color = new Color(0.05f, 0.03f, 0.08f, 0.96f);
            back.rectTransform.sizeDelta = Vector2.one * orbBaseSize;
            var view = new UI_OrbView { Root = root };
            view.Core = UI_StarShine.CreateImage("Core", root, _orbCore);
            view.Core.rectTransform.sizeDelta = Vector2.one * orbSize;
            view.Ring = UI_StarShine.CreateImage("Ring", root, _orbRing);
            view.Ring.rectTransform.sizeDelta = Vector2.one * orbBaseSize;
            view.Progress = UI_StarShine.CreateImage("Progress", root, _orbRing);
            view.Progress.rectTransform.sizeDelta = Vector2.one * orbBaseSize;
            view.Progress.type = Image.Type.Filled;
            view.Progress.fillMethod = Image.FillMethod.Radial360;
            view.Progress.fillOrigin = (int)Image.Origin360.Top;
            view.Progress.fillClockwise = true;
            _orbs.Add(view);
        }
    }

    // 마법사 패시브 칸만 원형: 마름모 바탕(IconMask)을 원으로 바꾸고 청동 마름모 테두리를 끈다 (구슬을 꿰는 고리가 원 테두리가 된다).
    // 다른 직업이면 원래 마름모로 되돌린다
    private void ApplyRoundPassive(bool round)
    {
        if (_slot != SkillSlot.Passive || transform.Find("IconMask") is not RectTransform maskRect
            || !maskRect.TryGetComponent(out Image mask))
        {
            return;
        }

        if (_squareMaskSprite == null && mask.sprite != RoundMaskSprite)
        {
            _squareMaskSprite = mask.sprite;
        }

        mask.sprite = round ? RoundMaskSprite : _squareMaskSprite;
        // Start보다 먼저 묶일 수 있어 _border 대신 직접 찾는다
        if (transform.Find("Border") is RectTransform borderRect && borderRect.TryGetComponent(out Image border))
        {
            border.enabled = !round;
        }
    }

    private static Sprite RoundMaskSprite => _roundMaskSprite ??= UI_StarShine.DrawSprite(128, (u, v) =>
        new Color(1f, 1f, 1f, Mathf.Clamp01((1f - Mathf.Sqrt(u * u + v * v)) * 64f)));

    // 구슬 고리 층: 숨 쉬는 빛 띠와 가는 빛줄 두 장. 칸 바로 다음 순서에 둬서 칸 테두리 위, 구슬 아래에 그려진다
    private void EnsureOrbitRing(RectTransform cell, float orbit)
    {
        if (_ringLine == null)
        {
            _ringGlowSprite ??= UI_StarShine.DrawSprite(64, (u, v) =>
            {
                float band = Mathf.Clamp01(1f - Mathf.Abs(Mathf.Sqrt(u * u + v * v) - OrbitSpriteRadius) / 0.1f);
                return new Color(1f, 1f, 1f, band * band * (3f - 2f * band));
            });
            _ringLineSprite ??= UI_StarShine.DrawSprite(128, (u, v) =>
            {
                float d = Mathf.Abs(Mathf.Sqrt(u * u + v * v) - OrbitSpriteRadius);
                float line = Mathf.Clamp01(1f - d / 0.03f);
                float soft = Mathf.Clamp01(1f - d / 0.09f);
                return new Color(1f, 1f, 1f, Mathf.Max(line, soft * soft * 0.4f));
            });
            _ringGlow = CreateOrbitImage("OrbitGlow", cell, _ringGlowSprite);
            _ringLine = CreateOrbitImage("OrbitLine", cell, _ringLineSprite);
        }

        float size = orbit * 2f / OrbitSpriteRadius;
        _ringGlow.rectTransform.sizeDelta = _ringLine.rectTransform.sizeDelta = Vector2.one * size;
        int index = transform.GetSiblingIndex();
        _ringGlow.transform.SetSiblingIndex(index + 1);
        _ringLine.transform.SetSiblingIndex(index + 2);
        _ringLine.color = Color.Lerp(_accent, Color.white, 0.45f);
    }

    private static Image CreateOrbitImage(string objectName, RectTransform cell, Sprite sprite)
    {
        Image image = UIKit.CreateImage(objectName, cell, sprite, Color.clear);
        image.raycastTarget = false;
        // 셀의 레이아웃 그룹이 위치를 건드리지 않게 한다
        image.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        RectTransform rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        return image;
    }

    // 켜진 구슬은 밝게, 시전이 잡아 둔 구슬은 깜박이게, 다시 생기는 구슬은 커지며 테두리가 한 바퀴 돌고, 빈 구슬은 어둡게
    private void RefreshOrbs()
    {
        if (_orbMana == null)
        {
            return;
        }

        if (_ringGlow != null)
        {
            float breath = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * RingGlowSpeed);
            _ringGlow.color = new Color(_accent.r, _accent.g, _accent.b, Mathf.Lerp(0.15f, 0.32f, breath));
        }

        int max = _orbMana.Max;
        if (_orbs.Count != max)
        {
            RebuildOrbs(max);
        }

        int count = _orbMana.Count;
        int reserved = _orbMana.ReservedCount;
        int visible = count + reserved;
        float progress = visible < max ? 1f - Mathf.Clamp01(_orbMana.GetRemaining(count + 1) / _orbMana.RechargeSeconds) : 0f;
        float flicker = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * OrbHeldFlickerSpeed);
        var dim = new Color(_accent.r, _accent.g, _accent.b, 0.35f);
        for (int i = 0; i < _orbs.Count; i++)
        {
            UI_OrbView view = _orbs[i];
            int fromRight = _orbs.Count - 1 - i;
            bool lit = fromRight < count;
            bool held = !lit && fromRight < visible;
            bool charging = fromRight == visible;
            float level = lit ? 1f : held ? 1f : charging ? 0.25f + 0.75f * progress : 0f;
            float alpha = lit ? 1f : held ? 0.5f + 0.5f * flicker : charging ? 0.6f : 0f;
            view.Core.color = new Color(_accent.r, _accent.g, _accent.b, alpha);
            view.Core.rectTransform.localScale = Vector3.one * level;
            view.Ring.color = lit || held ? _accent : dim;
            view.Progress.enabled = charging;
            view.Progress.fillAmount = progress;
            view.Progress.color = Color.Lerp(_accent, Color.white, 0.5f);
        }
    }

    // 패시브 마름모: 평소에도 은은히 빛나고, 중첩이 쌓일수록 밝아지며, 가득 차면 박동한다. 여세는 발동할 때 번쩍인다
    private void RefreshPassiveStyle()
    {
        if (_slot != SkillSlot.Passive)
        {
            return;
        }

        int stacks = _stacks != null ? _stacks() : 0;
        int max = _maxStacks != null ? _maxStacks() : 0;
        if (_orbMana != null)
        {
            stacks = _orbMana.Count + _orbMana.ReservedCount;
            max = _orbMana.Max;
        }
        else if (_pips.Count != max)
        {
            RebuildPips(max);
        }

        bool maxed = max > 0 && stacks >= max;
        // 쌓일 땐 빠르게, 사라질 땐 서서히: 점·차오름·빛이 모두 이 보여 주는 값을 따라간다
        float speed = stacks > _shownStacks ? RiseStacksPerSecond : Mathf.Max(max, 1) / DrainSeconds;
        _shownStacks = Mathf.MoveTowards(_shownStacks, stacks, speed * Time.unscaledDeltaTime);
        float ratio = max > 0 ? Mathf.Clamp01(_shownStacks / max) : 0f;
        float now = Time.unscaledTime;
        float proc = Mathf.Clamp01((_procEndTime - now) / ProcFlashSeconds);
        float pulse = maxed ? 0.5f + 0.5f * Mathf.Sin(now * 6f) : 0f;
        Color accent = _isFuryPassive
            ? Color.Lerp(_accent, BerserkerPeakAccent, Mathf.Max(proc, ratio * (0.68f + 0.32f * pulse)))
            : _accent;
        if (_readyGlow != null)
        {
            _readyGlow.color = new Color(accent.r, accent.g, accent.b, Mathf.Clamp01(0.10f + 0.31f * ratio + 0.17f * pulse + 0.53f * proc));
        }

        if (_border != null)
        {
            _border.color = Color.Lerp(_borderColor, _borderColor * new Color(1.28f, 1.28f, 1.28f, 1f), Mathf.Max(ratio, Mathf.Max(pulse, proc)));
        }

        for (int i = 0; i < _pips.Count; i++)
        {
            // 점 하나씩 켜지고 꺼지는 정도 (사라질 때 마지막 점이 서서히 어두워진다)
            _pips[i].color = Color.Lerp(PipEmptyColor, Color.Lerp(accent, Color.white, 0.45f * pulse), Mathf.Clamp01(_shownStacks - i));
        }

        RefreshFill(ratio, pulse, accent);
        RefreshOrbs();
    }

    // 중첩이 쌓일수록 마름모 안이 아래에서 위로 차오른다 (중첩이 없는 패시브는 보이지 않는다)
    private void RefreshFill(float ratio, float pulse, Color accent)
    {
        if (_fillRoot == null)
        {
            return;
        }

        bool visible = _stacks != null;
        if (_fillRoot.gameObject.activeSelf != visible)
        {
            _fillRoot.gameObject.SetActive(visible);
        }

        if (!visible)
        {
            _fillShown = 0f;
            return;
        }

        _fillShown = ratio;
        _fillBody.sizeDelta = new Vector2(0f, _fillShown * _fillRoot.rect.height);
        _fillImage.color = new Color(accent.r, accent.g, accent.b, 0.21f + 0.09f * pulse);
        var edge = Color.Lerp(accent, Color.white, _isFuryPassive ? 0.24f : 0.5f);
        edge.a = _fillShown > 0.01f ? 0.95f : 0f;
        _fillEdge.color = edge;
    }

    private void RefreshOrbCost()
    {
        int cost = _cooldowns != null ? _cooldowns.GetOrbCost(_slot) : 0;
        if (cost != _shownOrbCost)
        {
            RebuildOrbCost(cost);
        }

        int available = _cooldowns != null ? _cooldowns.AvailableOrbCount : 0;
        int emptySlots = Mathf.Max(0, cost - available);
        for (int i = 0; i < _orbCostGems.Count; i++)
        {
            _orbCostGems[i].enabled = i >= emptySlots;
        }
    }

    private void RebuildOrbCost(int cost)
    {
        _shownOrbCost = cost;
        _orbCostGems.Clear();
        if (_orbCostRow != null)
        {
            _orbCostRow.gameObject.SetActive(false);
            Destroy(_orbCostRow.gameObject);
            _orbCostRow = null;
        }

        if (cost <= 0)
        {
            return;
        }

        _orbCostRow = UI_StarShine.CreateRect("OrbCost", transform);
        _orbCostRow.anchorMin = _orbCostRow.anchorMax = new Vector2(0.5f, 1f);
        _orbCostRow.anchoredPosition = new Vector2(0f, -4f);

        float slotWidth = ((RectTransform)transform).rect.width;
        float diameter = Mathf.Max(1f, Mathf.Min(11f, slotWidth / cost - 6f));
        float spacing = diameter + 6f;
        _orbCostSocket ??= UI_StarShine.DrawSprite(48, OrbCostSocketPixel);
        _orbCostGem ??= UI_StarShine.DrawSprite(48, OrbCostGemPixel);
        for (int i = 0; i < cost; i++)
        {
            Image socket = UIKit.CreateImage("Socket", _orbCostRow, _orbCostSocket, Color.white);
            socket.rectTransform.anchoredPosition = new Vector2((i - (cost - 1) * 0.5f) * spacing, 0f);
            socket.rectTransform.sizeDelta = new Vector2(diameter + 4f, diameter + 3f);
            Image gem = UIKit.CreateImage("Gem", socket.transform, _orbCostGem, Color.white);
            gem.rectTransform.sizeDelta = Vector2.one * diameter;
            _orbCostGems.Add(gem);
        }
    }

    // 마법사 구슬 비용 표시의 보석 (보라)
    private static Color OrbCostGemPixel(float x, float y)
    {
        return GemPixel(x, y, new Color(0.29f, 0.14f, 0.48f), new Color(0.77f, 0.60f, 0.94f));
    }

    // 보석 한 알: shadow는 어두운 면, lit는 밝은 면 색 (구슬 비용 표시와 충전 점이 색만 달리해 같이 쓴다)
    private static Color GemPixel(float x, float y, Color shadow, Color lit)
    {
        float depth = Mathf.Min(0.83f - Mathf.Abs(x), 0.94f - Mathf.Abs(y) - Mathf.Abs(x) * 0.54f);
        float centerDepth = Mathf.Min(0.37f - Mathf.Abs(x), 0.47f - Mathf.Abs(y) - Mathf.Abs(x) * 0.54f);
        float faceLight = y > Mathf.Abs(x) * 0.45f ? 0.93f : x < 0f ? 0.68f : 0.22f;
        var facet = Color.Lerp(shadow, lit, faceLight);
        var center = Color.Lerp(lit, shadow, Mathf.Clamp01(0.38f - y * 0.42f));
        var color = Color.Lerp(facet, center, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(centerDepth * 22f)));
        color.a = Mathf.Clamp01(depth * 23f);
        return color;
    }

    private static Color OrbCostSocketPixel(float x, float y)
    {
        float side = Mathf.Abs(x);
        float depth = Mathf.Min(0.87f - Mathf.Abs(y), 0.95f - side - Mathf.Abs(y) * 0.45f);
        float edge = Mathf.Clamp01(depth * 20f);
        float seam = Mathf.Clamp01((0.16f - depth) * 11f);
        float highlight = y > 0f ? 0.32f : 0.16f;
        float shade = Mathf.Lerp(0.075f + Mathf.PerlinNoise(x * 8f + 11f, y * 4f + 9f) * 0.035f, highlight, seam);
        return new Color(shade, shade * 0.96f, shade * 0.97f, edge);
    }

    private void RefreshCharges(int maxCharges, int charges)
    {
        if (_chargeBadge == null)
        {
            return;
        }

        if (_stacks != null)
        {
            // 점으로 이미 보이니 숫자 배지는 중첩이 있을 때만 띄운다
            int stacks = _stacks();
            bool visible = stacks > 0;
            if (_chargeBadge.gameObject.activeSelf != visible)
            {
                _chargeBadge.gameObject.SetActive(visible);
            }

            if (visible)
            {
                bool full = stacks >= _maxStacks();
                _chargeText.text = stacks.ToString();
                _chargeText.color = full ? Color.white : _accent;
                _chargeBadge.color = full ? new Color(_accent.r * 0.6f, _accent.g * 0.3f, _accent.b * 0.3f, 0.95f) : new Color(0.06f, 0.05f, 0.06f, 0.95f);
            }

            return;
        }

        // 숫자 배지 대신 충전 점으로 보여 준다
        if (_chargeBadge.gameObject.activeSelf)
        {
            _chargeBadge.gameObject.SetActive(false);
        }

        RefreshChargeGems(maxCharges, charges);
    }

    // 충전이 2회 이상인 칸만 칸 위쪽에 충전 점을 놓는다: 쓸 수 있는 충전은 켜진 보석, 돌아오는 중인 충전은 차오르는 보석, 나머지는 빈 받침
    private void RefreshChargeGems(int maxCharges, int charges)
    {
        int count = maxCharges > 1 ? maxCharges : 0;
        ClassType? heroClass = HeroClass();
        if (count != _shownChargeCount || heroClass != _shownChargeClass)
        {
            RebuildChargeGems(count, heroClass);
        }

        if (count == 0)
        {
            return;
        }

        float remaining = _cooldowns != null ? _cooldowns.GetRemaining(_slot) : 0f;
        float duration = _cooldowns != null ? _cooldowns.GetDuration(_slot) : 0f;
        float progress = remaining > 0f && duration > 0f ? 1f - Mathf.Clamp01(remaining / duration) : 0f;

        // 충전이 하나 늘면 그 보석이 톡 튄다
        float now = Time.unscaledTime;
        if (charges > _lastChargeCount && _lastChargeCount >= 0)
        {
            _gemPopIndex = charges - 1;
            _gemPopEndTime = now + GemPopSeconds;
        }

        _lastChargeCount = charges;

        // 11/29: 찬 충전은 꽉 찬 보석, 돌아오는 중인 충전은 아래에서 위로 차오르는 보석 (스택처럼 하나씩 찬다), 나머지는 빈 받침
        for (int i = 0; i < _chargeGems.Count; i++)
        {
            Image gem = _chargeGems[i];
            bool full = i < charges;
            bool filling = i == charges && remaining > 0f;
            gem.enabled = (full || filling) && i < count;
            gem.fillAmount = full ? 1f : progress;
            gem.color = full ? Color.white : new Color(1f, 1f, 1f, ChargingGemAlpha);
            float pop = i == _gemPopIndex ? Mathf.Clamp01((_gemPopEndTime - now) / GemPopSeconds) : 0f;
            gem.rectTransform.localScale = Vector3.one * (1f + (GemPopScale - 1f) * Mathf.Sin(pop * Mathf.PI));
        }
    }

    private void RebuildChargeGems(int count, ClassType? heroClass)
    {
        _shownChargeCount = count;
        _shownChargeClass = heroClass;
        _lastChargeCount = -1;   // 새로 만든 보석은 튀지 않는다
        _gemPopIndex = -1;
        _chargeGems.Clear();
        if (_chargeRow != null)
        {
            _chargeRow.gameObject.SetActive(false);
            Destroy(_chargeRow.gameObject);
            _chargeRow = null;
        }

        if (count <= 0)
        {
            return;
        }

        _chargeRow = UI_StarShine.CreateRect("ChargeGems", transform);
        _chargeRow.anchorMin = _chargeRow.anchorMax = new Vector2(0.5f, 1f);
        _chargeRow.anchoredPosition = new Vector2(0f, -4f);

        float slotWidth = ((RectTransform)transform).rect.width;
        float diameter = Mathf.Max(1f, Mathf.Min(11f, slotWidth / count - 6f));
        float spacing = diameter + 6f;
        _orbCostSocket ??= UI_StarShine.DrawSprite(48, OrbCostSocketPixel);
        Sprite gemSprite = ChargeGemSprite(heroClass);
        for (int i = 0; i < count; i++)
        {
            Image socket = UIKit.CreateImage("Socket", _chargeRow, _orbCostSocket, Color.white);
            socket.raycastTarget = false;
            socket.rectTransform.anchoredPosition = new Vector2((i - (count - 1) * 0.5f) * spacing, 0f);
            socket.rectTransform.sizeDelta = new Vector2(diameter + 4f, diameter + 3f);
            Image gem = UIKit.CreateImage("Gem", socket.transform, gemSprite, Color.white);
            gem.raycastTarget = false;
            gem.type = Image.Type.Filled;
            gem.fillMethod = Image.FillMethod.Vertical;
            gem.fillOrigin = (int)Image.OriginVertical.Bottom;
            gem.rectTransform.sizeDelta = Vector2.one * diameter;
            _chargeGems.Add(gem);
        }
    }

    // 이 칸을 쓰는 영웅의 직업 (알 수 없으면 null)
    private ClassType? HeroClass()
    {
        return _cooldowns != null && _cooldowns.TryGetComponent(out PlayerMovement movement) && movement.ClassStats != null
            ? movement.ClassStats.ClassType
            : null;
    }

    private static Sprite ChargeGemSprite(ClassType? heroClass)
    {
        if (heroClass == null)
        {
            return _chargeGemDefault ??= UI_StarShine.DrawSprite(48, (x, y) => GemPixel(x, y, new Color(0.45f, 0.30f, 0.10f), new Color(0.98f, 0.82f, 0.45f)));
        }

        if (!ChargeGemSprites.TryGetValue(heroClass.Value, out Sprite sprite) || sprite == null)
        {
            (Color shadow, Color lit) = heroClass.Value switch
            {
                ClassType.Berserker => (new Color(0.42f, 0.10f, 0.10f), new Color(0.95f, 0.50f, 0.38f)),   // 불씨 구리
                ClassType.Crossbow => (new Color(0.10f, 0.30f, 0.26f), new Color(0.55f, 0.92f, 0.80f)),    // 청록
                _ => (new Color(0.29f, 0.14f, 0.48f), new Color(0.77f, 0.60f, 0.94f)),                     // 비전 보라 (구슬 비용 표시와 같다)
            };
            sprite = UI_StarShine.DrawSprite(48, (x, y) => GemPixel(x, y, shadow, lit));
            ChargeGemSprites[heroClass.Value] = sprite;
        }

        return sprite;
    }

    // 다시 쓸 수 있게 된 순간 칸 뒤가 직업색으로 번쩍이고 사라진다 (테두리 게이지 반짝임과 같은 시간)
    private void RefreshReadyGlow()
    {
        if (_readyGlow == null || _slot == SkillSlot.Passive)
        {
            return;
        }

        float flashLeft = Mathf.Clamp01((_readyFlashEndTime - Time.unscaledTime) / ReadyFlashSeconds);
        float boostLeft = Mathf.Clamp01((_boostEndTime - Time.unscaledTime) / BoostFlashSeconds);
        var glow = Color.Lerp(_ringColor, Color.white, 0.4f * boostLeft);
        _readyGlow.color = new Color(glow.r, glow.g, glow.b, Mathf.Max(0.8f * flashLeft, 0.9f * boostLeft));
        if (_icon != null)
        {
            // 처음엔 빠르게 커졌다가 원래 크기로 돌아오고, 그동안 쿨타임으로 어두워진 그림도 잠깐 환해진다
            _icon.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, BoostIconScale, Mathf.Sin(boostLeft * Mathf.PI));
            if (boostLeft > 0f && _icon.sprite != null)
            {
                _icon.color = Color.Lerp(_icon.color, Color.white, boostLeft);
            }
        }
    }

    /// <summary>특성이 이 스킬의 대기시간을 줄이거나 초기화했을 때 칸을 한 번 반짝인다.</summary>
    public void FlashTraitBoost()
    {
        _boostEndTime = Time.unscaledTime + BoostFlashSeconds;
    }

    // 쿨타임 중에는 흐른 비율만큼 채우고, 끝난 순간에는 가득 찬 채로 살짝 커지며 사라진다
    private void RefreshRing(bool isCooling, float progress, float alpha = 1f)
    {
        if (_cooldownRing == null)
        {
            return;
        }

        if (_wasCooling && !isCooling)
        {
            _readyFlashEndTime = Time.unscaledTime + ReadyFlashSeconds;
        }

        _wasCooling = isCooling;

        if (isCooling)
        {
            _readyFlashEndTime = 0f;
            Color ring = _ringColor;
            ring.a *= alpha;
            Show(progress, ring, 1f);
            return;
        }

        float flashLeft = (_readyFlashEndTime - Time.unscaledTime) / ReadyFlashSeconds;
        if (flashLeft <= 0f)
        {
            _cooldownRing.enabled = false;
            return;
        }

        var flash = Color.Lerp(_ringColor, Color.white, 0.25f * flashLeft);
        flash.a = _ringColor.a * flashLeft;
        Show(1f, flash, Mathf.Lerp(ReadyFlashScale, 1f, flashLeft));
    }

    private void Show(float fill, Color color, float scale)
    {
        _cooldownRing.enabled = true;
        _cooldownRing.fillAmount = fill;
        _cooldownRing.color = color;
        _cooldownRing.rectTransform.localScale = Vector3.one * scale;
    }
}
