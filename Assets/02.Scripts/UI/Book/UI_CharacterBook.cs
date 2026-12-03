using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 캐릭터 창(책): Tab으로 연다. 펼침면 하나가 파티 영웅 한 명이다.
/// - 왼쪽 페이지(BookLeftPage): 이름·직업, 전신, 체력·레벨, 패시브, 능력치.
/// - 오른쪽 페이지(BookRightPage): 전투 스킬 정보와 적용 중인 특성.
/// - ←/→ 또는 페이지 빈 곳을 클릭해 넘기고 Esc 또는 Tab으로 닫는다.
/// 이 클래스는 열기·닫기, 영웅 목록, 책장 넘기기만 맡고 페이지 그리기는 두 페이지 클래스에 맡긴다.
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
    private const float OpenStartScale = 0.94f;   // 열 때 책이 이 크기에서 커지며 나타난다
    private const float PageWidth = 624f;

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

    private readonly List<PartyMember> _members = new();
    private BookLeftPage _left;
    private BookRightPage _right;

    private bool _open;
    private int _index;
    private SkillSlot _selected = SkillSlot.Q;
    private float _alpha;
    private GameObject _body;
    private bool _openRequested;
    [SerializeField] private GameObject _berserkerPreviewModel;
    [SerializeField] private GameObject _roguePreviewModel;
    [SerializeField] private GameObject _magePreviewModel;
    internal bool IsOpen => _open;
    internal static bool IsVisible => FindFirstObjectByType<UI_CharacterBook>() is UI_CharacterBook book && book.IsOpen;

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

        var widgets = new BookWidgets(_theme, _stoneFrame, _metalFrame);
        _left = new BookLeftPage(widgets);
        _right = new BookRightPage(widgets, SelectSlot);
    }

    private void OnDisable()
    {
        Close();
    }

    private void Start()
    {
        _left.CapturePreview(ClassType.Berserker, _berserkerPreviewModel, this);
        _left.CapturePreview(ClassType.Crossbow, _roguePreviewModel, this);
        _left.CapturePreview(ClassType.Mage, _magePreviewModel, this);
    }

    private void OnDestroy()
    {
        _left?.DestroyPreviews();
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
        _right.AnimateHover();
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
    internal static string Summary(ClassType classType, SkillSlot slot) => BookText.Summary(classType, slot);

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
        _selected = BookRightPage.DefaultSlot(GetPage(_index));
        if (_openSlot.HasValue && System.Array.IndexOf(BookRightPage.SlotOrder, _openSlot.Value) >= 0)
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

    private BookPageData GetPage(int index)
    {
        PartyMember member = _members[index];
        var page = new BookPageData { Member = member };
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
            _selected = BookRightPage.DefaultSlot(GetPage(_index));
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

    private void BuildPages()
    {
        BookPageData page = GetPage(_index);
        _left.Build(_leftContent, page, PageWidth);
        _right.Build(_rightContent, page, _selected, PageWidth);
        UpdateNavigation();
    }

    // 오른쪽 페이지에서 스킬 칸을 누르면 그 칸으로 오른쪽만 다시 그린다
    private void SelectSlot(SkillSlot slot)
    {
        _selected = slot;
        _right.Build(_rightContent, GetPage(_index), _selected, PageWidth);
    }
}
