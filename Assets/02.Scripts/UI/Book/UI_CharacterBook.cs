using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 캐릭터 창(책): Tab으로 연다. 펼침면 하나가 파티 영웅 한 명이다.
/// - 왼쪽 페이지: 이름·직업, 전신, 체력·레벨, 패시브, 능력치.
/// - 오른쪽 페이지: 전투 스킬 정보와 적용 중인 특성.
/// - ←/→ 또는 페이지 빈 곳을 클릭해 넘기고 Esc 또는 Tab으로 닫는다.
/// 스킬은 레벨이 오르면 열린다.
/// 능력치 강화 단계(HeroUpgrades)는 보여 주기만 한다. 단계는 레벨업 증강 선택으로 오른다.
/// 열려 있는 동안 게임이 멈추고(TimeControl) 조종 중인 몸의 입력이 꺼진다. 고정 레이아웃은 CharacterBook 프리팹에서 읽고 페이지의 캐릭터 데이터는 열 때 채운다.
/// 첫 씬에서 프리팹을 불러오고, 조종하는 영웅이 있을 때만 열린다.
/// 책 그림·넘김 효과는 MQ-bit/2d-team-portfolio에서 옮겨 왔다.
/// </summary>
public sealed class UI_CharacterBook : MonoBehaviour
{
    // ---- 연출 파라미터 (게임플레이 수치 아님)
    private const float FadeSeconds = 0.15f;
    private const float CardsTop = 340f;
    private const float DesignWidth = 624f;
    private const float StatButtonWidth = 27f;
    private const float StatButtonGap = 5f;
    private const float StatButtonInset = 8f;
    private const float StatControlsWidth = StatButtonWidth * 2f + StatButtonGap;
    private const float StatValueRightInset = StatControlsWidth + StatButtonInset + 14f;

    private static readonly SkillSlot[] SlotOrder =
    {
        SkillSlot.Q, SkillSlot.E, SkillSlot.R, SkillSlot.Passive, SkillSlot.Dodge, SkillSlot.Basic, SkillSlot.Heavy,
    };


    private static readonly Color Gunmetal = new(0.66f, 0.72f, 0.78f);
    private static readonly Color PaperInk = new(0.075f, 0.060f, 0.050f);
    private static readonly Color PaperSubText = new(0.095f, 0.073f, 0.056f);
    private static readonly Color Good = new(0.58f, 0.86f, 0.42f, 1f);
    private static readonly Color PaperGood = new(0.11f, 0.19f, 0.07f);
    private static readonly Color DarkFill = new(0.12f, 0.095f, 0.075f);
    private static readonly Color CardFill = new(0.19f, 0.15f, 0.115f);
    private static readonly Color CardHover = new(0.27f, 0.21f, 0.16f);

    private sealed class UI_PageData
    {
        public PartyMember Member;
        public ClassStatsData Stats;
        public TraitBook Book;
        public SkillBook Skills;
        public MageOrbMana OrbMana;
    }

    private sealed class UI_ClickItem
    {
        public UI_ClickTarget Click;
        public Image Image;
        public Color BaseColor;
        public Color HoverColor;
    }

    [SerializeField] private Canvas _canvas;
    [SerializeField] private CanvasGroup _group;
    [SerializeField] private RectTransform _book;
    [SerializeField] private CanvasGroup _bookGroup;
    [SerializeField] private RectTransform _leftContent;
    [SerializeField] private RectTransform _rightContent;
    [SerializeField] private CanvasGroup _leftGroup;
    [SerializeField] private CanvasGroup _rightGroup;
    private UI_BookPageTurn _turn;
    [SerializeField] private BookPageClickArea _previous;
    [SerializeField] private BookPageClickArea _next;
    [SerializeField] private Text _pageNumber;
    [SerializeField] private UIThemeData _theme;
    [SerializeField] private Sprite _stoneFrame;
    [SerializeField] private Sprite _metalFrame;
    private UIThemeData Theme => _theme != null ? _theme : UIKit.Theme;

    private readonly List<PartyMember> _members = new();
    private readonly List<UI_ClickItem> _items = new();

    private bool _open;
    private int _index;
    private SkillSlot _selected = SkillSlot.Q;
    private float _alpha;
    private GameObject _body;
    private bool _disabledInput;
    private bool _openRequested;
    [SerializeField] private GameObject _berserkerPreviewModel;
    [SerializeField] private GameObject _roguePreviewModel;
    [SerializeField] private GameObject _magePreviewModel;
    private readonly Dictionary<ClassType, Texture2D> _characterPreviews = new();
    internal bool IsOpen => _open;
    internal static bool IsVisible => FindFirstObjectByType<UI_CharacterBook>() is UI_CharacterBook book && book.IsOpen;

    private const float PageWidth = DesignWidth;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (FindFirstObjectByType<UI_CharacterBook>() != null)
        {
            return;
        }

        GameObject prefab = Resources.Load<GameObject>("CharacterBook");
        if (prefab == null)
        {
            Debug.LogError("CharacterBook 프리팹을 찾을 수 없습니다.");
            return;
        }

        DontDestroyOnLoad(Instantiate(prefab));
    }

    private void Awake()
    {
        _canvas.gameObject.SetActive(false);
        _previous.onClick.AddListener(() => TurnPage(false));
        _next.onClick.AddListener(() => TurnPage(true));

        _turn = gameObject.AddComponent<UI_BookPageTurn>();
        _turn.Init(_book, (RectTransform)_previous.transform, (RectTransform)_next.transform, _bookGroup, _leftGroup, _rightGroup);
    }


    private void OnDisable()
    {
        Close();
    }

    private void Start()
    {
        PreparePreview(ClassType.Berserker, _berserkerPreviewModel);
        PreparePreview(ClassType.Crossbow, _roguePreviewModel);
        PreparePreview(ClassType.Mage, _magePreviewModel);
    }

    private void PreparePreview(ClassType classType, GameObject model)
    {
        if (model == null)
        {
            return;
        }

        try
        {
            _characterPreviews[classType] = BookCharacterPreview.Capture(model, DarkFill);
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning($"책 전신 미리보기 생성 실패 ({classType}): {exception.Message}", this);
        }
    }

    private void OnDestroy()
    {
        foreach (Texture2D preview in _characterPreviews.Values)
        {
            Destroy(preview);
        }
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (_openRequested)
        {
            _openRequested = false;
            Open();
            return;
        }

        if (keyboard == null)
        {
            return;
        }

        if (!_open)
        {
            if (keyboard.tabKey.wasPressedThisFrame)
            {
                Open();
            }

            return;
        }

        // 조종하던 영웅이 사라졌거나(씬 전환·사망 정리) 닫는 키를 누르면 닫는다
        if (!Party.HasPlayer || Party.Player.Object != _body || keyboard.tabKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame)
        {
            Close();
            return;
        }

        if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.pageDownKey.wasPressedThisFrame)
        {
            TurnPage(true);
        }
        else if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.pageUpKey.wasPressedThisFrame)
        {
            TurnPage(false);
        }

        _alpha = Mathf.MoveTowards(_alpha, 1f, Time.unscaledDeltaTime / FadeSeconds);
        _group.alpha = _alpha;
        AnimateItems();
    }

    // ---------------------------------------------------------------- 열기·닫기

    internal void RequestOpen() => _openRequested = true;

    private void Open()
    {
        // 다른 화면(조작 안내, 특성 팝업, 결과 화면)이 게임을 멈춘 동안이나 조종 중인 영웅이 쓰러진 동안에는 열지 않는다.
        // 결과 화면은 TimeControl 없이 timeScale을 0으로 두므로 timeScale도 같이 본다
        if (_open || !Party.HasPlayer || Party.Player.Object == null || TimeControl.IsPaused || Time.timeScale <= 0f
            || (Party.Player.Health != null && Party.Player.Health.Current <= 0f))
        {
            return;
        }

        UIKit.EnsureEventSystem();
        CollectMembers();
        if (_members.Count == 0)
        {
            return;
        }

        _body = Party.Player.Object;
        _index = Mathf.Max(0, _members.FindIndex(m => m.IsPlayer));
        _selected = DefaultSlot(GetPage(_index));
        _open = true;
        _alpha = 0f;
        _group.alpha = 0f;

        TimeControl.Set(this, 0f);
        // 책을 누르는 클릭이 공격으로 나가지 않게 몸의 입력을 끈다 (다른 곳이 이미 꺼 뒀으면 건드리지 않는다)
        _disabledInput = _body.TryGetComponent(out PlayerMovement movement) && movement.enabled;
        if (_disabledInput)
        {
            CharacterInput.SetEnabled(_body, false);
        }

        _canvas.gameObject.SetActive(true);
        BuildPages();
    }

    private void Close()
    {
        if (!_open)
        {
            return;
        }

        _open = false;
        if (_canvas != null)
        {
            _canvas.gameObject.SetActive(false);
        }

        TimeControl.Release(this);
        if (_disabledInput && _body != null)
        {
            CharacterInput.SetEnabled(_body, true);
        }

        _disabledInput = false;
        _body = null;
    }

    // 영웅 순서는 직업 순서(광전사·쌍석궁·마법사)로 고정한다: 조종을 바꿔도 책장 순서가 변하지 않는다
    private void CollectMembers()
    {
        _members.Clear();
        foreach (PartyMember member in Party.Members)
        {
            if (member.Object != null)
            {
                _members.Add(member);
            }
        }

        _members.Sort((a, b) => a.Class.CompareTo(b.Class));
    }

    private UI_PageData GetPage(int index)
    {
        PartyMember member = _members[index];
        var page = new UI_PageData { Member = member };
        GameObject body = member.Object;
        page.Stats = body.TryGetComponent(out PlayerMovement movement) ? movement.ClassStats : null;
        body.TryGetComponent(out page.Book);
        body.TryGetComponent(out page.Skills);
        body.TryGetComponent(out page.OrbMana);
        return page;
    }

    // ---------------------------------------------------------------- 책장 넘기기

    private void TurnPage(bool forward)
    {
        int next = _index + (forward ? 1 : -1);
        if (!_open || next < 0 || next >= _members.Count || _turn.IsTurning)
        {
            return;
        }

        void ShowNext()
        {
            _index = next;
            _selected = DefaultSlot(GetPage(_index));
            BuildPages();
        }

        if (!_turn.TryTurn(forward, ShowNext))
        {
            ShowNext();
        }
    }

    private void UpdateNavigation()
    {
        // 첫 장에서는 왼쪽을, 마지막 장에서는 오른쪽을 눌러도 넘어가지 않는다
        _previous.interactable = _index > 0;
        _next.interactable = _index < _members.Count - 1;
        _pageNumber.text = $"{_index + 1} / {_members.Count}";
    }

    // 지운 UI는 즉시 꺼야 책장 사진에 찍히지 않는다 (Destroy는 프레임 끝에 일어난다)
    private static void Clear(RectTransform content)
    {
        for (int i = content.childCount - 1; i >= 0; i--)
        {
            GameObject child = content.GetChild(i).gameObject;
            child.SetActive(false);
            Destroy(child);
        }
    }

    private void BuildPages()
    {
        Clear(_leftContent);
        Clear(_rightContent);
        _items.Clear();
        UI_PageData page = GetPage(_index);
        BuildLeft(page);
        BuildRight(page);
        UpdateNavigation();
    }

    private void RebuildRight()
    {
        Clear(_rightContent);
        _items.Clear();
        BuildRight(GetPage(_index));
    }

    // ---------------------------------------------------------------- 왼쪽 페이지

    private void BuildLeft(UI_PageData page)
    {
        RectTransform root = _leftContent;
        ClassType classType = page.Member.Class;
        float width = PageWidth;
        Color accent = ClassColor(classType);

        string heading = classType switch
        {
            ClassType.Berserker => "Berserker",
            ClassType.Crossbow => "Rogue",
            ClassType.Mage => "Mage",
            _ => ClassName(classType),
        };
        Label(root, heading, 0f, 0f, width, 64f, 50, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        Label(root, ClassSubtitle(classType), 0f, 62f, width, 28f, 19, PaperSubText, TextAnchor.MiddleLeft, FontStyle.Bold);

        const float portraitW = 300f;
        Panel(root, "CharacterFrame", 0f, 104f, portraitW, 398f, DarkFill, accent, metal: true);
        if (_characterPreviews.TryGetValue(classType, out Texture2D characterPreview) && characterPreview != null)
        {
            RawImage preview = new GameObject("FullBodyPreview", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            preview.transform.SetParent(root, false);
            preview.texture = characterPreview;
            preview.raycastTarget = false;
            Anchor(preview.rectTransform, 8f, 112f, 284f, 355f);
        }

        Label(root, page.Member.IsPlayer ? "플레이어" : "동료", 12f, 472f, portraitW - 24f, 24f, 17,
            Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);

        GameObject hero = page.Member.Object;
        MageOrbMana mana = page.OrbMana;
        ClassResource resource = hero != null ? hero.GetComponent<ClassResource>() : null;
        string resourceName = mana != null ? "마나" : resource != null ? resource.DisplayName : "자원";
        bool hasResource = mana != null || resource != null;
        float bonesRowTop = hasResource ? 638f : 584f;   // 레벨·특성 포인트 줄

        const float panelBottom = 680f;
        const float vitalsTop = 518f;
        PaperPanel(root, "Vitals", 0f, vitalsTop, portraitW, panelBottom - vitalsTop);
        float hp = page.Member.Health != null ? page.Member.Health.Current : 0f;
        float maxHp = page.Member.Health != null ? page.Member.Health.Max : (page.Stats != null ? page.Stats.MaxHp : 0f);
        VitalBar(root, "체력", hp, maxHp, 526f, portraitW, new Color(0.72f, 0.20f, 0.18f));
        if (hasResource)
        {
            float resourceMax = mana != null ? mana.MaxMana : resource.Max;
            float resourceCurrent = mana != null ? mana.ManaRatio * resourceMax : resource.Current;
            VitalBar(root, resourceName, resourceCurrent, resourceMax, 580f, portraitW, UI_ResourceOrb.GetRingColor(classType));
        }

        // 11/26: 보유 뼈 대신 파티 레벨과 특성 포인트
        ILeveling partyLevel = Party.HasPlayer ? Party.Player.Leveling : page.Member.Leveling;
        Label(root, "레벨 · 특성", 12f, bonesRowTop, 160f, 30f, 19, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        Label(root, partyLevel != null ? $"Lv. {partyLevel.Level} · {partyLevel.TraitPoints}P" : "-", portraitW - 172f, bonesRowTop, 160f, 30f, 21,
            PaperInk, TextAnchor.MiddleRight, FontStyle.Bold);

        // 가운데 열: 패시브와 능력치.
        float colX = portraitW + 20f;
        float colW = width - colX;
        Title(root, "패시브", colX, 104f, colW);
        PaperPanel(root, "PassivePanel", colX, 146f, colW, 172f);
        const float passiveInset = 12f;
        const float iconSize = 52f;
        float passiveX = colX + passiveInset;
        float nameX = passiveX;
        Sprite passiveIcon = UI_SkillBar.GetIcon(page.Stats, SkillSlot.Passive, page.OrbMana);
        if (passiveIcon != null)
        {
            Image plate = Panel(root, "PassiveIconFrame", passiveX, 158f, iconSize, iconSize, DarkFill, accent);
            Image icon = UIKit.CreateImage("PassiveIcon", plate.transform, passiveIcon, Color.white);
            icon.preserveAspect = true;
            Anchor(icon.rectTransform, 3f, 3f, iconSize - 6f, iconSize - 6f);
            icon.transform.SetAsFirstSibling();
            nameX += iconSize + 12f;
        }

        Label(root, UI_SkillBar.GetName(page.Stats, SkillSlot.Passive, page.OrbMana) ?? "—", nameX, 158f, colX + colW - passiveInset - nameX,
            iconSize, 22, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        Description(root, PassiveEffect(page), passiveX, 220f, colW - passiveInset * 2f, 88f, 14);

        const float statRowStep = 47f;
        const float statFirstRow = 384f;
        Title(root, "능력치", colX, statFirstRow - 48f, colW);
        ClassType heroClass = page.Member.Class;
        // 11/26: 레벨 자동 피해 성장은 뺐다. 배율은 능력치 강화(HeroUpgrades)에서만 온다
        HeroUpgrades upgrades = HeroUpgrades.Current;
        float basicMultiplier = 1f + HeroUpgrades.CurrentBonus(heroClass, HeroUpgrade.BasicDamage);
        float recoveryReduction = HeroUpgrades.CurrentBonus(heroClass, HeroUpgrade.SkillRecovery);

        const float statsTop = statFirstRow - 6f;
        PaperPanel(root, "StatsPanel", colX, statsTop, colW, panelBottom - statsTop);
        StatRow(root, upgrades, heroClass, HeroUpgrade.MaxHealth, "최대 체력", maxHp, "0.##", colX, statFirstRow, colW);
        StatRow(root, upgrades, heroClass, HeroUpgrade.BasicDamage, "기본 공격 피해", basicMultiplier, "×0.00",
            colX, statFirstRow + statRowStep, colW);
        StatRow(root, upgrades, heroClass, HeroUpgrade.SkillRecovery, mana != null ? "구체 충전 단축" : "스킬 대기 단축",
            recoveryReduction, "0.##%", colX, statFirstRow + statRowStep * 2f, colW);
        StatRow(root, upgrades, heroClass, HeroUpgrade.ResourceRecovery, $"{resourceName} 회복",
            mana != null ? mana.ManaRegenPerSecond : resource != null ? resource.RegenPerSecond : null,
            "0.##'/초'", colX, statFirstRow + statRowStep * 3f, colW);
        StatRow(root, upgrades, heroClass, HeroUpgrade.ResourceCapacity, $"최대 {resourceName}",
            mana != null ? mana.MaxMana : resource != null ? resource.Max : null, "0.##", colX, statFirstRow + statRowStep * 4f, colW);
    }

    private void VitalBar(RectTransform root, string label, float current, float maximum, float y, float width, Color fill)
    {
        float ratio = maximum > 0f ? Mathf.Clamp01(current / maximum) : 0f;
        Label(root, label, 12f, y, 100f, 28f, 18, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        Label(root, $"{current:0} / {maximum:0}", width - 150f, y, 138f, 28f, 18, PaperInk, TextAnchor.MiddleRight, FontStyle.Bold);
        Panel(root, label + "Track", 12f, y + 30f, width - 24f, 18f, DarkFill, Gunmetal);
        Panel(root, label + "Fill", 15f, y + 33f, (width - 30f) * ratio, 12f, fill, null);
    }

    // 능력치 한 줄: 이름 · 지금 값 · 강화 단계 (보기 전용)
    private void StatRow(RectTransform root, HeroUpgrades upgrades, ClassType heroClass, HeroUpgrade upgrade,
        string label, float? value, string format, float x, float y, float width)
    {
        int rank = upgrades != null ? upgrades.Rank(heroClass, upgrade) : 0;
        bool hasRank = upgrades != null && upgrades.MaxRank > 0;
        float contentWidth = hasRank ? width - StatValueRightInset + 10f : width;
        float labelWidth = contentWidth * (hasRank ? 0.48f : 0.58f);
        float amountWidth = contentWidth - labelWidth - 10f;
        Label(root, label, x + 12f, y, labelWidth - 12f, 34f, 16, PaperSubText, TextAnchor.MiddleLeft, FontStyle.Normal);
        Text amount = Label(root, value?.ToString(format) ?? "—", x + labelWidth, y + 5f, amountWidth, 24f, 19,
            PaperInk, TextAnchor.MiddleRight, FontStyle.Bold);
        amount.resizeTextForBestFit = true;
        amount.resizeTextMinSize = 12;
        amount.resizeTextMaxSize = 19;

        if (rank > 0)
        {
            float rankX = x + width - StatControlsWidth - StatButtonInset;
            Label(root, $"{rank} / {upgrades.MaxRank}단계", rankX, y, StatControlsWidth, 34f, 14, PaperSubText,
                TextAnchor.MiddleCenter, FontStyle.Bold);
        }
    }

    // ---------------------------------------------------------------- 오른쪽 페이지

    private void BuildRight(UI_PageData page)
    {
        RectTransform root = _rightContent;
        float width = PageWidth;
        Title(root, "전투 스킬", 0f, 16f, width);

        // 스킬 7칸
        const float slotSize = 80f;
        float step = (width - slotSize) / (SlotOrder.Length - 1);
        for (int i = 0; i < SlotOrder.Length; i++)
        {
            BuildSlot(root, page, SlotOrder[i], i * step, 70f, slotSize);
        }

        SkillSlot slot = _selected;
        bool locked = page.Skills != null && !page.Skills.IsUnlocked(slot);
        Label(root, SkillName(page, slot), 14f, 191f, width - 28f, 30f, 23, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        string details = locked ? $"Lv. {page.Skills.GetUnlockLevel(slot)}에 해금" : SkillDetails(page, slot);
        Description(root, details, 14f, 228f, width - 28f, 58f, 14);

        if (!locked)
        {
            Title(root, "적용 중인 특성", 0f, 296f, width);
            TraitData trait = ActiveTrait(page, slot);
            if (trait != null)
            {
                Label(root, trait.DisplayName, 14f, CardsTop, width - 28f, 34f, 22, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
                string change = TraitChange(trait);
                if (!string.IsNullOrEmpty(change))
                {
                    Label(root, change, 14f, CardsTop + 37f, width - 28f, 26f, 17, PaperGood, TextAnchor.MiddleLeft, FontStyle.Bold);
                }

                Description(root, trait.Description, 14f, CardsTop + 67f, width - 28f, 144f, 15);
            }
            else
            {
                Label(root, "적용 중인 특성이 없습니다.", 14f, CardsTop, width - 28f, 38f, 18, PaperSubText, TextAnchor.MiddleLeft, FontStyle.Normal);
            }
        }
        Label(root, "빈 곳 클릭 / ← →  책장 넘기기     Esc / Tab  닫기", 0f, 680f, width, 28f, 16, PaperInk, TextAnchor.MiddleCenter, FontStyle.Bold);
    }

    private void BuildSlot(RectTransform root, UI_PageData page, SkillSlot slot, float x, float y, float size)
    {
        bool selected = slot == _selected;
        bool locked = page.Skills != null && !page.Skills.IsUnlocked(slot);
        Color fill = locked ? DarkFill : CardFill;
        Image image = Panel(root, "Slot_" + slot, x, y, size, size, fill,
            selected ? ClassColor(page.Member.Class) : Gunmetal, metal: selected);
        image.raycastTarget = true;
        Sprite icon = UI_SkillBar.GetIcon(page.Stats, slot, page.OrbMana);
        if (icon != null)
        {
            Image skillIcon = UIKit.CreateImage("SkillIcon", image.transform, icon, locked ? new Color(0.45f, 0.44f, 0.43f) : Color.white);
            skillIcon.preserveAspect = true;
            Anchor(skillIcon.rectTransform, 8f, 8f, size - 16f, size - 16f);
            skillIcon.transform.SetAsFirstSibling();
        }
        else
        {
            Label(root, SkillName(page, slot), x + 4f, y + 4f, size - 8f, size - 8f, 16, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
        }
        string key = SlotKey(slot);
        if (locked)
        {
            key += $" · Lv.{page.Skills.GetUnlockLevel(slot)}";
        }

        Label(root, key, x - 3f, y + size + 4f, size + 6f, 22f, 14, PaperInk, TextAnchor.MiddleCenter, FontStyle.Bold);
        if (ActiveTrait(page, slot) != null)
        {
            Panel(root, "Pip", x + size - 17f, y + 6f, 11f, 11f, Good, null);
        }
        UI_ClickTarget click = image.gameObject.AddComponent<UI_ClickTarget>();
        click.Clicked += () =>
        {
            _selected = slot;
            RebuildRight();
        };
        _items.Add(new UI_ClickItem { Click = click, Image = image, BaseColor = fill, HoverColor = CardHover });
    }

    private static string TraitChange(TraitData trait)
    {
        foreach (StatModifier modifier in trait.Modifiers)
        {
            string label = modifier.Key switch
            {
                SkillKeys.Damage or SkillKeys.FirstHitDamage => "피해",
                SkillKeys.Radius => "범위",
                SkillKeys.Range => "사거리",
                SkillKeys.ProjectileSpeed => "투사체 속도",
                SkillKeys.Windup => "준비 시간",
                SkillKeys.ManaCost => "마나 소모",
                "Cooldown" => "재사용 대기",
                "Charges" => "충전 횟수",
                _ => null,
            };
            if (label == null)
            {
                continue;
            }

            return modifier.Op switch
            {
                ModOp.Add => $"{label} {modifier.Value:+0.##;-0.##;0}",
                ModOp.Mul => $"{label} {(modifier.Value - 1f) * 100f:+0.##;-0.##;0}%",
                _ => $"{label} {modifier.Value:0.##}",
            };
        }

        return string.Empty;
    }

    private static TraitData ActiveTrait(UI_PageData page, SkillSlot slot)
    {
        if (page.Book != null)
        {
            foreach (TraitData trait in page.Book.Traits)
            {
                if (trait != null && trait.Slot == slot && page.Book.IsActive(trait))
                {
                    return trait;
                }
            }
        }

        return null;
    }

    private static SkillSlot DefaultSlot(UI_PageData page)
    {
        foreach (SkillSlot slot in SlotOrder)
        {
            if ((page.Skills == null || page.Skills.IsUnlocked(slot)) && ActiveTrait(page, slot) != null)
            {
                return slot;
            }
        }

        return SkillSlot.Basic;
    }
    private static string SkillName(UI_PageData page, SkillSlot slot)
    {
        return UI_SkillBar.GetName(page.Stats, slot, page.OrbMana) ?? SlotKey(slot);
    }

    private static string SlotKey(SkillSlot slot)
    {
        return slot == SkillSlot.Passive ? "Passive" : UI_SkillSlot.KeyName(slot) ?? slot.ToString();
    }

    private static string SkillDetails(UI_PageData page, SkillSlot slot)
    {
        if (slot == SkillSlot.Passive)
        {
            return PassiveEffect(page);
        }

        SkillData skill = page.Stats != null ? page.Stats.GetSkill(slot) : null;
        if (skill == null)
        {
            return "스킬 정보 없음";
        }

        int rank = Mathf.Max(1, page.Skills != null ? page.Skills.GetRank(slot) : 1);
        var details = new List<string>();
        if (page.Member.Object != null && page.Member.Object.TryGetComponent(out SkillCooldowns cooldowns))
        {
            float cost = cooldowns.GetResourceCost(slot);
            if (cost > 0f)
            {
                details.Add($"{cooldowns.ResourceName} {cost:0.##}");
            }

            int orbCost = cooldowns.GetOrbCost(slot);
            if (orbCost > 0)
            {
                details.Add($"비전 구체 {orbCost}개");
            }
        }

        if (skill.Has(SkillKeys.Damage))
        {
            details.Add($"기본 피해 {skill.Get(SkillKeys.Damage, rank):0.##}");
        }
        else if (skill.Has(SkillKeys.TickDamage))
        {
            details.Add($"타격당 기본 피해 {skill.Get(SkillKeys.TickDamage, rank):0.##}");
        }
        else if (skill.Has(SkillKeys.MinDamage) && skill.Has(SkillKeys.MaxDamage))
        {
            details.Add($"기본 피해 {skill.Get(SkillKeys.MinDamage, rank):0.##}–{skill.Get(SkillKeys.MaxDamage, rank):0.##}");
        }
        else if (skill.Has(SkillKeys.FirstHitDamage))
        {
            details.Add($"첫 타격 기본 피해 {skill.Get(SkillKeys.FirstHitDamage, rank):0.##}");
        }

        if (skill.Has(SkillKeys.Duration))
        {
            details.Add($"지속 {skill.Get(SkillKeys.Duration, rank):0.##}초");
        }

        if (skill.Has(SkillKeys.Radius))
        {
            details.Add($"반경 {skill.Get(SkillKeys.Radius, rank):0.##}m");
        }
        else if (skill.Has(SkillKeys.Range))
        {
            details.Add($"사거리 {skill.Get(SkillKeys.Range, rank):0.##}m");
        }

        return details.Count > 0 ? string.Join("  ·  ", details) : $"입력 {SlotKey(slot)}";
    }

    private static string PassiveEffect(UI_PageData page)
    {
        MageOrbMana orbMana = page.OrbMana;
        if (orbMana != null)
        {
            return $"비전 구체를 최대 {orbMana.Max}개 보유합니다.\nQ·E·R은 구슬과 마나를 사용합니다.\n구슬은 {orbMana.RechargeSeconds:0.##}초마다 1개씩 충전됩니다.";
        }

        PassiveData passive = page.Stats != null ? page.Stats.Passive : null;
        if (passive == null)
        {
            return "패시브 정보 없음";
        }

        return page.Member.Class switch
        {
            ClassType.Berserker => $"기본·강공격 적중 시 투지 획득 (최대 {passive.Get("MaxStacks"):0}중첩)\n" +
                $"중첩당 기본 공격 피해 +{passive.Get("DamageBonusPerStack"):0.##%}, 최대 시 강공격 범위 +{passive.Get("HeavyRangeBonusAtMax"):0.##%}\n" +
                $"{passive.Get("ResetSeconds"):0.##}초간 적중하지 않으면 초기화",
            ClassType.Crossbow => $"기본 사격 적중 시 증오 획득 (최대 {passive.Get("MaxStacks"):0}중첩)\n" +
                $"중첩당 기본 공격 피해 +{passive.Get("DamageBonusPerStack"):0.##%}, 이동 속도 +{passive.Get("MoveBonusPerStack"):0.##%}\n" +
                $"{passive.Get("ResetSeconds"):0.##}초간 증오를 얻지 못하면 초기화",
            ClassType.Mage => $"직접 처치 시 충격파(우클릭)의 대기 시간과 R의 자원 회복 시간 중 긴 쪽을 단축합니다.\n" +
                $"기본 최대 {passive.Get("MaxReduction"):0.##}초 단축 · 발동 간격 {passive.Get("ProcInterval"):0.##}초",
            _ => string.Empty,
        };
    }

    private static string ClassName(ClassType classType)
    {
        return classType switch
        {
            ClassType.Berserker => "광전사",
            ClassType.Crossbow => "쌍석궁",
            ClassType.Mage => "마법사",
            _ => classType.ToString(),
        };
    }

    private static string ClassSubtitle(ClassType classType)
    {
        return classType switch
        {
            ClassType.Berserker => "근접 딜러",
            ClassType.Crossbow => "원거리 딜러",
            ClassType.Mage => "원거리 광역 딜러",
            _ => string.Empty,
        };
    }

    private static Color ClassColor(ClassType classType)
    {
        return classType switch
        {
            ClassType.Berserker => new Color(0.86f, 0.51f, 0.39f),
            ClassType.Crossbow => new Color(0.48f, 0.78f, 0.69f),
            ClassType.Mage => new Color(0.70f, 0.58f, 0.87f),
            _ => Color.gray,
        };
    }

    // ---------------------------------------------------------------- 애니메이션

    private void AnimateItems()
    {
        foreach (UI_ClickItem item in _items)
        {
            if (item.Image == null)
            {
                continue;
            }

            bool hovered = item.Click != null && item.Click.Interactable && item.Click.IsHovered;
            item.Image.color = hovered ? item.HoverColor : item.BaseColor;
        }

    }

    // ---------------------------------------------------------------- 작은 만들기 도우미 (왼쪽 위 기준 좌표)

    private static void Anchor(RectTransform rect, float x, float y, float w, float h)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(w, h);
    }

    private Image Panel(Transform parent, string objectName, float x, float y, float w, float h, Color fill, Color? border, bool metal = false)
    {
        Image image = UIKit.CreateImage(objectName, parent, null, fill);
        Anchor(image.rectTransform, x, y, w, h);
        bool useMetal = metal && _metalFrame != null;
        Sprite frameSprite = useMetal ? _metalFrame : _stoneFrame != null ? _stoneFrame : Theme.Frame;
        if (border.HasValue && frameSprite != null)
        {
            var agedMetal = new Color(0.88f, 0.82f, 0.73f);
            Color frameColor = useMetal ? Color.Lerp(agedMetal, border.Value, 0.25f) : border.Value;
            Image frame = UIKit.CreateImage("Frame", image.transform, frameSprite, frameColor);
            frame.fillCenter = false;
            frame.pixelsPerUnitMultiplier = useMetal ? Mathf.Max(20f, 800f / Mathf.Min(w, h)) : 6f;
            UIKit.Stretch(frame.rectTransform);
        }

        return image;
    }

    private void PaperPanel(Transform parent, string objectName, float x, float y, float width, float height)
    {
        var rule = new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.26f);
        Panel(parent, objectName + "Rule", x, y + height, width, 1f, rule, null);
    }

    private static Text Label(Transform parent, string content, float x, float y, float w, float h, int size, Color color, TextAnchor anchor, FontStyle style)
    {
        Text text = UIKit.CreateText("Text", parent, content, size, color, style);
        Anchor(text.rectTransform, x, y, w, h);
        text.alignment = anchor;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        return text;
    }

    private static void Description(Transform parent, string content, float x, float y, float width, float height, int minSize)
    {
        const int fontSize = 18;
        Text text = Label(parent, content, x, y, width, height, fontSize, PaperSubText, TextAnchor.UpperLeft, FontStyle.Normal);
        text.lineSpacing = 1.18f;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = minSize;
        text.resizeTextMaxSize = fontSize;
    }

    private void Title(Transform parent, string content, float x, float y, float w)
    {
        Label(parent, content, x + 2f, y, w - 4f, 32f, 20, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        Panel(parent, "TitleRule", x, y + 32f, w, 1f, new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.42f), null);
    }
}
