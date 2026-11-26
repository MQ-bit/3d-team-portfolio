using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 캐릭터 창(책): T로 연다. 펼침면 하나가 파티 영웅 한 명이다.
/// - 왼쪽 페이지: 이름·직업, 캐릭터 칸, 체력·뼈, 패시브, 기본 능력치, 동료일 때 (ClassStatsData).
/// - 오른쪽 페이지: 전투 스킬 7칸(평타·강공격·회피·Q·E·R·패시브)과 선택한 칸의 특성 카드. 카드를 누르면 사고, 산 칸은 무료로 바꾼다 (UI_TraitBar와 같은 규칙).
/// - 영웅을 바꾸면 책장이 넘어간다 (UI_BookPageTurn). ←/→, 페이지 바깥 가장자리 클릭, 위쪽 버튼으로 넘기고 Esc·C·X로 닫는다.
/// 특성 구매·해금은 지금 조종 중인 영웅(뼈 지갑이 그 영웅 것)만 한다. 다른 영웅 장은 보기 전용이다.
/// 열려 있는 동안 게임이 멈추고(TimeControl) 조종 중인 몸의 입력이 꺼진다. 표시물은 모두 코드로 만든다 (책 그림만 Resources/UIBook).
/// 씬이나 프리팹에 붙이지 않는다: 처음 씬이 열릴 때 스스로 만들어 두고, 조종하는 영웅이 있을 때만 열린다.
/// 책 그림·넘김 효과는 MQ-bit/2d-team-portfolio에서 옮겨 왔다.
/// </summary>
public sealed class UI_CharacterBook : MonoBehaviour
{
    // ---- 연출 파라미터 (게임플레이 수치 아님)
    private const int SortingOrder = 70;   // HUD(10)·특성 팝업(60) 위, 조작 안내(90)·결과 화면(100) 아래
    private const float FadeSeconds = 0.15f;
    private const float GlowSpeed = 4f;
    private const int CardCount = 3;
    private const float CardsTop = 256f;   // 오른쪽 페이지에서 특성 카드(또는 잠김·없음 안내)가 시작하는 높이
    private static readonly Vector2 BookSize = new(1740f, 1000f);   // 책 그림(1061×640)보다 가로·세로로 늘려 쓴다
    // 내용을 처음 설계한 크기. 모든 좌표는 이 크기 기준이고, 아래 안전 영역에 맞춰 통째로 줄여 넣는다
    private const float DesignWidth = 624f;
    private const float DesignHeight = 724f;
    // 책 그림(UIBook.png, 1061×640)의 페이지는 연한 갈색 테두리선(5픽셀)이 안쪽 영역을 둘러싸고 있다. 그림 픽셀로 잰 안쪽 영역:
    // 왼쪽 페이지 x 52~498, 오른쪽 페이지 x 562~1008, 둘 다 y 25~557 (위가 0). 내용은 이 안에만 놓는다:
    // 가장자리 가운데(y 271~294)의 점·선 장식이 테두리선에서 안쪽으로 25픽셀까지 들어와 있어서, 그 끝에서 10픽셀 더 띄운 36픽셀을 가로 여백으로 둔다.
    // 아래 24, 위 40픽셀은 위쪽 두 모서리의 소용돌이 장식과 아래 가운데 장식을 피하는 여백이다
    private const float SpriteWidth = 1061f;
    private const float SpriteHeight = 640f;
    private const float SideMargin = 36f;
    private static readonly Rect LeftPageArea = SpriteArea(52f + SideMargin, 498f - SideMargin, 25f + 40f, 557f - 24f);
    private static readonly Rect RightPageArea = SpriteArea(562f + SideMargin, 1008f - SideMargin, 25f + 40f, 557f - 24f);
    // 종이가 움직이는 페이지 전체(테두리·장식 포함). 책장 넘김 효과와 "빈 곳 클릭" 영역이 이 크기를 쓴다
    private static readonly Rect LeftTurnArea = new(0.028f, 0.075f, 0.460f, 0.910f);
    private static readonly Rect RightTurnArea = new(0.512f, 0.075f, 0.460f, 0.910f);

    private static readonly SkillSlot[] SlotOrder =
    {
        SkillSlot.Basic, SkillSlot.Heavy, SkillSlot.Dodge, SkillSlot.Q, SkillSlot.E, SkillSlot.R, SkillSlot.Passive,
    };

    private static readonly TraitTier[] TierOrder = { TraitTier.Basic, TraitTier.Extra, TraitTier.Ultimate };

    // 양피지 위에 올릴 색
    private static readonly Color Ink = new(0.20f, 0.12f, 0.07f, 1f);
    private static readonly Color Muted = new(0.42f, 0.31f, 0.20f, 1f);
    private static readonly Color Cream = new(0.96f, 0.90f, 0.74f, 1f);
    private static readonly Color Gold = new(0.78f, 0.62f, 0.28f, 1f);
    private static readonly Color GoldDark = new(0.50f, 0.36f, 0.16f, 1f);
    private static readonly Color Accent = new(1f, 0.82f, 0.30f, 1f);
    private static readonly Color Good = new(0.58f, 0.86f, 0.42f, 1f);
    private static readonly Color Bad = new(0.86f, 0.42f, 0.34f, 1f);
    private static readonly Color BandFill = new(0.36f, 0.13f, 0.09f, 0.9f);
    private static readonly Color PanelFill = new(0.35f, 0.24f, 0.12f, 0.16f);
    private static readonly Color DarkFill = new(0.17f, 0.11f, 0.08f, 0.96f);
    private static readonly Color CardFill = new(0.24f, 0.16f, 0.10f, 0.97f);
    private static readonly Color CardHover = new(0.34f, 0.23f, 0.12f, 0.99f);
    private static readonly Color Dim = new(0.02f, 0.015f, 0.02f, 0.72f);

    private enum Mode
    {
        None,   // 이 칸에 특성이 없음
        Locked, // 스킬이 아직 잠김
        Buy,    // 아직 특성을 안 샀음
        Swap,   // 샀고 다른 특성으로 바꿀 수 있음
        Done,   // 다 샀음 (고를 것이 하나뿐)
    }

    private sealed class UI_PageData
    {
        public PartyMember Member;
        public ClassStatsData Stats;
        public TraitBook Book;
        public SkillBook Skills;
        public bool Editable;
    }

    private sealed class UI_ClickItem
    {
        public UI_ClickTarget Click;
        public Image Image;
        public Color BaseColor;
        public Color HoverColor;
    }

    private Canvas _canvas;
    private CanvasGroup _group;
    private RectTransform _book;
    private CanvasGroup _bookGroup;
    private RectTransform _leftPage;
    private RectTransform _rightPage;
    private RectTransform _leftContent;
    private RectTransform _rightContent;
    private CanvasGroup _leftGroup;
    private CanvasGroup _rightGroup;
    private UI_BookPageTurn _turn;
    private BookPageClickArea _prevArea;
    private BookPageClickArea _nextArea;

    private readonly List<PartyMember> _members = new();
    private readonly List<UI_ClickItem> _items = new();
    private readonly List<Outline> _glows = new();
    private readonly List<TraitData> _options = new();
    private readonly List<TraitData> _scratch = new();

    private bool _open;
    private int _index;
    private SkillSlot _selected = SkillSlot.Q;
    private float _alpha;
    private GameObject _body;
    private bool _disabledInput;

    private const float PageWidth = DesignWidth;

    // 그림 픽셀 범위(위가 0)를 책 크기에 대한 비율 영역(아래-왼쪽 기준)으로 바꾼다
    private static Rect SpriteArea(float xMin, float xMax, float yTop, float yBottom)
    {
        return new Rect(xMin / SpriteWidth, 1f - yBottom / SpriteHeight, (xMax - xMin) / SpriteWidth, (yBottom - yTop) / SpriteHeight);
    }

    // 씬이 처음 열릴 때 하나만 만든다 (TraitDebugPanel과 같은 방식). 프리팹·씬을 고치지 않는다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (FindFirstObjectByType<UI_CharacterBook>() != null)
        {
            return;
        }

        UI_CharacterBook book = new GameObject(nameof(UI_CharacterBook)).AddComponent<UI_CharacterBook>();
        DontDestroyOnLoad(book.gameObject);
    }

    private void OnDisable()
    {
        Close();
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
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

    private void Open()
    {
        // 다른 화면(조작 안내, 특성 팝업, 결과 화면)이 게임을 멈춘 동안이나 조종 중인 영웅이 쓰러진 동안에는 열지 않는다.
        // 결과 화면은 TimeControl 없이 timeScale을 0으로 두므로 timeScale도 같이 본다
        if (_open || !Party.HasPlayer || Party.Player.Object == null || TimeControl.IsPaused || Time.timeScale <= 0f
            || (Party.Player.Health != null && Party.Player.Health.Current <= 0f))
        {
            return;
        }

        EnsureBuilt();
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
        page.Editable = member.IsPlayer && page.Book != null;
        return page;
    }

    // ---------------------------------------------------------------- 책 만들기

    private void EnsureBuilt()
    {
        if (_canvas != null)
        {
            return;
        }

        UIKit.EnsureEventSystem();
        _canvas = UIKit.CreateCanvas("CharacterBookCanvas", transform, SortingOrder, out _group);
        _canvas.gameObject.SetActive(false);

        // 뒤를 어둡게: 클릭이 게임으로 새지 않게 막는다
        Image dim = UIKit.CreateImage("Dim", _canvas.transform, null, Dim);
        UIKit.Stretch(dim.rectTransform);
        dim.raycastTarget = true;

        var bookObject = new GameObject("Book", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        bookObject.transform.SetParent(_canvas.transform, false);
        _book = (RectTransform)bookObject.transform;
        _book.anchorMin = new Vector2(0.5f, 0.5f);
        _book.anchorMax = new Vector2(0.5f, 0.5f);
        _book.pivot = new Vector2(0.5f, 0.5f);
        _book.sizeDelta = BookSize;
        _bookGroup = bookObject.GetComponent<CanvasGroup>();
        Image bookImage = bookObject.GetComponent<Image>();
        bookImage.sprite = Resources.Load<Sprite>("UIBook");
        bookImage.color = bookImage.sprite != null ? Color.white : new Color(0.88f, 0.80f, 0.62f, 1f);
        bookImage.raycastTarget = true;

        // 페이지 전체를 덮는 빈 곳 클릭 영역: 내용보다 먼저(아래에) 만든다. 칸·카드 같은 다른 클릭 대상이 있는 곳은 비켜 준다
        _prevArea = CreatePageClickArea("PrevPage", LeftTurnArea, true);
        _nextArea = CreatePageClickArea("NextPage", RightTurnArea, false);
        _leftPage = CreatePage("LeftPage", LeftPageArea, out _leftContent, out _leftGroup);
        _rightPage = CreatePage("RightPage", RightPageArea, out _rightContent, out _rightGroup);

        // 넘김 층은 책 안의 마지막 자식이어야 한다 (모든 것 위에 그려진다).
        // 종이는 내용 영역이 아니라 페이지 전체(클릭 영역과 같은 크기)가 통째로 넘어간다
        _turn = gameObject.AddComponent<UI_BookPageTurn>();
        _turn.Init(_book, (RectTransform)_prevArea.transform, (RectTransform)_nextArea.transform, _bookGroup, _leftGroup, _rightGroup);
    }

    private RectTransform CreatePage(string objectName, Rect area, out RectTransform content, out CanvasGroup group)
    {
        var pageObject = new GameObject(objectName, typeof(RectTransform));
        pageObject.transform.SetParent(_book, false);
        var page = (RectTransform)pageObject.transform;
        page.anchorMin = new Vector2(area.xMin, area.yMin);
        page.anchorMax = new Vector2(area.xMax, area.yMax);
        page.offsetMin = Vector2.zero;
        page.offsetMax = Vector2.zero;

        var contentObject = new GameObject("Content", typeof(RectTransform), typeof(CanvasGroup));
        contentObject.transform.SetParent(page, false);
        content = (RectTransform)contentObject.transform;
        // 설계 크기 그대로 만들고, 안전 영역 안에 비율을 지켜 줄여 가운데에 놓는다
        content.anchorMin = new Vector2(0.5f, 0.5f);
        content.anchorMax = new Vector2(0.5f, 0.5f);
        content.pivot = new Vector2(0.5f, 0.5f);
        content.sizeDelta = new Vector2(DesignWidth, DesignHeight);
        content.anchoredPosition = Vector2.zero;
        float scale = Mathf.Min(BookSize.x * area.width / DesignWidth, BookSize.y * area.height / DesignHeight);
        content.localScale = new Vector3(scale, scale, 1f);
        group = contentObject.GetComponent<CanvasGroup>();
        return page;
    }

    // 페이지 전체의 빈 곳: 왼쪽 페이지를 누르면 이전 장, 오른쪽 페이지를 누르면 다음 장으로 넘어간다 (진짜 책처럼)
    private BookPageClickArea CreatePageClickArea(string objectName, Rect area, bool previous)
    {
        var areaObject = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(BookPageClickArea));
        areaObject.transform.SetParent(_book, false);
        var rect = (RectTransform)areaObject.transform;
        rect.anchorMin = new Vector2(area.xMin, area.yMin);
        rect.anchorMax = new Vector2(area.xMax, area.yMax);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        Image image = areaObject.GetComponent<Image>();
        image.color = new Color(1f, 1f, 1f, 0f);
        image.raycastTarget = true;
        // 알파 0인 투명 메시는 기본으로 컬링돼 레이캐스트에 안 잡힌다: 끄지 않으면 클릭이 이 영역에 닿지 않는다
        image.canvasRenderer.cullTransparentMesh = false;
        BookPageClickArea click = areaObject.GetComponent<BookPageClickArea>();
        click.transition = Selectable.Transition.None;
        click.targetGraphic = image;
        click.onClick.AddListener(() => TurnPage(!previous));
        return click;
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
        _prevArea.interactable = _index > 0;
        _nextArea.interactable = _index < _members.Count - 1;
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
        _glows.Clear();
        UI_PageData page = GetPage(_index);
        BuildLeft(page);
        BuildRight(page);
        UpdateNavigation();
    }

    private void RebuildRight()
    {
        Clear(_rightContent);
        _items.Clear();
        _glows.Clear();
        BuildRight(GetPage(_index));
    }

    // ---------------------------------------------------------------- 왼쪽 페이지

    private void BuildLeft(UI_PageData page)
    {
        RectTransform root = _leftContent;
        ClassType classType = page.Member.Class;
        Color accent = ClassColor(classType);
        float width = PageWidth;

        Label(root, ClassName(classType), 0f, 0f, width, 64f, 50, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
        Label(root, ClassSubtitle(classType), 0f, 62f, width, 28f, 19, Muted, TextAnchor.MiddleLeft, FontStyle.Normal);

        // 캐릭터 칸: 3D 캐릭터가 들어올 자리 (지금은 직업 색 실루엣)
        float portraitW = width * 0.394f;
        Panel(root, "Portrait", 0f, 104f, portraitW, 430f, DarkFill, GoldDark);
        Panel(root, "Figure", portraitW * 0.29f, 160f, portraitW * 0.42f, 300f, new Color(accent.r, accent.g, accent.b, 0.8f), null);
        Label(root, ClassName(classType).Substring(0, 1), portraitW * 0.29f, 160f, portraitW * 0.42f, 300f, 90, new Color(0f, 0f, 0f, 0.32f), TextAnchor.MiddleCenter, FontStyle.Bold);
        Label(root, "3D 캐릭터 (준비 중)", 0f, 112f, portraitW, 26f, 15, new Color(0.7f, 0.62f, 0.5f, 1f), TextAnchor.MiddleCenter, FontStyle.Normal);

        // 체력 · 뼈
        Panel(root, "Vitals", 0f, 548f, portraitW, 132f, PanelFill, GoldDark);
        float hp = page.Member.Health != null ? page.Member.Health.Current : 0f;
        float maxHp = page.Member.Health != null ? page.Member.Health.Max : (page.Stats != null ? page.Stats.MaxHp : 0f);
        Label(root, "체력", 12f, 556f, 100f, 30f, 19, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
        Label(root, $"{hp:0} / {maxHp:0}", portraitW - 150f, 556f, 138f, 30f, 19, Ink, TextAnchor.MiddleRight, FontStyle.Bold);
        Panel(root, "HpBack", 12f, 592f, portraitW - 24f, 20f, new Color(0.11f, 0.07f, 0.05f, 1f), GoldDark);
        float ratio = maxHp > 0f ? Mathf.Clamp01(hp / maxHp) : 0f;
        Panel(root, "HpFill", 12f, 592f, (portraitW - 24f) * ratio, 20f, new Color(0.72f, 0.20f, 0.14f, 1f), null);
        Label(root, "보유 뼈", 12f, 628f, 100f, 30f, 19, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
        BoneWallet wallet = BoneWallet.Current;
        Label(root, wallet != null ? wallet.Bones.ToString() : "-", portraitW - 100f, 628f, 52f, 30f, 21, Ink, TextAnchor.MiddleRight, FontStyle.Bold);
        Image bone = UIKit.CreateBoneIcon(root, 24f);
        Anchor(bone.rectTransform, portraitW - 42f, 631f, 24f, 24f);

        // 가운데 열: 패시브 · 기본 능력치 · 동료일 때
        float colX = portraitW + 20f;
        float colW = width - colX;
        Title(root, "패시브", colX, 104f, colW);
        Panel(root, "PassivePanel", colX, 146f, colW, 90f, PanelFill, GoldDark);
        string passiveName = page.Stats != null && page.Stats.Passive != null ? page.Stats.Passive.DisplayName : "-";
        Label(root, passiveName, colX, 154f, colW, 40f, 26, Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
        Label(root, "아래 오른쪽 장의 '패시브' 칸에서 특성을 고른다.", colX + 10f, 194f, colW - 20f, 38f, 15, Muted, TextAnchor.UpperCenter, FontStyle.Normal);

        Title(root, "기본 능력치", colX, 254f, colW);
        Panel(root, "StatsPanel", colX, 296f, colW, 132f, PanelFill, GoldDark);
        if (page.Stats != null)
        {
            StatRow(root, "최대 체력", page.Stats.MaxHp.ToString("0"), colX, 302f, colW);
            StatRow(root, "이동 속도", page.Stats.MoveSpeed.ToString("0.#"), colX, 340f, colW);
            StatRow(root, "회전 속도", page.Stats.TurnSpeed.ToString("0"), colX, 378f, colW);
        }

        Title(root, "동료일 때", colX, 446f, colW);
        Panel(root, "CompanionPanel", colX, 488f, colW, 100f, PanelFill, GoldDark);
        Label(root, CompanionText(page), colX + 12f, 494f, colW - 24f, 88f, 17, Ink, TextAnchor.UpperLeft, FontStyle.Normal);
    }

    private static string CompanionText(UI_PageData page)
    {
        if (page.Stats == null)
        {
            return string.Empty;
        }

        SkillSlot slot = page.Stats.CompanionSkillSlot;
        SkillData skill = page.Stats.GetSkill(slot);
        string skillName = skill != null ? skill.DisplayName : slot.ToString();
        return $"{SlotKey(slot)} · {skillName} (피해 {page.Stats.CompanionDamageRatio * 100f:0}%)\n조종하지 않을 때는 AI가 쓴다.";
    }

    private void StatRow(RectTransform root, string label, string value, float x, float y, float width)
    {
        Label(root, label, x + 14f, y, width * 0.5f, 34f, 20, Ink, TextAnchor.MiddleLeft, FontStyle.Normal);
        Label(root, value, x + width * 0.5f, y, width * 0.5f - 14f, 34f, 20, Ink, TextAnchor.MiddleRight, FontStyle.Bold);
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
        Mode mode = Evaluate(page, slot, _options);
        string skillName = SkillName(page, slot);
        Title(root, $"{SlotKey(slot)} 특성 · {skillName}", 0f, 204f, width);

        if (mode == Mode.None)
        {
            Panel(root, "NonePanel", 0f, CardsTop, width, 120f, PanelFill, GoldDark);
            Label(root, "이 칸에는 고를 특성이 없다.", 0f, CardsTop, width, 120f, 20, Muted, TextAnchor.MiddleCenter, FontStyle.Normal);
        }
        else if (mode == Mode.Locked)
        {
            BuildLocked(root, page, slot, width);
        }
        else
        {
            BuildCards(root, page, mode, width);
        }

        string note = page.Editable
            ? "한 칸에는 특성 하나만 고른다. 고르면 뼈를 쓰고, 고른 칸은 언제든 무료로 바꿀 수 있다."
            : "조종 중인 영웅만 특성을 고를 수 있다. (Tab으로 조종을 바꾼 뒤 열면 이 영웅도 고를 수 있다.)";
        Label(root, note, 0f, 532f, width, 70f, 17, Muted, TextAnchor.UpperLeft, FontStyle.Normal);

        // 버튼 대신 아래 안내 한 줄: 몇 번째 장인지와 넘기는·닫는 방법
        Label(root, $"{_index + 1} / {_members.Count}   ·   빈 곳 클릭 / ← → : 책장 넘기기   ·   Esc / Tab : 닫기", 0f, 680f, width, 28f, 15, Muted, TextAnchor.MiddleCenter, FontStyle.Normal);
    }

    private void BuildSlot(RectTransform root, UI_PageData page, SkillSlot slot, float x, float y, float size)
    {
        Mode mode = Evaluate(page, slot, _scratch);
        bool selected = slot == _selected;
        bool locked = mode == Mode.Locked;
        bool canAct = page.Editable && IsActionable(page, slot, mode, _scratch);

        Color fill = locked ? new Color(0.09f, 0.06f, 0.05f, 0.95f) : DarkFill;
        Image image = Panel(root, "Slot_" + slot, x, y, size, size, fill, selected ? Accent : GoldDark);
        image.raycastTarget = true;
        Outline outline = image.GetComponent<Outline>();
        outline.effectDistance = selected ? new Vector2(3f, 3f) : new Vector2(2f, 2f);
        if (canAct && !selected)
        {
            _glows.Add(outline);
        }

        Label(root, SkillName(page, slot), x + 4f, y + 4f, size - 8f, size - 8f, 17, locked ? new Color(0.55f, 0.5f, 0.45f, 1f) : Cream, TextAnchor.MiddleCenter, FontStyle.Bold);
        Label(root, SlotKey(slot), x - 10f, y + size + 2f, size + 20f, 22f, 15, Muted, TextAnchor.MiddleCenter, FontStyle.Normal);
        if (mode == Mode.Done || mode == Mode.Swap)
        {
            // 특성을 산 칸: 초록 점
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

    private void BuildLocked(RectTransform root, UI_PageData page, SkillSlot slot, float width)
    {
        BoneWallet wallet = BoneWallet.Current;
        int cost = wallet != null ? wallet.GetUnlockCost(slot) : 0;
        bool canUnlock = page.Editable && wallet != null && wallet.CanAfford(cost);
        Panel(root, "LockedPanel", 0f, CardsTop, width, 200f, PanelFill, GoldDark);
        Label(root, "잠겨 있다", 0f, CardsTop + 26f, width, 40f, 26, Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
        string price = wallet != null ? $"뼈 {cost}개로 해금" : "해금 조건을 채우면 열린다";
        Label(root, price, 0f, CardsTop + 72f, width, 34f, 20, canUnlock ? Ink : Muted, TextAnchor.MiddleCenter, FontStyle.Normal);
        if (page.Editable && wallet != null)
        {
            SmallButton(root, canUnlock ? "해금" : "뼈가 모자라다", width * 0.5f - 90f, CardsTop + 126f, 180f, 46f, canUnlock, () =>
            {
                if (wallet.TryUnlock(slot))
                {
                    BuildPages();   // 뼈 개수(왼쪽 페이지)도 바뀌므로 양쪽을 다시 만든다
                }
            });
        }
    }

    private void BuildCards(RectTransform root, UI_PageData page, Mode mode, float width)
    {
        const float gap = 18f;
        const float cardH = 250f;
        // 카드 3장이 페이지 폭을 꽉 채운다. 카드가 3장보다 적으면 같은 크기로 가운데에 놓는다
        float cardW = (width - gap * (CardCount - 1)) / CardCount;
        int count = Mathf.Min(CardCount, _options.Count);
        float startX = (width - (count * cardW + (count - 1) * gap)) * 0.5f;
        for (int i = 0; i < count; i++)
        {
            BuildCard(root, page, mode, _options[i], i, startX + i * (cardW + gap), CardsTop, cardW, cardH);
        }
    }

    private void BuildCard(RectTransform root, UI_PageData page, Mode mode, TraitData trait, int index, float x, float y, float w, float h)
    {
        TraitBook book = page.Book;
        bool isSwap = mode == Mode.Swap;
        bool active = book.IsActive(trait);
        bool learned = book.IsLearned(trait);
        bool canClick = page.Editable && (isSwap ? !active : book.CanLearn(trait));

        Color border = active || (learned && !isSwap) ? Good : canClick ? Accent : GoldDark;
        Image card = Panel(root, "Card_" + index, x, y, w, h, CardFill, border);
        card.raycastTarget = true;
        if (canClick)
        {
            _glows.Add(card.GetComponent<Outline>());
        }

        Label(root, ((char)('A' + index)).ToString(), x + 10f, y + 6f, 30f, 26f, 18, Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
        Label(root, trait.DisplayName, x + 8f, y + 34f, w - 16f, 52f, 23, Cream, TextAnchor.MiddleCenter, FontStyle.Bold);
        Label(root, trait.Description, x + 12f, y + 90f, w - 24f, 96f, 16, new Color(0.82f, 0.74f, 0.6f, 1f), TextAnchor.UpperCenter, FontStyle.Normal);

        string status = StatusText(book, trait, page, isSwap, active, learned, canClick, out Color statusColor);
        Label(root, status, x + 6f, y + h - 56f, w - 12f, 26f, 16, statusColor, TextAnchor.MiddleCenter, FontStyle.Bold);
        if (isSwap)
        {
            Label(root, "무료", x + 6f, y + h - 30f, w - 12f, 24f, 17, Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
        }
        else if (!learned && page.Editable)
        {
            // 보기 전용 장(조종하지 않는 영웅)은 살 수 없으니 가격을 띄우지 않는다
            int price = book.PriceOf(trait);
            bool bones = BoneWallet.Current != null;
            Label(root, price.ToString(), x + w * 0.5f - 40f, y + h - 30f, 52f, 24f, 18, Accent, TextAnchor.MiddleRight, FontStyle.Bold);
            if (bones)
            {
                Image bone = UIKit.CreateBoneIcon(root, 20f);
                Anchor(bone.rectTransform, x + w * 0.5f + 16f, y + h - 28f, 20f, 20f);
            }
            else
            {
                Label(root, "P", x + w * 0.5f + 14f, y + h - 30f, 22f, 24f, 17, Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            }
        }

        UI_ClickTarget click = card.gameObject.AddComponent<UI_ClickTarget>();
        click.Interactable = canClick;
        click.Clicked += () =>
        {
            bool ok = isSwap ? book.TrySelect(trait) : book.TryLearn(trait);
            if (ok)
            {
                BuildPages();   // 뼈 개수(왼쪽 페이지)도 바뀌므로 양쪽을 다시 만든다
            }
        };
        _items.Add(new UI_ClickItem { Click = click, Image = card, BaseColor = CardFill, HoverColor = canClick ? CardHover : CardFill });
    }

    private static string StatusText(TraitBook book, TraitData trait, UI_PageData page, bool isSwap, bool active, bool learned, bool canClick, out Color color)
    {
        if (isSwap)
        {
            color = active ? Good : Accent;
            return active ? "적용 중" : page.Editable ? "눌러서 교체" : "배움";
        }

        if (learned)
        {
            color = Good;
            return "배움";
        }

        if (canClick)
        {
            color = Accent;
            return "눌러서 배우기";
        }

        color = Bad;
        if (!page.Editable)
        {
            return "아직 못 배웠다";
        }

        ILeveling leveling = page.Member.Leveling;
        int price = book.PriceOf(trait);
        string currency = BoneWallet.Current != null ? "뼈" : "포인트";
        return leveling != null && leveling.TraitPoints < price ? $"{currency} 부족" : "배울 수 없음";
    }

    // ---------------------------------------------------------------- 칸 상태 (UI_TraitBar와 같은 규칙)

    private Mode Evaluate(UI_PageData page, SkillSlot slot, List<TraitData> options)
    {
        options.Clear();
        if (page.Book == null)
        {
            return Mode.None;
        }

        var all = new List<TraitData>();
        foreach (TraitData trait in page.Book.Traits)
        {
            if (trait != null && trait.Slot == slot)
            {
                all.Add(trait);
            }
        }

        if (all.Count == 0)
        {
            return Mode.None;
        }

        if (page.Skills != null && !page.Skills.IsUnlocked(slot))
        {
            return Mode.Locked;
        }

        // 한 단계(Tier)씩 ChoiceIndex 순서로 덧붙인다: 카드 순서를 데이터 순서와 상관없이 일정하게 둔다
        foreach (TraitTier tier in TierOrder)
        {
            int start = options.Count;
            foreach (TraitData trait in all)
            {
                if (trait.Tier == tier)
                {
                    options.Add(trait);
                }
            }

            options.Sort(start, options.Count - start, Comparer<TraitData>.Create((a, b) => a.ChoiceIndex.CompareTo(b.ChoiceIndex)));
        }

        if (!page.Book.IsOwned(slot))
        {
            return Mode.Buy;
        }

        return options.Count > 1 ? Mode.Swap : Mode.Done;
    }

    // 지금 눌러서 뭔가 할 수 있는 칸인가 (살 수 있거나, 교체할 수 있거나, 뼈로 해금할 수 있음): 반짝임 표시에 쓴다
    private bool IsActionable(UI_PageData page, SkillSlot slot, Mode mode, List<TraitData> options)
    {
        switch (mode)
        {
            case Mode.Locked:
                BoneWallet wallet = BoneWallet.Current;
                return wallet != null && wallet.CanAfford(wallet.GetUnlockCost(slot));
            case Mode.Buy:
                foreach (TraitData trait in options)
                {
                    if (page.Book.CanLearn(trait))
                    {
                        return true;
                    }
                }

                return false;
            default:
                return false;
        }
    }

    // 열 때 처음 보여 줄 칸: 지금 살 수 있는 칸이 있으면 그 칸, 없으면 Q
    private SkillSlot DefaultSlot(UI_PageData page)
    {
        foreach (SkillSlot slot in SlotOrder)
        {
            Mode mode = Evaluate(page, slot, _scratch);
            if (page.Editable && IsActionable(page, slot, mode, _scratch))
            {
                return slot;
            }
        }

        return SkillSlot.Q;
    }

    private static string SkillName(UI_PageData page, SkillSlot slot)
    {
        if (page.Stats == null)
        {
            return slot.ToString();
        }

        if (slot == SkillSlot.Passive)
        {
            return page.Stats.Passive != null ? page.Stats.Passive.DisplayName : "패시브";
        }

        SkillData skill = page.Stats.GetSkill(slot);
        return skill != null ? skill.DisplayName : slot.ToString();
    }

    private static string SlotKey(SkillSlot slot)
    {
        return slot switch
        {
            SkillSlot.Basic => "LMB",
            SkillSlot.Heavy => "RMB",
            SkillSlot.Dodge => "Space",
            SkillSlot.Passive => "패시브",
            _ => slot.ToString(),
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
            ClassType.Berserker => "Berserker · 근접",
            ClassType.Crossbow => "Crossbow · 원거리",
            ClassType.Mage => "Mage · 마법",
            _ => string.Empty,
        };
    }

    private static Color ClassColor(ClassType classType)
    {
        return classType switch
        {
            ClassType.Berserker => new Color(0.75f, 0.22f, 0.17f, 1f),
            ClassType.Crossbow => new Color(0.18f, 0.56f, 0.48f, 1f),
            ClassType.Mage => new Color(0.48f, 0.32f, 0.80f, 1f),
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

        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * GlowSpeed);
        foreach (Outline glow in _glows)
        {
            if (glow != null)
            {
                glow.effectColor = new Color(Accent.r, Accent.g, Accent.b, Mathf.Lerp(0.35f, 1f, pulse));
            }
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

    private static Image Panel(Transform parent, string objectName, float x, float y, float w, float h, Color fill, Color? border)
    {
        Image image = UIKit.CreateImage(objectName, parent, null, fill);
        Anchor(image.rectTransform, x, y, w, h);
        if (border.HasValue)
        {
            Outline outline = image.gameObject.AddComponent<Outline>();
            outline.effectColor = border.Value;
            outline.effectDistance = new Vector2(2f, 2f);
        }

        return image;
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

    // 붉은 띠 제목: 위아래 금색 줄
    private static void Title(Transform parent, string content, float x, float y, float w)
    {
        Panel(parent, "TitleBand", x, y, w, 34f, BandFill, null);
        Panel(parent, "TitleTop", x, y, w, 2f, Gold, null);
        Panel(parent, "TitleBottom", x, y + 32f, w, 2f, Gold, null);
        Label(parent, content, x, y, w, 34f, 20, Cream, TextAnchor.MiddleCenter, FontStyle.Bold);
    }

    private void SmallButton(Transform parent, string label, float x, float y, float w, float h, bool enabled, UnityEngine.Events.UnityAction onClick)
    {
        Color fill = enabled ? new Color(0.30f, 0.18f, 0.10f, 0.98f) : new Color(0.18f, 0.13f, 0.10f, 0.85f);
        Image image = Panel(parent, "Button_" + label, x, y, w, h, fill, enabled ? Gold : GoldDark);
        image.raycastTarget = true;
        Label(parent, label, x, y, w, h, 22, enabled ? Cream : new Color(0.5f, 0.44f, 0.38f, 1f), TextAnchor.MiddleCenter, FontStyle.Bold);
        UI_ClickTarget click = image.gameObject.AddComponent<UI_ClickTarget>();
        click.Interactable = enabled;
        click.Clicked += () => onClick();
        _items.Add(new UI_ClickItem { Click = click, Image = image, BaseColor = fill, HoverColor = new Color(0.42f, 0.26f, 0.13f, 1f) });
    }
}
