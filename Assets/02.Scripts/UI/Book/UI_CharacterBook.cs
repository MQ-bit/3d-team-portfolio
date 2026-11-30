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
    private const float FadeSeconds = 0.22f;
    private const float CardsTop = 370f;
    private const float OpenStartScale = 0.94f;   // 열 때 책이 이 크기에서 커지며 나타난다
    private const float ThinCardFrame = 11f;      // 책 전용 틀 두께 배율: 클수록 얇다 (틀 그림 테두리 80 ÷ 11 = 약 7픽셀)
    private static Sprite _bookFrame;
    private static Sprite _glowSprite;
    private const float PortraitCardFrame = 18f; // 초상화 카드(가죽 바탕) 테두리 두께 배율 (카드 그림 테두리 180 ÷ 18 = 약 10픽셀)
    private const float PortraitMetalFrame = 8f; // 그 위에 두르는 밝은 금속 틀 두께 배율 (틀 그림 테두리 80 ÷ 8 = 약 10픽셀)
    private const float BoxFrame = 15f;          // 설명 칸 틀 두께 배율 (칸이 커서 슬롯보다 얇게, 약 5픽셀)
    private const float TraitBoxHeight = 88f;     // 특성 행 상자 높이
    private const float TraitBoxGap = 8f;
    private static Sprite _cardFrame;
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
    private static readonly Color SelectGold = new(0.95f, 0.76f, 0.36f);   // 켜진 특성·마름모·수치 강조 ([F] 링 게이지와 같은 금색)
    private static readonly Color NumberInk = new(0.45f, 0.24f, 0.03f);
    private static readonly Color PaperInk = new(0.075f, 0.060f, 0.050f);
    private static readonly Color PaperSubText = new(0.095f, 0.073f, 0.056f);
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

        GameObject book = Instantiate(prefab);
        UIKit.ApplyGameFont(book.transform);   // 프리팹에 저장된 기본 글꼴을 게임 글꼴로
        DontDestroyOnLoad(book);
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
        float settle = 1f - (1f - _alpha) * (1f - _alpha);   // 처음에 빠르고 끝에 느린 ease-out
        _book.localScale = Vector3.one * Mathf.Lerp(OpenStartScale, 1f, settle);
        AnimateItems();
    }

    // ---------------------------------------------------------------- 열기·닫기

    internal void RequestOpen() => _openRequested = true;

    // 열 때 먼저 고를 칸 (HUD 스킬 칸을 눌러 열 때). 없으면 기본 칸
    private SkillSlot? _openSlot;

    /// <summary>HUD 스킬 칸을 눌러 책을 연다: 조종 중인 영웅 페이지에서 그 칸을 골라 둔 채로 연다 (11/28 송재현). 이미 열려 있으면 무시.</summary>
    internal void OpenAt(SkillSlot slot)
    {
        _openSlot = slot;
        Open();
        _openSlot = null;
    }

    /// <summary>스킬 칸 한두 줄 설명 (HUD 스킬 칸 마우스 설명이 쓴다). 패시브는 짧은 문장으로 따로 적는다. 없으면 null.</summary>
    internal static string Summary(ClassType classType, SkillSlot slot)
    {
        if (slot != SkillSlot.Passive)
        {
            return SkillSummary(classType, slot);
        }

        return classType switch
        {
            ClassType.Berserker => "기본·강공격을 맞힐수록 투지가 쌓여 기본 공격이 강해진다.",
            ClassType.Crossbow => "기본 사격을 맞힐수록 증오가 쌓여 피해와 이동 속도가 오른다.",
            ClassType.Mage => "Q·E·R은 마법 구슬과 마나를 쓴다. 구슬은 시간이 지나면 다시 생긴다.",
            _ => null,
        };
    }

    private void Open()
    {
        // 다른 화면(조작 안내, 특성 팝업, 결과 화면)이 게임을 멈춘 동안이나 조종 중인 영웅이 쓰러진 동안에는 열지 않는다.
        // 결과 화면은 TimeControl 없이 timeScale을 0으로 두므로 timeScale도 같이 본다
        // 11/29: 던전 시작 카메라 연출 중에도 열지 않는다 (DungeonIntroCamera)
        if (_open || !Party.HasPlayer || Party.Player.Object == null || TimeControl.IsPaused || Time.timeScale <= 0f || DungeonIntroCamera.IsPlaying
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
        if (_openSlot.HasValue && System.Array.IndexOf(SlotOrder, _openSlot.Value) >= 0)
        {
            _selected = _openSlot.Value;
        }

        _open = true;
        _alpha = 0f;
        _group.alpha = 0f;

        // 시간을 멈추면 PlayerDeviceInput이 입력을 비워 책 클릭이 공격으로 나가지 않는다.
        // 몸의 입력 컴포넌트는 끄지 않는다: 끄면 PlayerMovement.OnDisable이 공중 도약(광전사 Q)을 끊는다
        TimeControl.Set(this, 0f);
        _canvas.gameObject.SetActive(true);
        BuildPages();
        SoundManager.Play(SoundId.UI_BookOpen);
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

        SoundManager.Play(SoundId.UI_BookClose);
        TimeControl.Release(this);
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

        SoundManager.Play(SoundId.UI_BookPage);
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

        Label(root, ClassName(classType), 0f, 0f, width, 64f, 50, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        Label(root, ClassSubtitle(classType), 0f, 62f, width, 28f, 19, PaperSubText, TextAnchor.MiddleLeft, FontStyle.Bold);

        // 초상화는 레벨업 카드처럼 둔다: 카드 그림 전체(가죽 바탕 + 장식 테두리)를 직업색으로 살짝 물들이고,
        // 위쪽에 분류 글자와 직업색 선, 그 아래에 3D 모델을 놓는다 (그림이 없으면 예전 틀로 둔다)
        const float portraitW = 300f;
        const float portraitTop = 104f;
        const float portraitHeight = 398f;
        _cardFrame ??= Resources.Load<Sprite>("UILevelUpCard");
        bool cardPortrait = _cardFrame != null;
        string portraitLabel = page.Member.IsPlayer ? "플레이어" : "동료";
        if (cardPortrait)
        {
            // 1) 가죽 바탕 카드 (직업색을 입힌다)
            Image portraitCard = UIKit.CreateImage("CharacterCard", root, _cardFrame, Color.white);   // 왼쪽 페이지 테두리는 직업색 없이 오른쪽 칸과 같은 황금빛 청동
            portraitCard.raycastTarget = false;
            portraitCard.type = Image.Type.Sliced;
            portraitCard.fillCenter = true;
            portraitCard.pixelsPerUnitMultiplier = PortraitCardFrame;
            Anchor(portraitCard.rectTransform, 0f, portraitTop, portraitW, portraitHeight);

            // 2) 모델 뒤 직업색 빛과 발밑 받침: 어두운 카드에서 캐릭터가 도드라지게 한다
            // 가운데가 밝고 가장자리로 부드럽게 사라지는 방사형 그림 (한 장을 빛과 발밑 받침에 같이 쓴다)
            Image glow = UIKit.CreateImage("CharacterGlow", root, GlowSprite(), new Color(accent.r, accent.g, accent.b, 0.42f));
            glow.raycastTarget = false;
            Anchor(glow.rectTransform, (portraitW - 250f) * 0.5f, portraitTop + 80f, 250f, 250f);
            Image ground = UIKit.CreateImage("CharacterGround", root, GlowSprite(), new Color(accent.r, accent.g, accent.b, 0.65f));
            ground.raycastTarget = false;
            Anchor(ground.rectTransform, (portraitW - 190f) * 0.5f, portraitTop + 288f, 190f, 40f);

            // 3) 밝은 금속 틀 (책 전용 틀)을 카드 바깥에 두르고 어두운 윤곽을 얹는다
            Panel(root, "CharacterMetalFrame", 0f, portraitTop, portraitW, portraitHeight, new Color(0f, 0f, 0f, 0f), Gunmetal, card: true,
                cardMultiplier: PortraitMetalFrame);

            // 4) 위 분류 글자와 선(양 끝에 마름모), 아래 직업 이름 판
            var headline = Color.Lerp(accent, Color.white, 0.3f);
            Label(root, portraitLabel, 30f, portraitTop + 16f, portraitW - 60f, 30f, 21, headline, TextAnchor.MiddleCenter, FontStyle.Bold);
            Panel(root, "CharacterCardLine", 46f, portraitTop + 52f, portraitW - 92f, 3f, headline, null);
            DiamondMark(root, "CharacterCardMarkL", 38f, portraitTop + 53.5f, 9f, accent);
            DiamondMark(root, "CharacterCardMarkR", portraitW - 38f, portraitTop + 53.5f, 9f, accent);
            Panel(root, "CharacterPlateLine", 46f, portraitTop + 346f, portraitW - 92f, 2f, headline, null);
            Label(root, ClassName(classType), 30f, portraitTop + 352f, portraitW - 60f, 30f, 21, Color.Lerp(Theme.Text, Color.white, 0.4f),
                TextAnchor.MiddleCenter, FontStyle.Bold);
        }
        else
        {
            Panel(root, "CharacterFrame", 0f, portraitTop, portraitW, portraitHeight, DarkFill, Gunmetal, card: true);
        }

        if (_characterPreviews.TryGetValue(classType, out Texture2D characterPreview) && characterPreview != null)
        {
            RawImage preview = new GameObject("FullBodyPreview", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            preview.transform.SetParent(root, false);
            preview.texture = characterPreview;
            preview.raycastTarget = false;
            if (cardPortrait)
            {
                Anchor(preview.rectTransform, 38f, portraitTop + 62f, 224f, 280f);
            }
            else
            {
                Anchor(preview.rectTransform, 8f, 112f, 284f, 355f);
            }
        }

        if (!cardPortrait)
        {
            Label(root, portraitLabel, 12f, 472f, portraitW - 24f, 24f, 17, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
        }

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
        Label(root, "레벨", 12f, bonesRowTop, 160f, 30f, 19, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        Label(root, partyLevel != null ? $"Lv. {partyLevel.Level}" : "-", portraitW - 172f, bonesRowTop, 160f, 30f, 21,
            PaperInk, TextAnchor.MiddleRight, FontStyle.Bold);

        // 가운데 열: 패시브와 능력치.
        float colX = portraitW + 20f;
        float colW = width - colX;
        Title(root, "패시브", colX, 104f, colW);
        // 패시브 칸 틀은 다른 칸과 같은 황금빛 청동 (바탕은 옅은 잉크색)
        Panel(root, "PassiveBox", colX, 146f, colW, 214f, new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.055f), Gunmetal, card: true,
            cardMultiplier: BoxFrame).raycastTarget = false;
        const float passiveInset = 16f;
        const float iconSize = 64f;
        float passiveX = colX + passiveInset;
        float nameX = passiveX;
        Sprite passiveIcon = UI_SkillBar.GetIcon(page.Stats, SkillSlot.Passive, page.OrbMana);
        if (passiveIcon != null)
        {
            Image plate = Panel(root, "PassiveIconFrame", passiveX, 160f, iconSize, iconSize, DarkFill, Gunmetal, card: true);
            Image icon = UIKit.CreateImage("PassiveIcon", plate.transform, passiveIcon, Color.white);
            icon.preserveAspect = true;
            Anchor(icon.rectTransform, 3f, 3f, iconSize - 6f, iconSize - 6f);
            icon.transform.SetAsFirstSibling();
            nameX += iconSize + 14f;
        }

        Label(root, UI_SkillBar.GetName(page.Stats, SkillSlot.Passive, page.OrbMana) ?? "—", nameX, 160f, colX + colW - passiveInset - nameX,
            iconSize, 26, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        // 설명 문단은 칸 폭에서 줄이 어색하게 꺾이고 잘려서, "항목 · 값" 줄로 나눠 세 직업을 같은 틀에 맞춘다
        (string Label, string Value)[] passiveRows = PassiveRows(page);
        const float rowStep = 30f;
        float rowY = 234f + (4 - passiveRows.Length) * rowStep * 0.5f;
        float rowW = colW - passiveInset * 2f;
        for (int i = 0; i < passiveRows.Length; i++)
        {
            float y = rowY + i * rowStep;
            Panel(root, "PassiveRowLine", passiveX, y - 1f, rowW, 1f, new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.2f), null).raycastTarget = false;
            Label(root, passiveRows[i].Label, passiveX + 2f, y, rowW * 0.62f, rowStep - 2f, 15, PaperSubText, TextAnchor.MiddleLeft, FontStyle.Normal);
            Text value = Label(root, passiveRows[i].Value, passiveX + rowW * 0.55f, y, rowW * 0.45f - 2f, rowStep - 2f, 17, ClassInk(classType),
                TextAnchor.MiddleRight, FontStyle.Bold);
            value.resizeTextForBestFit = true;
            value.resizeTextMinSize = 12;
            value.resizeTextMaxSize = 17;
        }

        const float statRowStep = 50f;
        const float statFirstRow = 424f;
        Title(root, "능력치", colX, statFirstRow - 48f, colW);
        ClassType heroClass = page.Member.Class;
        // 11/26: 레벨 자동 피해 성장은 뺐다. 배율은 능력치 강화(HeroUpgrades)에서만 온다
        HeroUpgrades upgrades = HeroUpgrades.Current;
        // 11/28: 배율(×1.04) 대신 늘어난 비율(+4%)로 보여 준다
        float basicBonus = HeroUpgrades.CurrentBonus(heroClass, HeroUpgrade.BasicDamage);
        float recoveryReduction = HeroUpgrades.CurrentBonus(heroClass, HeroUpgrade.SkillRecovery);

        const float statsTop = statFirstRow - 6f;
        PaperPanel(root, "StatsPanel", colX, statsTop, colW, panelBottom - statsTop);
        // 단계 글자를 옆에 둘 자리는 이 영웅이 강화를 하나라도 했을 때만 비운다 (안 했으면 값을 오른쪽 끝까지 쓴다)
        bool reserveRank = false;
        if (upgrades != null && upgrades.Data != null)
        {
            foreach (HeroUpgrade upgrade in System.Enum.GetValues(typeof(HeroUpgrade)))
            {
                reserveRank |= upgrades.Rank(heroClass, upgrade) > 0;
            }
        }

        StatRow(root, upgrades, heroClass, HeroUpgrade.MaxHealth, "최대 체력", maxHp, "0.##", colX, statFirstRow, colW, reserveRank);
        StatRow(root, upgrades, heroClass, HeroUpgrade.BasicDamage, "기본 피해", basicBonus, "+0.#%",
            colX, statFirstRow + statRowStep, colW, reserveRank);
        StatRow(root, upgrades, heroClass, HeroUpgrade.SkillRecovery, mana != null ? "구체 충전 가속" : "스킬 가속",
            recoveryReduction, "0.##%", colX, statFirstRow + statRowStep * 2f, colW, reserveRank);
        StatRow(root, upgrades, heroClass, HeroUpgrade.ResourceRecovery, $"{resourceName} 회복",
            mana != null ? mana.ManaRegenPerSecond : resource != null ? resource.RegenPerSecond : null,
            "0.##'/초'", colX, statFirstRow + statRowStep * 3f, colW, reserveRank);
        StatRow(root, upgrades, heroClass, HeroUpgrade.ResourceCapacity, $"최대 {resourceName}",
            mana != null ? mana.MaxMana : resource != null ? resource.Max : null, "0.##", colX, statFirstRow + statRowStep * 4f, colW, reserveRank);
    }

    private void VitalBar(RectTransform root, string label, float current, float maximum, float y, float width, Color fill)
    {
        float ratio = maximum > 0f ? Mathf.Clamp01(current / maximum) : 0f;
        Label(root, label, 12f, y, 100f, 28f, 18, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        Label(root, $"{current:0} / {maximum:0}", width - 150f, y, 138f, 28f, 18, PaperInk, TextAnchor.MiddleRight, FontStyle.Bold);
        // 바 테두리는 스킬 칸과 같은 책 금속 틀을 아주 얇게 두른다 (예전 회색 틀은 책 틀과 색이 달랐다)
        Panel(root, label + "Track", 12f, y + 30f, width - 24f, 18f, DarkFill, Gunmetal, card: true, cardMultiplier: 26f);
        Panel(root, label + "Fill", 15f, y + 33f, (width - 30f) * ratio, 12f, fill, null);
    }

    // 능력치 한 줄: 이름 · 지금 값 · 강화 단계 (보기 전용)
    private void StatRow(RectTransform root, HeroUpgrades upgrades, ClassType heroClass, HeroUpgrade upgrade,
        string label, float? value, string format, float x, float y, float width, bool reserveRank)
    {
        int rank = upgrades != null ? upgrades.Rank(heroClass, upgrade) : 0;
        float contentWidth = reserveRank ? width - StatValueRightInset + 10f : width;
        float labelWidth = contentWidth * 0.58f;
        float amountWidth = contentWidth - labelWidth - 10f;
        // 레벨업 카드와 같은 능력치 아이콘을 줄 앞에 둔다 (그림이 없으면 글자만)
        float labelX = x + 12f;
        Sprite statIcon = Resources.Load<Sprite>("LevelUpIcons/" + upgrade);
        if (statIcon != null)
        {
            // 밝은 아이콘이 양피지에 묻히지 않게 패시브·스킬 칸처럼 어두운 판 위에 얹는다
            const float iconSize = 38f;
            Image plate = Panel(root, "StatIconPlate_" + upgrade, x + 8f, y - 2f, iconSize, iconSize, DarkFill, Gunmetal, card: true);   // 왼쪽 페이지 테두리는 직업색 없이 청동
            plate.raycastTarget = false;
            // 방패 그림 전체를 넣으면 이 크기에서는 다섯 개가 똑같아 보인다: 가운데 문양(하트·칼·모래시계…)만 보이게 키워서 자른다
            const float iconZoom = 1.7f;
            RectTransform clip = new GameObject("StatIconClip_" + upgrade, typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            clip.SetParent(plate.transform, false);
            Anchor(clip, 4f, 4f, iconSize - 8f, iconSize - 8f);
            Image statImage = UIKit.CreateImage("StatIcon_" + upgrade, clip, statIcon, Color.white);
            statImage.raycastTarget = false;
            statImage.preserveAspect = true;
            UIKit.Place(statImage.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * (iconSize - 8f) * iconZoom);
            labelX += iconSize + 6f;
        }

        Label(root, label, labelX, y, x + labelWidth - labelX, 34f, 18, PaperSubText, TextAnchor.MiddleLeft, FontStyle.Normal);
        Text amount = Label(root, value?.ToString(format) ?? "—", x + labelWidth, y + 3f, amountWidth, 28f, 22,
            PaperInk, TextAnchor.MiddleRight, FontStyle.Bold);
        amount.resizeTextForBestFit = true;
        amount.resizeTextMinSize = 12;
        amount.resizeTextMaxSize = 22;

        if (rank > 0)
        {
            float rankX = x + width - StatControlsWidth - StatButtonInset;
            Label(root, $"{rank}단계", rankX, y, StatControlsWidth, 34f, 14, PaperSubText,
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
        Color slotAccent = ClassColor(page.Member.Class);
        for (int i = 0; i < SlotOrder.Length; i++)
        {
            if (SlotOrder[i] == _selected)
            {
                Image halo = UIKit.CreateImage("SlotHalo", root, GlowSprite(), new Color(slotAccent.r, slotAccent.g, slotAccent.b, 0.9f));
                halo.raycastTarget = false;
                Anchor(halo.rectTransform, i * step - slotSize * 0.6f, 70f - slotSize * 0.6f, slotSize * 2.2f, slotSize * 2.2f);
            }
        }

        for (int i = 0; i < SlotOrder.Length; i++)
        {
            BuildSlot(root, page, SlotOrder[i], i * step, 70f, slotSize);
        }

        SkillSlot slot = _selected;
        bool locked = page.Skills != null && !page.Skills.IsUnlocked(slot);
        // 스킬 설명 칸: 이름 · 하는 일 · 수치를 얇은 카드 틀 하나로 묶는다 (안쪽 여백 16)
        const float infoTop = 188f;
        const float infoHeight = 132f;
        const float inset = 18f;
        FrameBox(root, "SkillInfo", 0f, infoTop, width, infoHeight, null);
        // 이름 · (구분선) · 하는 일 · (구분선) · 수치 순으로 세 칸을 같은 간격으로 나눈다
        float innerWidth = width - inset * 2f;
        var ruleColor = new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.38f);
        Label(root, SkillName(page, slot), inset, infoTop + 9f, innerWidth, 34f, 23, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        Panel(root, "SkillInfoRule1", inset, infoTop + 46f, innerWidth, 1f, ruleColor, null).raycastTarget = false;
        string details = locked ? $"Lv. {page.Skills.GetUnlockLevel(slot)}에 해금" : SkillDetails(page, slot);
        // 수치는 직업색 굵은 글씨로 눈에 띄게 한다
        string ink = ColorUtility.ToHtmlStringRGB(ClassInk(page.Member.Class));
        details = System.Text.RegularExpressions.Regex.Replace(details, @"(\d[\d.,]*(?:%|m|초)?)", $"<b><color=#{ink}>$1</color></b>");
        // 수치 줄 위에 스킬이 무엇을 하는지 한두 줄로 먼저 설명한다 (패시브는 수치 줄 자체가 설명이라 따로 쓰지 않는다)
        string summary = SkillSummary(page.Member.Class, slot);
        if (slot == SkillSlot.Passive)
        {
            // 패시브는 문장 대신 왼쪽 페이지와 같은 "항목 · 값"을 2열 격자로 보여 준다 (최대 4칸 = 2줄)
            (string Label, string Value)[] rows = PassiveRows(page);
            const float gridTop = infoTop + 52f;
            const float cellH = 34f;
            const float colGap = 20f;
            float cellW = (innerWidth - colGap) * 0.5f;
            int gridRows = (rows.Length + 1) / 2;
            for (int i = 0; i < rows.Length; i++)
            {
                float cx = inset + (i % 2) * (cellW + colGap);
                float cy = gridTop + (i / 2) * cellH;
                if (i % 2 == 0 && i > 0)
                {
                    Panel(root, "PassiveGridRule", inset, cy, innerWidth, 1f, new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.2f), null).raycastTarget = false;
                }

                Label(root, rows[i].Label, cx, cy, cellW * 0.68f, cellH, 15, PaperSubText, TextAnchor.MiddleLeft, FontStyle.Normal);
                Text value = Label(root, rows[i].Value, cx + cellW * 0.45f, cy, cellW * 0.55f, cellH, 17, ClassInk(page.Member.Class),
                    TextAnchor.MiddleRight, FontStyle.Bold);
                value.resizeTextForBestFit = true;
                value.resizeTextMinSize = 12;
                value.resizeTextMaxSize = 17;
            }

            Panel(root, "PassiveGridDivider", inset + cellW + colGap * 0.5f, gridTop + 5f, 1f, gridRows * cellH - 10f,
                new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.2f), null).raycastTarget = false;
        }
        else if (summary != null)
        {
            // 각 구간(선 사이) 안에서 글자를 세로 가운데에 둔다: 설명 47~91, 수치 92~127
            Description(root, summary, inset, infoTop + 49f, innerWidth, 40f, 14, TextAnchor.MiddleLeft);
            Panel(root, "SkillInfoRule2", inset, infoTop + 91f, innerWidth, 1f, ruleColor, null).raycastTarget = false;
            Description(root, details, inset, infoTop + 94f, innerWidth, 31f, 14, TextAnchor.MiddleLeft);
        }
        else
        {
            Description(root, details, inset, infoTop + 50f, innerWidth, 75f, 14, TextAnchor.MiddleLeft);
        }

        Title(root, "특성", 0f, CardsTop - 44f, width);
        BuildTraitList(root, page, slot, locked, width);
        // 왼쪽 페이지 패널과 같은 y=680 하단 선을 긋고, 안내 글자는 그 선 아래 가운데에 둔다
        PaperPanel(root, "TraitsPanel", 0f, CardsTop - 6f, width, 680f - (CardsTop - 6f));
        Label(root, "빈 곳 클릭 / ← →  책장 넘기기     Esc / Tab  닫기", 0f, 692f, width, 26f, 15, PaperSubText, TextAnchor.MiddleCenter, FontStyle.Bold);
    }

    // 이 칸의 특성 목록. 배운 특성(여러 개 가능, 모두 켜짐)은 이름·효과를 보여 주고,
    // 아직 안 배운 특성은 "? ? ?"로 가린다 (스킬이 잠겨 있어도 가려진 목록을 보여 준다)
    private void BuildTraitList(RectTransform root, UI_PageData page, SkillSlot slot, bool locked, float width)
    {
        var traits = new List<TraitData>();
        if (page.Book != null)
        {
            foreach (TraitData candidate in page.Book.Traits)
            {
                if (candidate != null && candidate.Slot == slot)
                {
                    traits.Add(candidate);
                }
            }
        }

        if (traits.Count == 0)
        {
            Label(root, "이 스킬에는 배울 특성이 없다.", 14f, CardsTop, width - 28f, 38f, 18, PaperSubText, TextAnchor.MiddleLeft, FontStyle.Normal);
            return;
        }

        // 특성마다 따로 배운다: 배운 특성은 보여 주고, 아직 안 배운 특성은 가린다
        Sprite slotIcon = UI_SkillBar.GetIcon(page.Stats, slot, page.OrbMana);
        for (int i = 0; i < traits.Count; i++)
        {
            float y = CardsTop + i * (TraitBoxHeight + TraitBoxGap);
            if (page.Book.IsLearned(traits[i]))
            {
                BuildTraitRow(root, page.Book, traits[i], slotIcon, y, width, page.Member.Class);
            }
            else
            {
                BuildHiddenTraitRow(root, traits[i], y, width, locked);
            }
        }
    }

    // 양피지 위 강조 글자색. 지금은 직업 구분 없이 황금색 하나 (직업색으로 돌아갈 수 있게 인자는 남겨 둔다)
    private static Color ClassInk(ClassType classType)
    {
        return NumberInk;   // 수치 글씨: 밝은 금색은 종이 위에서 안 읽혀서 짙은 호박색으로 (직업 구분 없이)
    }

    // 중심 (cx, cy)에 놓는 작은 마름모 보석: 어두운 테두리 위에 색을 얹는다
    private static void DiamondMark(RectTransform root, string objectName, float cx, float cy, float size, Color color)
    {
        for (int i = 0; i < 2; i++)
        {
            bool outline = i == 0;
            Image diamond = UIKit.CreateImage(outline ? objectName + "Outline" : objectName, root, null,
                outline ? new Color(0.06f, 0.05f, 0.05f, 0.9f) : Color.Lerp(color, Color.white, 0.2f));
            diamond.raycastTarget = false;
            RectTransform rect = diamond.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(cx, -cy);
            rect.sizeDelta = Vector2.one * (outline ? size + 3.5f : size);
            rect.localRotation = Quaternion.Euler(0f, 0f, 45f);
        }
    }

    // 특성 행: 왼쪽 아이콘 판(스킬 칸 아이콘 + 직업색 마름모 배지) · 이름 · 상태 알약 · 설명 · 변화 값 칩
    private const float TraitPlateSize = 52f;
    private const float TraitPlateX = 16f;

    private void BuildTraitRow(RectTransform root, TraitBook book, TraitData trait, Sprite slotIcon, float y, float width, ClassType classType)
    {
        // 켜진 특성은 황금색 틀, 나머지는 중립 틀
        bool active = book.IsActive(trait);
        Color accent = SelectGold;
        FrameBox(root, "TraitBox", 0f, y, width, TraitBoxHeight, active ? accent : null);

        float plateY = y + (TraitBoxHeight - TraitPlateSize) * 0.5f;
        Image plate = Panel(root, "TraitIconPlate", TraitPlateX, plateY, TraitPlateSize, TraitPlateSize, DarkFill, active ? accent : Gunmetal, card: true);
        plate.raycastTarget = false;
        if (slotIcon != null)
        {
            Image icon = UIKit.CreateImage("TraitIcon", plate.transform, slotIcon, active ? Color.white : new Color(0.72f, 0.70f, 0.68f));
            icon.raycastTarget = false;
            icon.preserveAspect = true;
            Anchor(icon.rectTransform, 4f, 4f, TraitPlateSize - 8f, TraitPlateSize - 8f);
            icon.transform.SetAsFirstSibling();
        }

        // 스킬 칸의 특성 표시(칸 안 오른쪽 위 직업색 마름모)와 같은 자리·모양으로, 칸 크기 비율(52/80)에 맞춘다
        if (active)
        {
            DiamondMark(root, "TraitMark", TraitPlateX + TraitPlateSize - 9f, plateY + 9f, 8f, accent);
        }

        float textX = TraitPlateX + TraitPlateSize + 14f;
        const float pillW = 78f;
        const float pillH = 22f;
        float pillX = width - 16f - pillW;
        Image pill = Panel(root, "TraitPill", pillX, y + 11f, pillW, pillH,
            active ? Color.Lerp(accent, PaperInk, 0.35f) : new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.10f), null);
        pill.raycastTarget = false;
        Label(root, active ? "적용 중" : "선택 가능", pillX, y + 11f, pillW, pillH, 13, active ? Color.white : PaperSubText,
            TextAnchor.MiddleCenter, FontStyle.Bold);
        Label(root, trait.DisplayName, textX, y + 8f, pillX - textX - 8f, 28f, 20, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);

        // 변화 값(피해 +15% 등)은 설명 문장에서 빼 오른쪽 칩으로 보여 준다
        string change = TraitChange(trait);
        bool hasChip = !string.IsNullOrEmpty(change);
        const float chipW = 118f;
        float descriptionWidth = width - textX - 16f - (hasChip ? chipW + 10f : 0f);
        Description(root, UIKit.PlayerText(trait.Description), textX, y + 40f, descriptionWidth, TraitBoxHeight - 46f, 12);
        if (hasChip)
        {
            float chipX = width - 16f - chipW;
            Panel(root, "TraitChip", chipX, y + 44f, chipW, 30f, new Color(accent.r, accent.g, accent.b, 0.16f), null).raycastTarget = false;
            Text chip = Label(root, change, chipX + 4f, y + 44f, chipW - 8f, 30f, 17, ClassInk(classType), TextAnchor.MiddleCenter, FontStyle.Bold);
            chip.resizeTextForBestFit = true;
            chip.resizeTextMinSize = 11;
            chip.resizeTextMaxSize = 17;
        }
    }

    private void BuildHiddenTraitRow(RectTransform root, TraitData trait, float y, float width, bool locked)
    {
        var hidden = new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.62f);
        FrameBox(root, "TraitBox", 0f, y, width, TraitBoxHeight, null);
        float plateY = y + (TraitBoxHeight - TraitPlateSize) * 0.5f;
        Image plate = Panel(root, "TraitIconPlate", TraitPlateX, plateY, TraitPlateSize, TraitPlateSize, DarkFill, Gunmetal, card: true);
        plate.raycastTarget = false;
        Label(root, "?", TraitPlateX, plateY, TraitPlateSize, TraitPlateSize, 28, new Color(0.62f, 0.58f, 0.52f), TextAnchor.MiddleCenter, FontStyle.Bold);

        float textX = TraitPlateX + TraitPlateSize + 14f;
        Label(root, "? ? ?", textX, y + 8f, width - textX - 16f, 28f, 20, hidden, TextAnchor.MiddleLeft, FontStyle.Bold);
        Label(root, locked ? "스킬을 해금하면 배울 수 있다." : "아직 해금하지 않은 특성이다.", textX, y + 40f, width - textX - 16f, 30f, 15, hidden,
            TextAnchor.MiddleLeft, FontStyle.Normal);
    }

    // 설명 칸: 양피지 위에 옅게 깔고 얇은 카드 틀을 두른다. tint가 있으면 틀과 바탕에 그 색을 살짝 입힌다
    private void FrameBox(RectTransform root, string objectName, float x, float y, float w, float h, Color? tint)
    {
        Color fill = tint.HasValue
            ? new Color(tint.Value.r, tint.Value.g, tint.Value.b, 0.13f)
            : new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.055f);
        Image box = Panel(root, objectName, x, y, w, h, fill, tint ?? Gunmetal, card: true, cardMultiplier: BoxFrame);
        box.raycastTarget = false;
    }

    // 가운데가 밝고 가장자리로 부드럽게 사라지는 방사형 그림 (초상화 빛과 선택 칸 빛에 같이 쓴다)
    private static Sprite GlowSprite()
    {
        return _glowSprite ??= UI_StarShine.DrawSprite(64, (x, y) =>
        {
            float edge = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y));
            return new Color(1f, 1f, 1f, edge * edge * (3f - 2f * edge));
        });
    }

    private void BuildSlot(RectTransform root, UI_PageData page, SkillSlot slot, float x, float y, float size)
    {
        bool selected = slot == _selected;
        bool locked = page.Skills != null && !page.Skills.IsUnlocked(slot);
        Color accent = ClassColor(page.Member.Class);
        Color fill = locked ? DarkFill : CardFill;
        if (selected)
        {
            // 선택 표시: 칸 뒤 직업색 빛 + 직업색을 섞은 바탕 + 두꺼운 틀 (아래에서 설명 칸으로 이어지는 마름모는 뒤에서 그린다)
            // (뒤 빛은 옆 칸을 덮지 않도록 BuildRight에서 모든 칸보다 먼저 깐다)
            Image outline = Panel(root, "SlotOutline_" + slot, x - 4f, y - 4f, size + 8f, size + 8f, Color.Lerp(accent, Color.white, 0.15f), null);
            outline.raycastTarget = false;
            fill = Color.Lerp(fill, accent, locked ? 0.15f : 0.38f);
        }

        Image image = Panel(root, "Slot_" + slot, x, y, size, size, fill,
            selected ? accent : Gunmetal, card: true, cardMultiplier: selected ? ThinCardFrame * 0.62f : 0f);
        image.raycastTarget = true;
        Sprite icon = UI_SkillBar.GetIcon(page.Stats, slot, page.OrbMana);
        if (icon != null)
        {
            Image skillIcon = UIKit.CreateImage("SkillIcon", image.transform, icon,
                locked ? new Color(0.45f, 0.44f, 0.43f) : selected ? Color.white : new Color(0.72f, 0.70f, 0.68f));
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

        Label(root, key, x - 3f, y + size + 4f, size + 6f, 22f, selected ? 16 : 14, selected ? Color.Lerp(ClassColor(page.Member.Class), PaperInk, 0.65f) : PaperInk,
            TextAnchor.MiddleCenter, FontStyle.Bold);
        if (ActiveTrait(page, slot) != null)
        {
            // 특성이 켜진 칸: 칸 오른쪽 위에 직업색 마름모 보석 (HUD의 충전 점과 같은 말씨)
            DiamondMark(root, "Pip", x + size - 13f, y + 13f, 11f, ClassColor(page.Member.Class));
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

    // 스킬이 하는 일 한두 줄 (11/26 기획서 「플레이어 상세 기획서 — 스킬 변경 반영판」 기준). 조작 안내(TutorialData)와 같은 말투로 쓰되,
    // 안내가 옛 스킬 설명이라 다른 곳(광전사 E, 메이지 Q)은 기획서를 따랐다. 이름과 수치는 SkillData에서 읽으므로 여기에는 쓰지 않는다.
    // 스킬 설명이 데이터(SkillData)로 들어가면 이 표를 지운다
    private static string SkillSummary(ClassType classType, SkillSlot slot)
    {
        return (classType, slot) switch
        {
            (ClassType.Berserker, SkillSlot.Basic) => "도끼를 X자로 세 번 이어서 벤다.",
            (ClassType.Berserker, SkillSlot.Heavy) => "제자리에서 내려찍고 충격파를 일으킨다.",
            (ClassType.Berserker, SkillSlot.Dodge) => "앞으로 크게 도약하며 피한다. 직후 Q·E를 이어 쓸 수 있다.",
            (ClassType.Berserker, SkillSlot.Q) => "뛰어올라 내려찍는다.",
            (ClassType.Berserker, SkillSlot.E) => "빠르게 한 번 크게 베고, 준 피해의 일부를 회복한다.",
            (ClassType.Berserker, SkillSlot.R) => "거대해져 강해진다. 끝나면 잠시 탈진한다.",
            (ClassType.Crossbow, SkillSlot.Basic) => "움직이면서 석궁을 연달아 쏜다.",
            (ClassType.Crossbow, SkillSlot.Heavy) => "앞쪽으로 화살을 부채꼴로 쏟아낸다.",
            (ClassType.Crossbow, SkillSlot.Dodge) => "멀리 도약해 피한다. 직후 첫 평타가 강해진다.",
            (ClassType.Crossbow, SkillSlot.Q) => "유도 볼트가 주변 적에게 튕겨 나간다.",
            (ClassType.Crossbow, SkillSlot.E) => "앞쪽에 화살비를 내린다.",
            (ClassType.Crossbow, SkillSlot.R) => "시간을 늦추고 사방으로 난사한다. 그동안 무적이다.",
            (ClassType.Mage, SkillSlot.Basic) => "세 발이 한 점으로 모여 적을 관통한다.",
            (ClassType.Mage, SkillSlot.Heavy) => "중력장을 만들어 안의 적을 느리게 한다.",
            (ClassType.Mage, SkillSlot.Dodge) => "짧은 거리를 순간이동한다.",
            (ClassType.Mage, SkillSlot.Q) => "구슬이 공중에 멈춰 적을 중독시킨다. 중독된 적을 E·R로 맞히면 폭발한다.",
            (ClassType.Mage, SkillSlot.E) => "폭풍이 터지며 적을 날려 보낸다.",
            (ClassType.Mage, SkillSlot.R) => "적을 빨아들이는 구체. 멀리 갈수록 강하다.",
            _ => null,
        };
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
                details.Add($"마법 구슬 {orbCost}개");
            }
        }

        // 레벨업 보상으로 올린 스킬 랭크와 그 피해 배율
        if (page.Skills != null && (slot == SkillSlot.Q || slot == SkillSlot.E || slot == SkillSlot.R))
        {
            details.Add($"Lv. {rank}");
            if (rank > 1)
            {
                details.Add($"피해 {page.Skills.GetDamageMultiplier(slot) - 1f:+0.#%}");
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

    // 왼쪽 패시브 칸의 "항목 · 값" 줄 (PassiveEffect와 같은 수치, 최대 4줄)
    private static (string Label, string Value)[] PassiveRows(UI_PageData page)
    {
        MageOrbMana orbMana = page.OrbMana;
        if (orbMana != null)
        {
            return new[]
            {
                ("마법 구슬", $"최대 {orbMana.Max}개"),
                ("구슬 회복", $"{orbMana.RechargeSeconds:0.##}초마다 1개"),
                ("마나", $"{orbMana.MaxMana:0} · 초당 {orbMana.ManaRegenPerSecond:0.##}"),
                ("Q·E·R 비용", "구슬 + 마나"),
            };
        }

        PassiveData passive = page.Stats != null ? page.Stats.Passive : null;
        if (passive == null)
        {
            return new[] { ("패시브 정보", "없음") };
        }

        return page.Member.Class switch
        {
            ClassType.Berserker => new[]
            {
                ("중첩 (기본·강공격 적중)", $"최대 {passive.Get("MaxStacks"):0}"),
                ("중첩당 기본 피해", $"+{passive.Get("DamageBonusPerStack"):0.##%}"),
                ("최대 중첩 강공격 범위", $"+{passive.Get("HeavyRangeBonusAtMax"):0.##%}"),
                ("미적중 시 초기화", $"{passive.Get("ResetSeconds"):0.##}초"),
            },
            ClassType.Crossbow => new[]
            {
                ("중첩 (기본 사격 적중)", $"최대 {passive.Get("MaxStacks"):0}"),
                ("중첩당 기본 피해", $"+{passive.Get("DamageBonusPerStack"):0.##%}"),
                ("중첩당 이동 속도", $"+{passive.Get("MoveBonusPerStack"):0.##%}"),
                ("미적중 시 초기화", $"{passive.Get("ResetSeconds"):0.##}초"),
            },
            _ => new[] { ("패시브 정보", "없음") },
        };
    }

    private static string PassiveEffect(UI_PageData page)
    {
        MageOrbMana orbMana = page.OrbMana;
        if (orbMana != null)
        {
            return $"마법 구슬을 최대 {orbMana.Max}개 보유하고 {orbMana.RechargeSeconds:0.##}초마다 1개씩 회복한다.\n" +
                $"마나는 최대 {orbMana.MaxMana:0}, 초당 {orbMana.ManaRegenPerSecond:0.##} 회복한다. Q·E·R은 구슬과 마나를 쓴다.";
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
            _ => string.Empty,
        };
    }

    private static string ClassName(ClassType classType)
    {
        return classType switch
        {
            ClassType.Berserker => "Berserker",
            ClassType.Crossbow => "Ranger",
            ClassType.Mage => "Mage",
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
            ClassType.Berserker => new Color(0.84f, 0.36f, 0.30f),   // 핏빛 빨강을 양피지에 맞게 누른 색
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

    // card가 true이면 HUD 스킬 칸·레벨업 카드와 같은 청동 카드 틀(UILevelUpCard)을 얇게 두른다 (두께는 틀 그림 테두리 ÷ ThinCardFrame)
    private Image Panel(Transform parent, string objectName, float x, float y, float w, float h, Color fill, Color? border, bool metal = false, bool card = false, float cardMultiplier = 0f)
    {
        Image image = UIKit.CreateImage(objectName, parent, null, fill);
        Anchor(image.rectTransform, x, y, w, h);
        // 얇게 써도 금속으로 읽히도록 카드 틀에서 금속 띠만 모아 밝게 만든 책 전용 틀(UIBookFrame, 9-slice 80)을 쓴다
        _bookFrame ??= Resources.Load<Sprite>("UIBookFrame");
        bool useCard = card && _bookFrame != null;
        bool useMetal = !useCard && metal && _metalFrame != null;
        Sprite frameSprite = useCard ? _bookFrame : useMetal ? _metalFrame : _stoneFrame != null ? _stoneFrame : Theme.Frame;
        if (border.HasValue && frameSprite != null)
        {
            var agedMetal = new Color(0.88f, 0.82f, 0.73f);
            // 틀은 청동색이라 직업색은 살짝만 섞고, 선택되지 않은 칸(Gunmetal)은 그림 색 그대로 둔다
            Color frameColor = useCard ? Color.Lerp(Color.white, border.Value, border.Value == Gunmetal ? 0f : 0.35f)
                : useMetal ? Color.Lerp(agedMetal, border.Value, 0.25f) : border.Value;
            Image frame = UIKit.CreateImage("Frame", image.transform, frameSprite, frameColor);
            frame.fillCenter = false;
            if (useCard)
            {
                frame.type = Image.Type.Sliced;
                // 밝은 청동이 양피지에 묻히지 않도록 바깥에 어두운 윤곽을 얇게 두른다
                Outline contour = frame.gameObject.AddComponent<Outline>();
                contour.effectColor = new Color(0.10f, 0.07f, 0.04f, 0.8f);
                contour.effectDistance = new Vector2(1f, 1f);
            }

            frame.pixelsPerUnitMultiplier = useCard ? (cardMultiplier > 0f ? cardMultiplier : ThinCardFrame) : useMetal ? Mathf.Max(20f, 800f / Mathf.Min(w, h)) : 6f;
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
        if (style == FontStyle.Normal)
        {
            // 가는 글씨는 양피지 위에서 흐려 보여서, 같은 색의 얇은 외곽선으로 획을 굵게 한다
            Outline stroke = text.gameObject.AddComponent<Outline>();
            stroke.effectColor = new Color(color.r, color.g, color.b, color.a * 0.55f);
            stroke.effectDistance = new Vector2(0.6f, 0.6f);
        }

        return text;
    }

    private static void Description(Transform parent, string content, float x, float y, float width, float height, int minSize,
        TextAnchor anchor = TextAnchor.UpperLeft)
    {
        const int fontSize = 18;
        Text text = Label(parent, content, x, y, width, height, fontSize, PaperSubText, anchor, FontStyle.Normal);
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
