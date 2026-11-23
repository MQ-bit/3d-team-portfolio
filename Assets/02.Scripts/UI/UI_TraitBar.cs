using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// 스킬 칸에서 바로 특성을 찍는 간이 특성 화면 (스킬 트리 대신).
/// - 스킬 바 위에 남은 특성 포인트와 지금 레벨의 스킬 피해 배율을 보여 준다 (레벨 글자는 ExpBarOverlay).
/// - 특성이 있는 칸(평타·우클릭·회피·Q·E·R·패시브)이 버튼이 된다. 찍을 특성이 있고 포인트가 되면 노란 테두리·빛·별로 반짝이고 누를 수 있다.
///   평소(포인트 부족, 다 찍음)에는 눌리지 않는다. 잠긴 스킬은 해금 레벨을 덮어 보여 준다.
/// - 11/23 특성 개편: 칸마다 특성은 하나다. 누르면 칸 위로 그 칸의 특성(2~3개)이 모두 갈라져 뜨고, 하나를 고르면 사고 닫힌다.
///   여는 동안 게임이 멈춘다. 아이콘은 TraitIconSet에서 읽고, 없으면 스킬 아이콘에 A·B·C 표시를 얹는다. 설명은 마우스를 올리면 뜬다.
/// - 산 칸은 칸 위 점과 "완료" 표시로 보여 주고, 다시 누르면 그 칸의 다른 특성으로 무료로 바꾼다 (반짝임 없음). 남은 쿨타임은 그대로다.
/// 11/23 성장 개편: 플레이어에 뼈 지갑(BoneWallet)이 있으면 포인트 대신 뼈로 산다. 잠긴 Q·E·R 칸은 "뼈 N 해금"을 덮어 보여 주고,
/// 뼈가 되면 반짝이며 눌러서 바로 연다. 특성 가격도 뼈(BoneEconomyData)다.
/// 바로 구매 (11/23): Ctrl을 누른 채 그 칸의 키(Q·E·R, 패시브 T, 회피 Space, 평타 좌클릭, 우클릭)를 누르거나, 뼈가 될 때 빛나는 칸을 마우스로 누르면 그 칸을 바로 처리한다.
///   잠김 → 해금, 특성이 하나뿐인 칸 → 바로 배움. 고를 특성이 여럿이거나 교체면 선택 팝업이 뜬다.
///   Ctrl을 누르고 있는 동안 뼈를 쓸 칸에만 단축키가 뜨고(살 수 있으면 금색, 모자라면 회색), 그동안 스킬·공격은 나가지 않는다 (PlayerDeviceInput).
/// 특성은 플레이어 전용이다. 조작 중인 플레이어 몸의 TraitBook·SkillBook·ILeveling을 읽고, 없으면 아무것도 보이지 않는다.
/// HUD_Canvas 바로 아래(화면 전체 크기)에 붙인다. 표시물은 코드로 만든다 (따로 넣을 에셋 없음). 수치는 TraitData·SkillRulesData에서 읽는다.
/// </summary>
public class UI_TraitBar : MonoBehaviour
{
    // ---- 연출 파라미터 (게임플레이 수치 아님)
    private const float RefreshInterval = 0.2f;
    private const int PopupSortingOrder = 60; // HUD 위, 조작 안내(90)·결과 화면(100) 아래
    private const float FramePadding = 7f;
    private const float FramePulseSpeed = 5f;
    private const float HoverScale = 1.07f;
    private const float CardHoverScale = 1.03f;
    private const float PipSize = 11f;
    private const float PipOffsetY = 9f;
    private const float CardWidth = 180f;
    private const float CardHeight = 210f;
    private const float IconSize = 104f;
    private const float TooltipWidth = 320f;
    private const float CardGap = 22f;
    private const float SplitHeight = 46f;
    private const float LineWidth = 3f;
    private const float ScreenMargin = 16f;
    private const float PopupFadeSeconds = 0.12f;
    private const float FlashSeconds = 1.3f;
    private const float FlashRise = 46f;
    private const float FlashPopScale = 1.22f;
    private const int TitleSize = 22;
    private const int BodySize = 16;
    private const int SmallSize = 15;

    private static readonly Color FrameYellow = new(1f, 0.84f, 0.2f, 1f);
    private static readonly Color Gold = new(0.77f, 0.66f, 0.44f, 1f);
    private static readonly Color Cream = new(0.93f, 0.89f, 0.8f, 1f);
    private static readonly Color Muted = new(0.63f, 0.59f, 0.53f, 1f);
    private static readonly Color Accent = new(1f, 0.82f, 0.3f, 1f);
    private static readonly Color DoneGreen = new(0.55f, 0.85f, 0.45f, 1f);
    private static readonly Color PanelColor = new(0.11f, 0.094f, 0.125f, 0.96f);
    private static readonly Color PanelHoverColor = new(0.2f, 0.16f, 0.1f, 0.98f);
    private static readonly Color DimColor = new(0.03f, 0.02f, 0.05f, 0.55f);
    private static readonly Color LockColor = new(0.02f, 0.02f, 0.03f, 0.82f);
    private static readonly Color IconBackColor = new(0.05f, 0.04f, 0.04f, 1f);
    private static readonly Color TooltipColor = new(0.07f, 0.06f, 0.08f, 0.97f);
    private static readonly Color BadgeColor = new(0.16f, 0.32f, 0.14f, 0.95f);

    private static readonly TraitTier[] TierOrder = { TraitTier.Basic, TraitTier.Extra, TraitTier.Ultimate };

    [Tooltip("특성을 찍을 스킬 칸 (Q·E·R·패시브). 그 직업에 이 칸의 특성이 없으면 아무 표시도 하지 않는다")]
    [SerializeField] private UI_SkillSlot[] _slots;
    [Tooltip("남은 특성 포인트 글자 위치 (화면 아래 가운데 기준, 1920×1080 기준 px)")]
    [SerializeField] private Vector2 _pointsOffset = new(0f, 160f);
    [Tooltip("비우면 Unity 기본 폰트(LegacyRuntime)")]
    [SerializeField] private Font _font;
    [Tooltip("특성 아이콘 목록 (06.ScriptableObjects/UI/TraitIconSet). 없는 특성은 스킬 아이콘에 단계 표시를 얹는다")]
    [SerializeField] private TraitIconSet _icons;

    private enum Mode
    {
        None,   // 이 칸에 특성이 없음
        Locked, // 스킬이 아직 잠김
        Buy,    // 다음 단계 특성을 살 차례
        Swap,   // 다 샀고 Q·E 선택지를 바꿀 수 있음
        Done,   // 다 샀음
    }

    private sealed class UI_SlotView
    {
        public UI_SkillSlot Slot;
        public RectTransform Rect;
        public UI_StarShine Shine;
        public Image Frame;
        public GameObject LockCover;
        public Text LockText;
        public Image LockIcon;
        public Text KeyHint;
        public RectTransform PipRoot;
        public GameObject DoneBadge;
        public UI_ClickTarget Click;
        public Text Flash;
        public float FlashEndTime;

        public Mode Mode;
        public bool CanBuy;
        public readonly List<TraitData> Options = new();
    }

    private struct CardView
    {
        public UI_ClickTarget Click;
        public Image Image;
        public Color BaseColor;
        public bool CanClick;
        public TraitData Trait;
    }

    private RectTransform _tooltip;
    private Text _tooltipText;

    private static Sprite _roundSprite;
    private static Sprite _frameSprite;

    private readonly List<CardView> _cards = new();

    private readonly List<UI_SlotView> _views = new();
    private readonly List<TraitData> _scratch = new();
    private Font _resolvedFont;
    private Text _pointsText;

    private GameObject _body;
    private TraitBook _book;
    private SkillBook _skillBook;
    private ILeveling _leveling;
    private float _nextRefreshTime;

    // 팝업
    private Canvas _popupCanvas;
    private RectTransform _popupRoot;
    private CanvasGroup _popupGroup;
    private RectTransform _popupContent;
    private UI_SlotView _openView;
    private bool _disabledInput;
    private float _popupAlpha;
    private bool _showLevel;

    private void Awake()
    {
        _resolvedFont = _font != null ? _font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        EnsureSprites();
        BuildPointsText();
        if (_slots != null)
        {
            foreach (UI_SkillSlot slot in _slots)
            {
                if (slot != null)
                {
                    _views.Add(BuildSlotView(slot));
                }
            }
        }

        BuildPopup();
    }

    private void Start()
    {
        // 칸·카드 클릭은 EventSystem이 있어야 받는다. 던전은 Run 프리팹에 있지만 시험 씬에는 없을 수 있다
        if (EventSystem.current == null && FindFirstObjectByType<EventSystem>() == null)
        {
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        // 레벨 글자는 경험치 바(ExpBarOverlay)가 보여 준다. 없는 씬에서는 여기서 같이 보여 준다
        _showLevel = FindFirstObjectByType<ExpBarOverlay>() == null;
    }

    private void OnDisable()
    {
        ClosePopup();
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        if (now >= _nextRefreshTime)
        {
            _nextRefreshTime = now + RefreshInterval;
            FollowPlayer();
            RefreshAll();
        }

        AnimateSlots(now);
        UpdatePopup();
        UpdateShortcuts();
    }

    // ---------------------------------------------------------------- 단축키 바로 구매

    private void UpdateShortcuts()
    {
        Keyboard keyboard = Keyboard.current;
        bool held = keyboard != null && IsShopHeld(keyboard) && HasPlayer && !TimeControl.IsPaused;
        foreach (UI_SlotView view in _views)
        {
            // 뼈를 쓸 칸(잠김·안 산 특성)에만 단축키를 띄운다: 지금 살 수 있으면 금색, 뼈가 모자라면 회색.
            // 이미 산 칸(무료 교체)·다 찬 칸은 띄우지 않는다
            bool needsBones = view.Mode == Mode.Buy || view.Mode == Mode.Locked;
            bool showHint = held && needsBones;
            if (view.KeyHint == null)
            {
                continue;
            }

            if (view.KeyHint.gameObject.activeSelf != showHint)
            {
                view.KeyHint.gameObject.SetActive(showHint);
            }

            if (showHint)
            {
                view.KeyHint.color = view.CanBuy ? Accent : Muted;
            }
        }

        if (!held || _openView != null)
        {
            return;
        }

        Mouse mouse = Mouse.current;
        // 스킬 바 칸을 Ctrl+클릭한 것은 칸 클릭(OnSlotClicked)이 처리하므로 좌클릭 단축키로 또 사지 않는다
        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        foreach (UI_SlotView view in _views)
        {
            if (WasShortcutPressed(view.Slot.Slot, keyboard, mouse, overUi))
            {
                BuyNext(view);
                return;
            }
        }
    }

    // Ctrl과 함께 누르는 칸별 키: Q·E·R, 패시브 T, 회피 Space, 평타 좌클릭, 우클릭
    private static bool WasShortcutPressed(SkillSlot slot, Keyboard keyboard, Mouse mouse, bool pointerOverUi)
    {
        return slot switch
        {
            SkillSlot.Q => keyboard.qKey.wasPressedThisFrame,
            SkillSlot.E => keyboard.eKey.wasPressedThisFrame,
            SkillSlot.R => keyboard.rKey.wasPressedThisFrame,
            SkillSlot.Passive => keyboard.tKey.wasPressedThisFrame,
            SkillSlot.Dodge => keyboard.spaceKey.wasPressedThisFrame,
            SkillSlot.Basic => mouse != null && !pointerOverUi && mouse.leftButton.wasPressedThisFrame,
            SkillSlot.Heavy => mouse != null && mouse.rightButton.wasPressedThisFrame,
            _ => false,
        };
    }

    private static string ShortcutLabel(SkillSlot slot)
    {
        return slot switch
        {
            SkillSlot.Passive => "Ctrl+T",
            SkillSlot.Dodge => "Ctrl+Space",
            SkillSlot.Basic => "Ctrl+좌클릭",
            SkillSlot.Heavy => "Ctrl+우클릭",
            _ => "Ctrl+" + slot,
        };
    }

    /// <summary>Ctrl(좌·우)을 누르고 있는지. 이 동안 PlayerDeviceInput은 스킬·회피·평타·우클릭을 막는다 (핑은 G 하나라 겹치지 않는다).</summary>
    public static bool IsShopHeld(Keyboard keyboard) => keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;


    // 그 칸을 처리한다: 잠김 → 해금, 안 산 칸 → 특성이 하나면 바로 사고 여럿이면 팝업, 산 칸 → 교체 팝업
    private void BuyNext(UI_SlotView view)
    {
        RefreshAll();
        switch (view.Mode)
        {
            case Mode.Locked:
                if (view.CanBuy && Wallet != null && Wallet.TryUnlock(view.Slot.Slot))
                {
                    PlayFlash(view, "해금!");
                    RefreshAll();
                    return;
                }

                Deny(view);
                return;

            case Mode.Buy:
                if (!view.CanBuy)
                {
                    Deny(view);
                    return;
                }

                // 고를 특성이 하나뿐이면 팝업 없이 바로 산다
                if (view.Options.Count == 1 && _book.TryLearn(view.Options[0]))
                {
                    PlayFlash(view, "특성 획득!");
                    RefreshAll();
                    return;
                }

                OpenPopup(view);
                return;

            case Mode.Swap:
                OpenPopup(view);
                return;

            default:
                PlayFlash(view, "다 배웠다");
                return;
        }
    }

    private void Deny(UI_SlotView view)
    {
        view.Flash.text = "뼈가 모자라다";
        view.Flash.color = Muted;
        view.FlashEndTime = Time.unscaledTime + FlashSeconds;
        SoundManager.Play(SoundId.UI_Denied);
    }

    // ---------------------------------------------------------------- 플레이어

    // 특성은 플레이어 전용이다. Party의 플레이어(조작 중인 몸)를 따라가고, 등록 전이면 키 입력을 읽는 PlayerSkill을 쓴다
    private void FollowPlayer()
    {
        GameObject body = null;
        ILeveling leveling = null;
        if (Party.HasPlayer && Party.Player.Object != null)
        {
            body = Party.Player.Object;
            leveling = Party.Player.Leveling;
        }
        else
        {
            var controlled = PlayerSkill.FindControlled();
            body = controlled != null ? controlled.gameObject : null;
        }

        if (body == _body && (_leveling != null || body == null))
        {
            return;
        }

        if (body != _body)
        {
            ClosePopup();
        }

        _body = body;
        _book = null;
        _skillBook = null;
        _leveling = leveling;
        if (body != null)
        {
            body.TryGetComponent(out _book);
            body.TryGetComponent(out _skillBook);
            if (_leveling == null)
            {
                body.TryGetComponent(out _leveling);
            }
        }
    }

    private bool HasPlayer => _body != null && _book != null && _leveling != null;

    // ---------------------------------------------------------------- 상태

    private void RefreshAll()
    {
        bool hasPlayer = HasPlayer;
        // 팝업이 열려 있으면 카드 밑에 깔리므로 숨긴다 (팝업 머리글에 남은 포인트가 있다)
        // 뼈 지갑이면 스킬 칸 위 안내 글자를 띄우지 않는다 (11/23, 뼈 수는 화면 위 판에 있다)
        _pointsText.gameObject.SetActive(hasPlayer && _openView == null && Wallet == null);
        if (hasPlayer)
        {
            string pointColor = _leveling.TraitPoints > 0 ? "#FFD54A" : "#A09686";
            if (Wallet != null)
            {
                _pointsText.text = string.Empty;
            }
            else
            {
                float multiplier = _skillBook != null ? _skillBook.DamageMultiplier : 1f;
                string level = _showLevel ? $"<color=#F2E09E><b>Lv. {_leveling.Level}</b></color>    " : string.Empty;
                _pointsText.text = level + $"특성 포인트 <color={pointColor}><b>{_leveling.TraitPoints}</b></color>" +
                                   $"    스킬 피해 <color=#F0E2C0>×{multiplier:0.00}</color>";
            }
        }

        foreach (UI_SlotView view in _views)
        {
            Evaluate(view, hasPlayer);
            ApplySlotVisual(view);
        }

        // 열어 둔 칸의 상태가 바뀌어(레벨 업, 조작 전환) 더 할 것이 없으면 닫는다
        if (_openView != null && !IsInteractable(_openView))
        {
            ClosePopup();
        }
    }

    private void Evaluate(UI_SlotView view, bool hasPlayer)
    {
        view.Options.Clear();
        view.CanBuy = false;
        view.Mode = Mode.None;
        if (!hasPlayer)
        {
            return;
        }

        SkillSlot slot = view.Slot.Slot;
        _scratch.Clear();
        foreach (TraitData trait in _book.Traits)
        {
            if (trait != null && trait.Slot == slot)
            {
                _scratch.Add(trait);
            }
        }

        if (_scratch.Count == 0)
        {
            return;
        }

        if (_skillBook != null && !_skillBook.IsUnlocked(slot))
        {
            view.Mode = Mode.Locked;
            // 뼈 지갑이면 잠긴 칸을 뼈로 바로 연다
            view.CanBuy = Wallet != null && Wallet.CanAfford(Wallet.GetUnlockCost(slot));
            return;
        }

        // 11/23 특성 개편: 칸마다 특성 하나. 아직 안 샀으면 전부 중에서 하나를 사고, 샀으면 그 안에서 무료로 바꾼다
        foreach (TraitTier tier in TierOrder)
        {
            CollectTier(tier, view.Options);
        }

        if (!_book.IsOwned(slot))
        {
            view.Mode = Mode.Buy;
            foreach (TraitData trait in view.Options)
            {
                view.CanBuy |= _book.CanLearn(trait);
            }

            return;
        }

        view.Mode = view.Options.Count > 1 ? Mode.Swap : Mode.Done;
    }

    // 한 단계(Tier)의 특성을 ChoiceIndex 순서로 덧붙인다. 카드 순서를 데이터 순서와 상관없이 일정하게 둔다
    private void CollectTier(TraitTier tier, List<TraitData> into)
    {
        int start = into.Count;
        foreach (TraitData trait in _scratch)
        {
            if (trait.Tier == tier)
            {
                into.Add(trait);
            }
        }

        into.Sort(start, into.Count - start, Comparer<TraitData>.Create((a, b) => a.ChoiceIndex.CompareTo(b.ChoiceIndex)));
    }

    private static bool IsInteractable(UI_SlotView view) => ((view.Mode == Mode.Buy || view.Mode == Mode.Locked) && view.CanBuy) || view.Mode == Mode.Swap;

    /// <summary>플레이어의 뼈 지갑 (11/23 성장 개편). 예전 레벨 씬이면 null.</summary>
    private BoneWallet Wallet => _leveling as BoneWallet;

    // 가격 글자: 뼈면 "30 뼈", 예전 포인트면 "1P"
    private string PriceText(int price) => Wallet != null ? $"{price} 뼈" : $"{price}P";

    // ---------------------------------------------------------------- 칸 표시

    private void ApplySlotVisual(UI_SlotView view)
    {
        bool visible = view.Mode != Mode.None;
        view.Click.Interactable = IsInteractable(view);
        view.Click.gameObject.SetActive(visible);
        view.LockCover.SetActive(view.Mode == Mode.Locked);
        if (view.Mode == Mode.Locked && _skillBook != null)
        {
            bool bones = Wallet != null;
            view.LockIcon.gameObject.SetActive(bones);
            view.LockText.rectTransform.anchoredPosition = bones ? new Vector2(0f, -7f) : Vector2.zero;
            view.LockText.text = bones
                ? $"{Wallet.GetUnlockCost(view.Slot.Slot)}\n<size={SmallSize - 4}>해금</size>"
                : $"Lv. {_skillBook.GetUnlockLevel(view.Slot.Slot)}\n해금";
        }

        // 11/23: 칸마다 특성이 하나라 산 단계 점은 쓰지 않는다 (샀는지는 "완료" 표시로 보인다)
        view.PipRoot.gameObject.SetActive(false);

        view.DoneBadge.SetActive(view.Mode == Mode.Done || view.Mode == Mode.Swap);
    }

    private void AnimateSlots(float now)
    {
        foreach (UI_SlotView view in _views)
        {
            bool shine = (view.Mode == Mode.Buy || view.Mode == Mode.Locked) && view.CanBuy && view != _openView;
            view.Shine.Tick(shine);

            // 노란 테두리: 빛과 같이 나타나 숨쉬듯 밝아진다
            float intensity = view.Shine.Intensity;
            view.Frame.enabled = intensity > 0f;
            if (intensity > 0f)
            {
                Color color = FrameYellow;
                color.a = intensity * (0.7f + 0.3f * Mathf.Sin(now * FramePulseSpeed));
                view.Frame.color = color;
            }

            float scale = view.Click.Interactable && view.Click.IsHovered ? HoverScale : 1f;

            // 방금 찍은 칸: 살짝 튀어 오르고 "업그레이드 완료" 글자가 떠오른다
            float flashLeft = (view.FlashEndTime - now) / FlashSeconds;
            bool flashing = flashLeft > 0f;
            view.Flash.gameObject.SetActive(flashing);
            if (flashing)
            {
                float t = 1f - flashLeft;
                view.Flash.rectTransform.anchoredPosition = new Vector2(0f, view.Rect.rect.height * 0.5f + 28f + FlashRise * t);
                Color color = view.Flash.color;
                color.a = Mathf.Clamp01(flashLeft * 2.5f);
                view.Flash.color = color;
                float pop = Mathf.Clamp01(1f - t * 4f);
                scale *= Mathf.Lerp(1f, FlashPopScale, pop * pop);
            }

            view.Rect.localScale = Vector3.one * scale;
        }
    }

    private void PlayFlash(UI_SlotView view, string message)
    {
        view.Flash.text = message;
        view.Flash.color = Accent;
        view.FlashEndTime = Time.unscaledTime + FlashSeconds;
    }

    // ---------------------------------------------------------------- 팝업

    private void OnSlotClicked(UI_SlotView view)
    {
        if (_openView == view)
        {
            ClosePopup();
            return;
        }

        // 다른 화면(조작 안내, 결과 화면)이 게임을 멈춘 동안에는 열지 않는다
        if (_openView == null && TimeControl.IsPaused)
        {
            return;
        }

        RefreshAll();
        if (!IsInteractable(view))
        {
            return;
        }

        // 해금·고를 것이 하나뿐인 특성은 팝업 없이 바로 산다 (Ctrl+키와 같다). 고를 게 여럿이거나 교체면 팝업
        if (view.Mode == Mode.Swap)
        {
            OpenPopup(view);
            return;
        }

        BuyNext(view);
    }

    private void OpenPopup(UI_SlotView view)
    {
        if (_openView == null)
        {
            TimeControl.Set(this, 0f);
            // 팝업을 누르는 클릭이 공격으로 나가지 않게 몸의 입력을 끈다 (다른 곳이 이미 꺼 뒀으면 건드리지 않는다)
            _disabledInput = _body != null && _body.TryGetComponent(out PlayerMovement movement) && movement.enabled;
            if (_disabledInput)
            {
                CharacterInput.SetEnabled(_body, false);
            }
        }

        _openView = view;
        BuildPopupContent(view);
        _popupRoot.gameObject.SetActive(true);
        _pointsText.gameObject.SetActive(false);
    }

    private void ClosePopup()
    {
        if (_openView == null)
        {
            return;
        }

        _openView = null;
        _popupAlpha = 0f;
        if (_popupRoot != null)
        {
            _popupRoot.gameObject.SetActive(false);
        }

        TimeControl.Release(this);
        if (_disabledInput && _body != null)
        {
            CharacterInput.SetEnabled(_body, true);
        }

        _disabledInput = false;
    }

    private void UpdatePopup()
    {
        if (_openView == null)
        {
            return;
        }

        _popupAlpha = Mathf.MoveTowards(_popupAlpha, 1f, Time.unscaledDeltaTime / PopupFadeSeconds);
        _popupGroup.alpha = _popupAlpha;

        // 누를 수 있는 카드에 마우스를 올리면 밝아지고 살짝 커진다
        foreach (CardView card in _cards)
        {
            bool hovered = card.CanClick && card.Click.IsHovered;
            card.Image.color = hovered ? PanelHoverColor : card.BaseColor;
            card.Image.rectTransform.localScale = Vector3.one * (hovered ? CardHoverScale : 1f);
        }

        UpdateTooltip();

        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if ((keyboard != null && keyboard.escapeKey.wasPressedThisFrame) ||
            (mouse != null && mouse.rightButton.wasPressedThisFrame))
        {
            ClosePopup();
        }
    }

    private void OnOptionClicked(UI_SlotView view, TraitData trait)
    {
        if (_book == null)
        {
            return;
        }

        if (view.Mode == Mode.Swap)
        {
            if (_book.TrySelect(trait))
            {
                ClosePopup();
                RefreshAll();
                PlayFlash(view, "특성 교체");
            }

            return;
        }

        if (_book.TryLearn(trait))
        {
            ClosePopup();
            RefreshAll();
            PlayFlash(view, "특성 획득!");
        }
    }

    private void BuildPopupContent(UI_SlotView view)
    {
        _cards.Clear();
        for (int i = _popupContent.childCount - 1; i >= 0; i--)
        {
            Destroy(_popupContent.GetChild(i).gameObject);
        }

        // 칸 윗변 가운데를 기준으로 위에 펼친다
        Vector3 slotTop = view.Rect.TransformPoint(new Vector3(view.Rect.rect.center.x, view.Rect.rect.yMax, 0f));
        Camera eventCamera = _popupCanvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _popupCanvas.rootCanvas.worldCamera;
        Vector2 screen = RectTransformUtility.WorldToScreenPoint(eventCamera, slotTop);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(_popupRoot, screen, eventCamera, out Vector2 anchor);
        anchor.y += PipOffsetY + PipSize;

        int count = view.Options.Count;
        float totalWidth = count * CardWidth + (count - 1) * CardGap;
        Rect bounds = _popupRoot.rect;
        float centerX = Mathf.Clamp(anchor.x, bounds.xMin + ScreenMargin + totalWidth * 0.5f,
                                    bounds.xMax - ScreenMargin - totalWidth * 0.5f);
        float cardBottom = anchor.y + SplitHeight;
        float junctionY = anchor.y + SplitHeight * 0.5f;

        // 칸에서 올라가 둘로 갈라지는 선
        AddLine(new Vector2(anchor.x, anchor.y), new Vector2(anchor.x, junctionY));
        float firstX = centerX - totalWidth * 0.5f + CardWidth * 0.5f;
        float lastX = firstX + (count - 1) * (CardWidth + CardGap);
        AddLine(new Vector2(Mathf.Min(anchor.x, firstX), junctionY), new Vector2(Mathf.Max(anchor.x, lastX), junctionY));
        for (int i = 0; i < count; i++)
        {
            float x = firstX + i * (CardWidth + CardGap);
            AddLine(new Vector2(x, junctionY), new Vector2(x, cardBottom));
            BuildCard(view, view.Options[i], new Vector2(x, cardBottom + CardHeight * 0.5f));
        }

        BuildTooltip();

        // 머리글: 어떤 칸인지, 남은 포인트, 선택 규칙
        string key = SlotKey(view.Slot.Slot);
        string rule = view.Mode == Mode.Swap
            ? "다른 특성으로 무료 교체 (남은 쿨타임은 이어진다)"
            : count > 1
                ? "하나를 고른다 · 산 뒤에는 이 칸 안에서 무료로 바꿀 수 있다"
                : "이 칸의 특성";
        Text header = CreateText("Header", _popupContent, TitleSize, TextAnchor.LowerCenter, Cream);
        header.rectTransform.sizeDelta = new Vector2(Mathf.Max(totalWidth, 520f), 80f);
        header.rectTransform.anchoredPosition = new Vector2(centerX, cardBottom + CardHeight + 48f);
        header.text = $"<b>{key} 특성</b>   <size={SmallSize + 2}><color=#C4A870>{(Wallet != null ? "가진 뼈" : "남은 포인트")} {_leveling.TraitPoints}</color></size>\n" +
                      $"<size={SmallSize}><color=#A09686>{rule}</color></size>\n" +
                      $"<size={SmallSize - 1}><color=#7E766A>바깥 클릭 · 우클릭 · Esc  닫기</color></size>";
    }

    private void BuildCard(UI_SlotView view, TraitData trait, Vector2 position)
    {
        bool isSwap = view.Mode == Mode.Swap;
        bool active = _book.IsActive(trait);
        bool learned = _book.IsLearned(trait);
        bool canClick = isSwap ? !active : _book.CanLearn(trait);

        Image card = UI_StarShine.CreateImage("Card", _popupContent, _roundSprite);
        card.type = Image.Type.Sliced;
        card.color = PanelColor;
        card.raycastTarget = true;
        RectTransform rect = card.rectTransform;
        rect.sizeDelta = new Vector2(CardWidth, CardHeight);
        rect.anchoredPosition = position;

        Image border = UI_StarShine.CreateImage("Border", rect, _frameSprite);
        border.type = Image.Type.Sliced;
        border.rectTransform.anchorMin = Vector2.zero;
        border.rectTransform.anchorMax = Vector2.one;
        border.rectTransform.sizeDelta = Vector2.zero;
        border.color = active || (learned && !isSwap) ? DoneGreen : canClick ? FrameYellow : new Color(Gold.r, Gold.g, Gold.b, 0.45f);

        const float pad = 12f;
        const float iconHeight = 17f;
        bool boneIcon = Wallet != null && !isSwap;
        Text cost = CreateText("Cost", rect, SmallSize + 1, TextAnchor.UpperRight, Accent);
        Stretch(cost.rectTransform, pad, pad - 4f, pad + (boneIcon ? iconHeight + 3f : 0f), pad);
        cost.text = isSwap ? "무료" : boneIcon ? _book.PriceOf(trait).ToString() : PriceText(_book.PriceOf(trait));
        if (boneIcon)
        {
            // 가격 오른쪽에 뼈 아이콘
            Image boneImage = UIKit.CreateBoneIcon(rect, iconHeight);
            boneImage.rectTransform.anchorMin = boneImage.rectTransform.anchorMax = new Vector2(1f, 1f);
            boneImage.rectTransform.pivot = new Vector2(1f, 1f);
            boneImage.rectTransform.anchoredPosition = new Vector2(-pad, -pad + 3f);
        }

        // 특성 아이콘 (설명은 마우스를 올리면 위에 뜬다)
        Image iconFrame = UI_StarShine.CreateImage("IconFrame", rect, _roundSprite);
        iconFrame.type = Image.Type.Sliced;
        iconFrame.color = IconBackColor;
        RectTransform frameRect = iconFrame.rectTransform;
        frameRect.anchorMin = frameRect.anchorMax = new Vector2(0.5f, 1f);
        frameRect.sizeDelta = Vector2.one * IconSize;
        frameRect.anchoredPosition = new Vector2(0f, -(pad + 14f + IconSize * 0.5f));

        Image icon = UI_StarShine.CreateImage("Icon", frameRect, GetTraitIcon(view, trait, out bool hasOwnIcon));
        icon.rectTransform.sizeDelta = Vector2.one * (IconSize - 10f);
        icon.preserveAspect = true;
        bool dim = !canClick && !active && !(learned && !isSwap);
        icon.color = dim ? new Color(0.55f, 0.55f, 0.55f, 1f) : Color.white;

        Image iconBorder = UI_StarShine.CreateImage("IconBorder", frameRect, _frameSprite);
        iconBorder.type = Image.Type.Sliced;
        iconBorder.pixelsPerUnitMultiplier = 1.6f;
        iconBorder.rectTransform.anchorMin = Vector2.zero;
        iconBorder.rectTransform.anchorMax = Vector2.one;
        iconBorder.rectTransform.sizeDelta = Vector2.zero;
        iconBorder.color = border.color;
        if (!hasOwnIcon)
        {
            AddTierBadge(frameRect, view, trait);
        }

        Text title = CreateText("Title", rect, BodySize + 1, TextAnchor.UpperCenter, Cream);
        title.rectTransform.anchorMin = title.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        title.rectTransform.sizeDelta = new Vector2(CardWidth - 8f, 24f);
        title.rectTransform.anchoredPosition = new Vector2(0f, -(pad + 14f + IconSize + 18f));
        title.text = $"<b>{trait.DisplayName}</b>";

        Text status = CreateText("Status", rect, SmallSize, TextAnchor.LowerCenter, Accent);
        Stretch(status.rectTransform, 4f, CardHeight - pad - 22f, 4f, pad - 4f);
        status.text = StatusText(trait, isSwap, active, learned, canClick, out Color statusColor);
        status.color = statusColor;

        // 찍은 특성은 어둡게 하고 누를 수 없다
        if (!canClick)
        {
            card.color = new Color(PanelColor.r * 0.8f, PanelColor.g * 0.8f, PanelColor.b * 0.8f, PanelColor.a);
        }

        UI_ClickTarget click = card.gameObject.AddComponent<UI_ClickTarget>();
        click.Interactable = canClick;
        click.Clicked += () => OnOptionClicked(view, trait);
        _cards.Add(new CardView { Click = click, Image = card, BaseColor = card.color, CanClick = canClick, Trait = trait });
    }

    // 목록(TraitIconSet)에 아이콘이 있으면 그것, 없으면 그 스킬 칸의 아이콘
    private Sprite GetTraitIcon(UI_SlotView view, TraitData trait, out bool hasOwnIcon)
    {
        Sprite own = _icons != null ? _icons.Get(trait) : null;
        hasOwnIcon = own != null;
        return hasOwnIcon ? own : view.Slot.Icon;
    }

    // 스킬 아이콘을 대신 쓸 때 어떤 특성인지 구분하는 표시: 기본 / A·B(선택지 또는 궁극기 순서) / 궁극기 별
    private void AddTierBadge(RectTransform frame, UI_SlotView view, TraitData trait)
    {
        // 칸마다 하나를 고르므로 단계 대신 카드 순서(A·B·C)로 구분한다
        int index = Mathf.Max(0, view.Options.IndexOf(trait));
        string label = ((char)('A' + index)).ToString();

        Image badge = UI_StarShine.CreateImage("TierBadge", frame, _roundSprite);
        badge.type = Image.Type.Sliced;
        badge.pixelsPerUnitMultiplier = 3f;
        badge.color = new Color(0.08f, 0.06f, 0.05f, 0.95f);
        RectTransform badgeRect = badge.rectTransform;
        badgeRect.anchorMin = badgeRect.anchorMax = new Vector2(1f, 0f);
        badgeRect.sizeDelta = new Vector2(34f, 30f);
        badgeRect.anchoredPosition = new Vector2(-4f, 4f);
        Image badgeBorder = UI_StarShine.CreateImage("Border", badgeRect, _frameSprite);
        badgeBorder.type = Image.Type.Sliced;
        badgeBorder.pixelsPerUnitMultiplier = 3f;
        badgeBorder.color = Accent;
        Stretch(badgeBorder.rectTransform, 0f, 0f, 0f, 0f);
        Text text = CreateText("Label", badgeRect, SmallSize + 2, TextAnchor.MiddleCenter, Accent);
        Stretch(text.rectTransform, 0f, 0f, 0f, 0f);
        text.text = $"<b>{label}</b>";

        if (trait.Tier == TraitTier.Ultimate)
        {
            Image star = UI_StarShine.CreateImage("UltimateStar", frame, UI_StarShine.StarSprite);
            star.rectTransform.anchorMin = star.rectTransform.anchorMax = new Vector2(0f, 1f);
            star.rectTransform.sizeDelta = Vector2.one * 30f;
            star.rectTransform.anchoredPosition = new Vector2(8f, -8f);
        }
    }

    /// <summary>
    /// 특성 설명 속 스킬 이름 뒤에 그 스킬의 키를 붙이고 금색으로 강조한다 (예: "대지 베기" → "대지 베기(우클릭)").
    /// 이름은 지금 캐릭터의 스킬 칸(UI_SkillSlot.SkillName)에서 읽으므로 특성 데이터를 고칠 필요가 없다.
    /// 패시브 이름에 괄호 별칭이 있으면("전투 열기 (투지)") 별칭(투지)도 같이 찾고, 일반 이름 "평타"·"강공격"도 붙인다. 긴 이름부터 바꿔 겹침을 피한다.
    /// </summary>
    private string TagSkillNames(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var names = new List<(string Name, string Key)>();
        foreach (UI_SlotView view in _views)
        {
            string skillName = view.Slot.SkillName;
            string key = UI_SkillSlot.KeyName(view.Slot.Slot);
            if (string.IsNullOrEmpty(skillName) || key == null)
            {
                continue;
            }

            int open = skillName.IndexOf('(');
            if (open > 0 && skillName.EndsWith(")"))
            {
                names.Add((skillName.Substring(open + 1, skillName.Length - open - 2).Trim(), key));
                skillName = skillName.Substring(0, open).Trim();
            }

            names.Add((skillName, key));
        }

        // 특성 설명에 흔히 쓰는 일반 이름도 같은 키로 (스킬 이름보다 짧아 뒤에서 걸린다)
        names.Add(("평타", UI_SkillSlot.KeyName(SkillSlot.Basic)));
        names.Add(("강공격", UI_SkillSlot.KeyName(SkillSlot.Heavy)));
        names.Sort((a, b) => b.Name.Length.CompareTo(a.Name.Length));
        var result = new System.Text.StringBuilder(text.Length + 32);
        int i = 0;
        while (i < text.Length)
        {
            bool matched = false;
            foreach ((string name, string key) in names)
            {
                if (name.Length > 0 && string.CompareOrdinal(text, i, name, 0, name.Length) == 0)
                {
                    result.Append("<color=#F0C870><b>").Append(name).Append("</b>(").Append(key).Append(")</color>");
                    i += name.Length;
                    matched = true;
                    break;
                }
            }

            if (!matched)
            {
                result.Append(text[i]);
                i++;
            }
        }

        return result.ToString();
    }

    private void BuildTooltip()
    {
        Image panel = UI_StarShine.CreateImage("Tooltip", _popupContent, _roundSprite);
        panel.type = Image.Type.Sliced;
        panel.color = TooltipColor;
        _tooltip = panel.rectTransform;
        _tooltip.pivot = new Vector2(0.5f, 0f);
        _tooltip.sizeDelta = new Vector2(TooltipWidth, 80f);

        Image border = UI_StarShine.CreateImage("Border", _tooltip, _frameSprite);
        border.type = Image.Type.Sliced;
        border.color = new Color(Gold.r, Gold.g, Gold.b, 0.7f);
        Stretch(border.rectTransform, 0f, 0f, 0f, 0f);

        _tooltipText = CreateText("Text", _tooltip, BodySize, TextAnchor.UpperLeft, Cream);
        Stretch(_tooltipText.rectTransform, 14f, 10f, 14f, 10f);
        _tooltipText.horizontalOverflow = HorizontalWrapMode.Wrap;
        _tooltipText.lineSpacing = 1.1f;
        _tooltip.gameObject.SetActive(false);
    }

    // 마우스를 올린 카드 위에 이름과 설명을 띄운다
    private void UpdateTooltip()
    {
        CardView hovered = default;
        bool any = false;
        foreach (CardView card in _cards)
        {
            if (card.Click.IsHovered)
            {
                hovered = card;
                any = true;
                break;
            }
        }

        if (_tooltip == null)
        {
            return;
        }

        _tooltip.gameObject.SetActive(any);
        if (!any)
        {
            return;
        }

        _tooltip.SetAsLastSibling();
        _tooltipText.text = $"<b>{hovered.Trait.DisplayName}</b>\n<color=#C9BFAE>{TagSkillNames(hovered.Trait.Description)}</color>";
        float height = _tooltipText.preferredHeight + 20f;
        _tooltip.sizeDelta = new Vector2(TooltipWidth, height);
        RectTransform cardRect = hovered.Image.rectTransform;
        Rect bounds = _popupRoot.rect;
        float x = Mathf.Clamp(cardRect.anchoredPosition.x, bounds.xMin + ScreenMargin + TooltipWidth * 0.5f,
                              bounds.xMax - ScreenMargin - TooltipWidth * 0.5f);
        _tooltip.anchoredPosition = new Vector2(x, cardRect.anchoredPosition.y + CardHeight * 0.5f + 10f);
    }

    private string StatusText(TraitData trait, bool isSwap, bool active, bool learned, bool canClick, out Color color)
    {
        if (isSwap)
        {
            color = active ? DoneGreen : Accent;
            return active ? "적용 중" : "눌러서 교체";
        }

        if (learned)
        {
            color = DoneGreen;
            return "배움";
        }

        if (canClick)
        {
            color = Accent;
            return "눌러서 배우기";
        }

        color = Muted;
        int price = _book.PriceOf(trait);
        return _leveling.TraitPoints < price ? $"{(Wallet != null ? "뼈" : "포인트")} 부족 (필요 {price})" : "배울 수 없음";
    }

    private void AddLine(Vector2 from, Vector2 to)
    {
        Image line = UI_StarShine.CreateImage("Line", _popupContent, null);
        line.color = new Color(Gold.r, Gold.g, Gold.b, 0.85f);
        RectTransform rect = line.rectTransform;
        rect.anchoredPosition = (from + to) * 0.5f;
        Vector2 size = to - from;
        rect.sizeDelta = new Vector2(Mathf.Max(Mathf.Abs(size.x), LineWidth), Mathf.Max(Mathf.Abs(size.y), LineWidth));
        rect.SetAsFirstSibling();
    }

    private static string SlotKey(SkillSlot slot)
    {
        return slot switch
        {
            SkillSlot.Q => "Q",
            SkillSlot.E => "E",
            SkillSlot.R => "R",
            SkillSlot.Passive => "패시브",
            SkillSlot.Basic => "평타",
            SkillSlot.Heavy => "우클릭",
            SkillSlot.Dodge => "회피",
            _ => slot.ToString(),
        };
    }

    // ---------------------------------------------------------------- 만들기

    private void BuildPointsText()
    {
        _pointsText = CreateText("TraitPoints", transform, SmallSize + 5, TextAnchor.MiddleCenter, Cream);
        RectTransform rect = _pointsText.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.sizeDelta = new Vector2(600f, 30f);
        rect.anchoredPosition = _pointsOffset;
        _pointsText.gameObject.SetActive(false);
    }

    private UI_SlotView BuildSlotView(UI_SkillSlot slot)
    {
        var rect = (RectTransform)slot.transform;
        var view = new UI_SlotView { Slot = slot, Rect = rect };

        view.Shine = new UI_StarShine(rect, rect, UI_StarShine.DefaultGlowColor);

        view.Frame = UI_StarShine.CreateImage("TraitFrame", rect, _frameSprite);
        view.Frame.type = Image.Type.Sliced;
        view.Frame.rectTransform.anchorMin = Vector2.zero;
        view.Frame.rectTransform.anchorMax = Vector2.one;
        view.Frame.rectTransform.sizeDelta = Vector2.one * (FramePadding * 2f);
        view.Frame.enabled = false;

        Image cover = UI_StarShine.CreateImage("TraitLock", rect, _roundSprite);
        cover.type = Image.Type.Sliced;
        cover.color = LockColor;
        cover.rectTransform.anchorMin = Vector2.zero;
        cover.rectTransform.anchorMax = Vector2.one;
        cover.rectTransform.sizeDelta = Vector2.one * -8f;
        view.LockCover = cover.gameObject;
        view.LockText = CreateText("Label", cover.rectTransform, SmallSize, TextAnchor.MiddleCenter, Cream);
        view.LockText.fontStyle = FontStyle.Bold;
        Stretch(view.LockText.rectTransform, 0f, 0f, 0f, 0f);
        // 뼈 지갑일 때 가격 위에 뼈 아이콘 (11/23)
        view.LockIcon = UIKit.CreateBoneIcon(cover.rectTransform, 17f);
        view.LockIcon.rectTransform.anchoredPosition = new Vector2(0f, 14f);
        view.LockIcon.gameObject.SetActive(false);
        view.LockCover.SetActive(false);

        // Ctrl을 누르고 있는 동안 칸 위에 뜨는 단축키 (Ctrl+Q). 칸 위에 놓는다
        view.KeyHint = CreateText("ShopKey", rect, SmallSize - 1, TextAnchor.MiddleCenter, Accent);
        view.KeyHint.fontStyle = FontStyle.Bold;
        view.KeyHint.text = ShortcutLabel(slot.Slot);
        view.KeyHint.rectTransform.anchorMin = view.KeyHint.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        view.KeyHint.rectTransform.sizeDelta = new Vector2(120f, 24f);
        view.KeyHint.rectTransform.anchoredPosition = new Vector2(0f, PipOffsetY + PipSize + 14f);
        view.KeyHint.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
        view.KeyHint.gameObject.SetActive(false);

        view.PipRoot = UI_StarShine.CreateRect("TraitPips", rect);
        view.PipRoot.anchorMin = view.PipRoot.anchorMax = new Vector2(0.5f, 1f);
        view.PipRoot.anchoredPosition = new Vector2(0f, PipOffsetY);
        view.PipRoot.sizeDelta = new Vector2(80f, PipSize);
        view.PipRoot.gameObject.SetActive(false);

        Image badge = UI_StarShine.CreateImage("TraitDone", rect, _roundSprite);
        badge.type = Image.Type.Sliced;
        badge.color = BadgeColor;
        RectTransform badgeRect = badge.rectTransform;
        badgeRect.anchorMin = badgeRect.anchorMax = new Vector2(1f, 1f);
        badgeRect.sizeDelta = new Vector2(44f, 22f);
        badgeRect.anchoredPosition = new Vector2(-6f, -4f);
        Text badgeText = CreateText("Label", badgeRect, SmallSize - 2, TextAnchor.MiddleCenter, DoneGreen);
        Stretch(badgeText.rectTransform, 0f, 0f, 0f, 0f);
        badgeText.text = "<b>완료</b>";
        view.DoneBadge = badge.gameObject;
        view.DoneBadge.SetActive(false);

        view.Flash = CreateText("TraitFlash", rect, TitleSize, TextAnchor.MiddleCenter, Accent);
        view.Flash.rectTransform.sizeDelta = new Vector2(260f, 34f);
        view.Flash.gameObject.SetActive(false);

        // 칸 전체를 덮는 투명한 클릭 영역 (맨 위)
        Image hit = UI_StarShine.CreateImage("TraitButton", rect, null);
        hit.color = Color.clear;
        hit.raycastTarget = true;
        hit.rectTransform.anchorMin = Vector2.zero;
        hit.rectTransform.anchorMax = Vector2.one;
        hit.rectTransform.sizeDelta = Vector2.zero;
        view.Click = hit.gameObject.AddComponent<UI_ClickTarget>();
        view.Click.Interactable = false;
        view.Click.Clicked += () => OnSlotClicked(view);
        hit.gameObject.SetActive(false);

        view.Flash.rectTransform.SetAsLastSibling();
        return view;
    }

    private void BuildPopup()
    {
        RectTransform root = UI_StarShine.CreateRect("TraitPopup", transform);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.sizeDelta = Vector2.zero;
        _popupRoot = root;

        _popupCanvas = root.gameObject.AddComponent<Canvas>();
        _popupCanvas.overrideSorting = true;
        _popupCanvas.sortingOrder = PopupSortingOrder;
        root.gameObject.AddComponent<GraphicRaycaster>();
        _popupGroup = root.gameObject.AddComponent<CanvasGroup>();

        // 바깥을 누르면 닫는다
        Image dim = UI_StarShine.CreateImage("Dim", root, null);
        dim.color = DimColor;
        dim.raycastTarget = true;
        dim.rectTransform.anchorMin = Vector2.zero;
        dim.rectTransform.anchorMax = Vector2.one;
        dim.rectTransform.sizeDelta = Vector2.zero;
        dim.gameObject.AddComponent<UI_ClickTarget>().Clicked += ClosePopup;

        _popupContent = UI_StarShine.CreateRect("Content", root);
        _popupContent.anchorMin = _popupContent.anchorMax = new Vector2(0.5f, 0.5f);
        _popupContent.sizeDelta = Vector2.zero;
        root.gameObject.SetActive(false);
    }

    private Text CreateText(string objectName, Transform parent, int size, TextAnchor alignment, Color color)
    {
        RectTransform rect = UI_StarShine.CreateRect(objectName, parent);
        Text text = rect.gameObject.AddComponent<Text>();
        text.font = _resolvedFont;
        text.fontSize = size;
        text.alignment = alignment;
        text.color = color;
        text.supportRichText = true;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        rect.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.6f);
        return text;
    }

    private static void Stretch(RectTransform rect, float left, float top, float right, float bottom)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }

    // ---------------------------------------------------------------- 스프라이트 (둥근 사각형, 둥근 테두리. 9-slice)

    private const int SpriteSize = 64;
    private const float SpriteBorder = 22f;

    private static void EnsureSprites()
    {
        if (_roundSprite == null)
        {
            _roundSprite = UI_StarShine.DrawSprite(SpriteSize, (u, v) => new Color(1f, 1f, 1f, RoundAlpha(u, v)), SpriteBorder);
        }

        if (_frameSprite == null)
        {
            _frameSprite = UI_StarShine.DrawSprite(SpriteSize, FramePixel, SpriteBorder);
        }
    }

    // 모서리 반지름 0.5(uv)인 둥근 사각형 안쪽이면 1
    private static float RoundAlpha(float u, float v) => Mathf.Clamp01(0.5f - RoundDistance(u, v) * SpriteSize * 0.5f);

    private static float RoundDistance(float u, float v)
    {
        const float radius = 0.5f;
        float qx = Mathf.Max(Mathf.Abs(u) - (1f - radius), 0f);
        float qy = Mathf.Max(Mathf.Abs(v) - (1f - radius), 0f);
        return Mathf.Sqrt(qx * qx + qy * qy) - radius;
    }

    private static Color FramePixel(float u, float v)
    {
        const float thickness = 0.12f;
        float d = RoundDistance(u, v);
        float outer = Mathf.Clamp01(0.5f - d * SpriteSize * 0.5f);
        float inner = Mathf.Clamp01(0.5f + (d + thickness) * SpriteSize * 0.5f);
        return new Color(1f, 1f, 1f, outer * inner);
    }

}
