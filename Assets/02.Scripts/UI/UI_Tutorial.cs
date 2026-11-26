using System;
using System.Collections.Generic;
using BoneBreaker;
using BoneBreaker.Enemy;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 상황 안내 (11/26 개편). 처음에 조작을 한꺼번에 설명하지 않고, 그 조작이 필요해지는 순간에 짧은 안내 카드를 하나씩 띄운다.
/// - 직업을 골라 던전에 들어오면 그 직업의 이동·목표 → 적이 보이면 평타·강공격 → 처음 맞으면 회피 → 여러 번 맞히면 패시브 순으로 이어진다.
/// - Q·E·R은 열리는 순간 그 스킬 설명을 띄운다. 뼈가 처음 모이면 스킬을 사는 법을 알려 준다.
/// - 감옥 앞에 서면 구출, 동료가 합류하면 동료 칸 → 싸울 때 숫자 키 지시 → 핑, 동료가 붙잡히거나 쓰러지면 그때 알려 준다.
/// 안내가 떠 있는 동안 게임을 멈추고(TimeControl), 좌클릭으로 넘긴다. 같은 때 뜰 안내가 더 있으면 멈춘 채로 바로 이어 보여 준다.
/// 넘긴 좌클릭이 공격으로 이어지지 않게, 버튼을 뗀 뒤에 시간을 되돌린다.
/// 한 번 본 안내는 PlayerPrefs에 기록해 다시 뜨지 않는다. 직업마다 다른 안내는 Id가 달라 직업을 처음 고를 때마다 나온다.
/// 안내 내용·순서·조건은 TutorialData(06.ScriptableObjects/UI/TutorialData)에서 읽는다. 카드 모양은 UI_TutorialCard가 그린다.
/// HUD_Canvas 안에 붙인다 (대상 HUD를 같은 캔버스에서 찾는다).
/// </summary>
public class UI_Tutorial : MonoBehaviour
{
    // ---- 연출 파라미터 (게임플레이 수치 아님)
    private const float PollInterval = 0.2f;
    // 카메라가 한 프레임에 이보다 덜 움직이면 자리를 잡았다고 본다 (m). 그래도 이 시간이 지나면 시작한다 (초)
    private const float CameraSettleDistance = 0.005f;
    private const float MaxCameraWaitSeconds = 4f;
    private const float PoolSearchInterval = 1f;
    private const float PlayerFallbackHeight = 2f;
    // 길잡이 빛 옆에 카드를 붙일 때 빛 둘레로 비워 두는 화면 반지름 (픽셀)
    private const float GuideScreenRadius = 18f;
    private static readonly SkillSlot[] PurchasableSlots = { SkillSlot.Q, SkillSlot.E, SkillSlot.R };

    [Tooltip("안내 목록과 표시 시간 (06.ScriptableObjects/UI/TutorialData)")]
    [SerializeField] private TutorialData _data;
    [Tooltip("비우면 공통 UI 폰트(UIKit.Font)")]
    [SerializeField] private Font _font;

    private Canvas _rootCanvas;
    private UI_TutorialCard _card;

    // 안내 차례
    private readonly List<TutorialData.Hint> _queue = new List<TutorialData.Hint>();
    private readonly HashSet<TutorialData.Hint> _fired = new HashSet<TutorialData.Hint>();
    private TutorialData.Hint _current;
    private float _shownAt;
    private float _nextShowTime;
    // 안내를 닫았고, 좌클릭을 떼면 멈춘 시간을 되돌린다
    private bool _releasePending;

    // 판 상태
    private bool _runStarted;
    private float _startTime;
    private Vector3 _lastCameraPosition;
    private bool _hasCameraSample;
    private float _nextPollTime;
    private int _hits;
    private EnemyPool _pool;
    private float _nextPoolSearchTime;

    // 조종 중인 캐릭터 (바뀌면 다시 묶는다)
    private GameObject _player;
    private ClassType _playerClass;
    private IHealth _health;
    private ICombatEvents _combat;
    private ISkillBook _skillBook;
    private PlayerInteraction _interaction;
    private readonly bool[] _unlocked = new bool[PurchasableSlots.Length];

    // 대상 HUD (안내를 처음 띄울 때 찾는다)
    private bool _targetsFound;
    private RectTransform _healthRect;
    private RectTransform _partyRect;
    private RectTransform _miniMapRect;
    private readonly Dictionary<SkillSlot, UI_SkillSlot> _slots = new Dictionary<SkillSlot, UI_SkillSlot>();
    private RectTransform _boneRect;
    private RectTransform _expRect;

    private void Start()
    {
        if (_data == null || _data.Hints.Count == 0)
        {
            Debug.LogError($"[UI_Tutorial] {name}: TutorialData가 비어 있어 안내를 띄우지 않습니다.", this);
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

        _startTime = Time.unscaledTime + _data.StartDelay;
    }

    private void OnEnable()
    {
        GameEvents.CompanionJoined += OnCompanionJoined;
        GameEvents.CompanionDowned += OnCompanionDowned;
        GameEvents.GimmickStarted += OnGimmickStarted;
        Wayfinder.GuideStarted += OnWayfinderGuide;
    }

    private void OnDisable()
    {
        GameEvents.CompanionJoined -= OnCompanionJoined;
        GameEvents.CompanionDowned -= OnCompanionDowned;
        GameEvents.GimmickStarted -= OnGimmickStarted;
        Wayfinder.GuideStarted -= OnWayfinderGuide;
        BindPlayer(null);
        if (_current != null)
        {
            Wayfinder.Current?.EndNarration();
        }

        if (_current != null || _releasePending)
        {
            TimeControl.Release(this);
            _releasePending = false;
        }
    }

    private void OnDestroy()
    {
        _card?.Destroy();
    }

    private void Update()
    {
        if (Time.unscaledTime >= _nextPollTime)
        {
            _nextPollTime = Time.unscaledTime + PollInterval;
            Poll();
        }

        if (_current != null)
        {
            TickCurrent();
        }
        else if (_runStarted && Time.unscaledTime >= _nextShowTime && !_releasePending && !TimeControl.IsPaused && !PlayerDown)
        {
            ShowNext();
        }
    }

    // 쓰러지면 (게임 오버 화면 뒤에서 안내가 흘러가지 않게) 떠 있는 안내를 닫고 새 안내를 띄우지 않는다
    private bool PlayerDown => _health != null && _health.Current <= 0f;

    // ---- 조건 살피기 (PollInterval마다)

    private void Poll()
    {
        BindPlayer(Party.HasPlayer ? Party.Player.Object : null);
        if (_player == null)
        {
            return;
        }

        if (!_runStarted)
        {
            if (Time.unscaledTime >= _startTime && (CameraSettled() || Time.unscaledTime >= _startTime + MaxCameraWaitSeconds))
            {
                _runStarted = true;
                Fire(TutorialTrigger.RunStart);
            }

            return;
        }

        if (InCombat())
        {
            Fire(TutorialTrigger.CombatStart);
        }

        PollSkills();
        PollInteraction();

        if (FindGrabbedCompanion())
        {
            Fire(TutorialTrigger.CompanionGrabbed);
        }
    }

    // 시작할 때 카메라가 멀리서 플레이어 쪽으로 따라온다. 다 따라온 뒤에 첫 안내를 띄운다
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

    private void PollSkills()
    {
        // 스킬이 열림: 열린 칸을 직전과 비교한다 (뼈로 사는 판과 레벨로 열리는 시험 씬 모두 ISkillBook으로 본다)
        if (_skillBook != null)
        {
            for (int i = 0; i < PurchasableSlots.Length; i++)
            {
                bool unlocked = _skillBook.IsUnlocked(PurchasableSlots[i]);
                if (unlocked && !_unlocked[i])
                {
                    Fire(TutorialTrigger.SkillUnlocked, PurchasableSlots[i]);
                }

                _unlocked[i] = unlocked;
            }
        }

        BoneWallet wallet = BoneWallet.Current;
        if (wallet == null)
        {
            return;
        }

        // 처음 뼈를 주움: 뼈로 스킬을 연다는 것을 초반에 알린다
        if (wallet.TotalCollected > 0)
        {
            Fire(TutorialTrigger.BonesCollected);
        }

        // 잠긴 스킬을 살 뼈가 모임

        foreach (SkillSlot slot in PurchasableSlots)
        {
            if (!wallet.IsUnlocked(slot) && wallet.CanAfford(wallet.GetUnlockCost(slot)))
            {
                Fire(TutorialTrigger.SkillAffordable);
                return;
            }
        }
    }

    private void PollInteraction()
    {
        TutorialTrigger? trigger = InteractionTrigger();
        if (trigger.HasValue)
        {
            Fire(trigger.Value);
        }
    }

    private TutorialTrigger? InteractionTrigger()
    {
        IInteractable target = _interaction != null ? _interaction.CurrentTarget : null;
        return target switch
        {
            Jail => TutorialTrigger.JailInRange,
            GimmickWall => TutorialTrigger.WallInRange,
            HealingAltar => TutorialTrigger.AltarInRange,
            EscapeLever => TutorialTrigger.LeverInRange,
            _ => null,
        };
    }

    // 동료 목록은 Party를 직접 돈다
    private static bool FindGrabbedCompanion()
    {
        IReadOnlyList<PartyMember> members = Party.Members;
        for (int i = 0; i < members.Count; i++)
        {
            PartyMember member = members[i];
            if (!member.IsPlayer && member.Status != null && member.Status.Has(StatusType.Grabbed))
            {
                return true;
            }
        }

        return false;
    }

    // 조종 중인 캐릭터 근처에 살아 있는 적이 있는지. 활성 적 목록(EnemyPool.Active)을 직접 돈다 (물리 쿼리 없음)
    private bool InCombat()
    {
        if (_player == null)
        {
            return false;
        }

        if (_pool == null)
        {
            if (Time.unscaledTime < _nextPoolSearchTime)
            {
                return false;
            }

            _nextPoolSearchTime = Time.unscaledTime + PoolSearchInterval;
            _pool = FindFirstObjectByType<EnemyPool>();
            if (_pool == null)
            {
                return false;
            }
        }

        Vector3 position = _player.transform.position;
        float radius = _data.CombatRadius;
        IReadOnlyList<EnemyController> enemies = _pool.Active;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyController enemy = enemies[i];
            if (enemy != null && enemy.Health != null && enemy.Health.IsAlive
                && (enemy.transform.position - position).sqrMagnitude <= radius * radius)
            {
                return true;
            }
        }

        return false;
    }

    // ---- 조종 중인 캐릭터 묶기

    private void BindPlayer(GameObject player)
    {
        if (player == _player)
        {
            return;
        }

        if (_health != null)
        {
            _health.Damaged -= OnPlayerDamaged;
        }

        if (_combat != null)
        {
            _combat.HitLanded -= OnHitLanded;
        }

        _player = player;
        _health = null;
        _combat = null;
        _skillBook = null;
        _interaction = null;
        if (player == null)
        {
            return;
        }

        PartyMember member = Party.Player;
        _playerClass = member.Class;
        _health = member.Health;
        player.TryGetComponent(out _combat);
        player.TryGetComponent(out _skillBook);
        player.TryGetComponent(out _interaction);
        if (_health != null)
        {
            _health.Damaged += OnPlayerDamaged;
        }

        if (_combat != null)
        {
            _combat.HitLanded += OnHitLanded;
        }

        // 이미 열려 있던 칸은 '새로 열림'으로 치지 않는다
        for (int i = 0; i < PurchasableSlots.Length; i++)
        {
            _unlocked[i] = _skillBook == null || _skillBook.IsUnlocked(PurchasableSlots[i]);
        }
    }

    private void OnPlayerDamaged(DamageInfo info, DamageResult result)
    {
        if (_runStarted)
        {
            Fire(TutorialTrigger.PlayerHurt);
        }
    }

    private void OnHitLanded(HitReport report)
    {
        _hits++;
        if (_runStarted)
        {
            Fire(TutorialTrigger.HitsLanded);
        }
    }

    private void OnCompanionJoined(ClassType classType) => Fire(TutorialTrigger.CompanionJoined);

    private void OnCompanionDowned(ClassType classType) => Fire(TutorialTrigger.CompanionDowned);

    private void OnWayfinderGuide() => Fire(TutorialTrigger.WayfinderGuide);

    private void OnGimmickStarted(GimmickKind kind)
    {
        if (kind == GimmickKind.EscapeHold)
        {
            Fire(TutorialTrigger.EscapeHoldStarted);
        }
    }

    // ---- 안내 차례

    private void Fire(TutorialTrigger trigger, SkillSlot slot = SkillSlot.None, string afterId = null)
    {
        if (_data == null || _player == null)
        {
            return;
        }

        IReadOnlyList<TutorialData.Hint> hints = _data.Hints;
        for (int i = 0; i < hints.Count; i++)
        {
            TutorialData.Hint hint = hints[i];
            if (hint.Trigger != trigger || _fired.Contains(hint) || !ClassMatches(hint.Class) || Seen(hint))
            {
                continue;
            }

            bool matches = trigger switch
            {
                TutorialTrigger.SkillUnlocked => hint.Slot == slot,
                TutorialTrigger.HitsLanded => _hits >= hint.Count,
                TutorialTrigger.After => hint.After == afterId,
                _ => true,
            };
            if (!matches)
            {
                continue;
            }

            _fired.Add(hint);
            if (hint.Urgent)
            {
                _queue.Insert(0, hint);
                if (_current != null && !_current.Urgent)
                {
                    // 떠 있던 안내는 급한 안내 뒤로 미룬다 (끝까지 못 봤으니 다시 보여 준다)
                    _queue.Insert(1, _current);
                    _card.Close();
                    _current = null;
                    _nextShowTime = Time.unscaledTime;
                }
            }
            else
            {
                _queue.Add(hint);
            }
        }
    }

    private bool ClassMatches(TutorialClass filter)
    {
        return filter switch
        {
            TutorialClass.Berserker => _playerClass == ClassType.Berserker,
            TutorialClass.Crossbow => _playerClass == ClassType.Crossbow,
            TutorialClass.Mage => _playerClass == ClassType.Mage,
            _ => true,
        };
    }

    private bool Seen(TutorialData.Hint hint) => PlayerPrefs.GetInt(_data.SeenKeyPrefix + hint.Id, 0) == 1;

    private void ShowNext()
    {
        bool inCombat = false;
        bool combatChecked = false;
        for (int i = 0; i < _queue.Count; i++)
        {
            TutorialData.Hint hint = _queue[i];

            // 그새 상황이 지나갔으면 버린다 (감옥 앞을 떠남, 동료가 이미 풀려남)
            if (!StillRelevant(hint))
            {
                _queue.RemoveAt(i);
                i--;
                continue;
            }

            if (hint.OnlyInCombat)
            {
                if (!combatChecked)
                {
                    inCombat = InCombat();
                    combatChecked = true;
                }

                if (!inCombat)
                {
                    continue;
                }
            }

            _queue.RemoveAt(i);
            Show(hint);
            return;
        }
    }

    private bool StillRelevant(TutorialData.Hint hint)
    {
        switch (hint.Trigger)
        {
            case TutorialTrigger.JailInRange:
            case TutorialTrigger.WallInRange:
            case TutorialTrigger.AltarInRange:
            case TutorialTrigger.LeverInRange:
                return InteractionTrigger() == hint.Trigger;
            case TutorialTrigger.CompanionGrabbed:
                return FindGrabbedCompanion();
            default:
                return true;
        }
    }

    private void Show(TutorialData.Hint hint)
    {
        if (_card == null)
        {
            UIKit.Use(_data.Theme);
            _card = new UI_TutorialCard(_rootCanvas, _font, _data.Theme);
        }

        if (!_targetsFound)
        {
            FindTargets();
        }

        _current = hint;
        _shownAt = Time.unscaledTime;
        _releasePending = false;
        TimeControl.Set(this, 0f);

        PlayerPrefs.SetInt(_data.SeenKeyPrefix + hint.Id, 1);
        PlayerPrefs.Save();

        // 길잡이가 있으면 그 빛이 플레이어 곁에 나타나 안내를 말한다 (카드는 빛 옆에 뜬다)
        Wayfinder guide = Wayfinder.Current;
        Color? speaker = null;
        if (guide != null)
        {
            guide.BeginNarration();
            speaker = guide.GuideColor;
        }

        _card.Show(Tag(hint.Trigger), Format(hint.Title), Format(hint.Body), hint.Keys, speaker);
    }

    private void TickCurrent()
    {
        TutorialData.Hint hint = _current;
        bool atGuide = hint.Target == TutorialTarget.None || hint.Target == TutorialTarget.Guide;
        bool hasTarget = atGuide ? TryGetGuideRect(out Rect target) : TryGetTargetRect(hint.Target, out target);
        _card.Tick(hasTarget, target, hint.Placement, !atGuide);

        if (_player == null || PlayerDown)
        {
            _card.Close();
            Finish();
            return;
        }

        // 좌클릭으로 넘긴다. 뜬 직후의 클릭(공격하던 클릭)으로 바로 넘어가지 않게 잠깐 입력을 받지 않는다
        Mouse mouse = Mouse.current;
        if (Time.unscaledTime - _shownAt >= _data.InputLockSeconds && mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            _card.Complete();
            Finish();

            // 같은 때 뜰 안내가 더 있으면 멈춘 채로 바로 잇는다
            if (!PlayerDown)
            {
                ShowNext();
            }
        }
    }

    private void Finish()
    {
        Wayfinder.Current?.EndNarration();
        string id = _current.Id;
        _current = null;
        _nextShowTime = Time.unscaledTime + _data.GapSeconds;
        _releasePending = true;
        Fire(TutorialTrigger.After, afterId: id);
    }

    // 넘긴 좌클릭이 공격으로 이어지지 않게, 버튼을 뗀 뒤에 시간을 되돌린다
    private void ReleasePause()
    {
        if (!_releasePending || _current != null)
        {
            return;
        }

        Mouse mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.isPressed || PlayerDown)
        {
            _releasePending = false;
            TimeControl.Release(this);
        }
    }

    private void LateUpdate()
    {
        ReleasePause();

        // 닫힌 뒤에도 사라지는 연출은 마저 그린다
        if (_current == null && _card != null && !_card.IsClosed)
        {
            _card.Tick(false, default, TutorialPlacement.Auto, false);
        }
    }

    /// <summary>본 안내 기록을 지운다. 다음 판부터 다시 나온다 (DebugCheats Shift+F5도 부른다, 11/26 송재현).</summary>
    [ContextMenu("안내 본 기록 지우기 (다음 플레이에 다시 나옴)")]
    public void ResetSeen()
    {
        if (_data == null)
        {
            return;
        }

        foreach (TutorialData.Hint hint in _data.Hints)
        {
            PlayerPrefs.DeleteKey(_data.SeenKeyPrefix + hint.Id);
        }

        PlayerPrefs.Save();
    }

    // ---- 문구

    private static string Tag(TutorialTrigger trigger)
    {
        return trigger switch
        {
            TutorialTrigger.SkillUnlocked => "새 스킬",
            TutorialTrigger.SkillAffordable or TutorialTrigger.BonesCollected => "성장",
            TutorialTrigger.JailInRange or TutorialTrigger.CompanionJoined or TutorialTrigger.CompanionGrabbed
                or TutorialTrigger.CompanionDowned => "동료",
            _ => "안내",
        };
    }

    // {Q} 같은 칸 이름을 지금 직업의 스킬 이름(강조색)으로 바꾼다
    private string Format(string text)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOf('{') < 0)
        {
            return text;
        }

        string color = ColorUtility.ToHtmlStringRGB(UIKit.Theme.Accent);
        foreach (KeyValuePair<SkillSlot, UI_SkillSlot> pair in _slots)
        {
            string token = "{" + pair.Key + "}";
            if (text.Contains(token))
            {
                string skillName = string.IsNullOrEmpty(pair.Value.SkillName) ? pair.Key.ToString() : pair.Value.SkillName;
                text = text.Replace(token, $"<color=#{color}>{skillName}</color>");
            }
        }

        return text;
    }

    // ---- 대상 찾기 (처음 안내를 띄울 때 한 번)

    private void FindTargets()
    {
        _targetsFound = true;
        _healthRect = RectOf(_rootCanvas.GetComponentInChildren<UI_PlayerHealth>(true));
        _partyRect = RectOf(_rootCanvas.GetComponentInChildren<UI_Party>(true));
        _miniMapRect = RectOf(_rootCanvas.GetComponentInChildren<MinimapView>(true));
        foreach (UI_SkillSlot slot in _rootCanvas.GetComponentsInChildren<UI_SkillSlot>(true))
        {
            _slots[slot.Slot] = slot;
        }

        // 부순 뼈·경험치 바는 HUD 프리팹 밖에서 스스로 만든 캔버스에 그린다
        BoneCounter bones = FindAnyObjectByType<BoneCounter>();
        _boneRect = bones != null ? bones.HudRect : null;
        ExpBarOverlay exp = FindAnyObjectByType<ExpBarOverlay>();
        _expRect = exp != null ? exp.transform as RectTransform : null;
    }

    private static RectTransform RectOf(Component component) => component != null ? component.transform as RectTransform : null;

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
                bounds.Add(_boneRect);
                break;
            case TutorialTarget.ExpBar:
                bounds.Add(_expRect);
                break;
            case TutorialTarget.MiniMap:
                bounds.Add(_miniMapRect);
                break;
            case TutorialTarget.Party:
                bounds.Add(_partyRect);
                break;
            case TutorialTarget.SkillQER:
                AddSlot(ref bounds, SkillSlot.Q);
                AddSlot(ref bounds, SkillSlot.E);
                AddSlot(ref bounds, SkillSlot.R);
                break;
            case TutorialTarget.SkillDodge:
                AddSlot(ref bounds, SkillSlot.Dodge);
                break;
            case TutorialTarget.SkillMouse:
                AddSlot(ref bounds, SkillSlot.Basic);
                AddSlot(ref bounds, SkillSlot.Heavy);
                break;
            case TutorialTarget.SkillQ:
                AddSlot(ref bounds, SkillSlot.Q);
                break;
            case TutorialTarget.SkillE:
                AddSlot(ref bounds, SkillSlot.E);
                break;
            case TutorialTarget.SkillR:
                AddSlot(ref bounds, SkillSlot.R);
                break;
            case TutorialTarget.SkillPassive:
                AddSlot(ref bounds, SkillSlot.Passive);
                break;
        }

        if (!bounds.Valid || _card == null)
        {
            rect = default;
            return false;
        }

        rect = _card.ToOverlay(bounds.Min, bounds.Max);
        return true;
    }

    // 길잡이 빛 둘레의 작은 영역. 빛이 없거나 화면 뒤면 false (카드는 화면 오른쪽에 뜬다)
    private bool TryGetGuideRect(out Rect rect)
    {
        rect = default;
        Wayfinder guide = Wayfinder.Current;
        Camera camera = Camera.main;
        if (guide == null || camera == null || _card == null || !guide.TryGetGuidePosition(out Vector3 world))
        {
            return false;
        }

        Vector3 screen = camera.WorldToScreenPoint(world);
        if (screen.z <= 0f)
        {
            return false;
        }

        var bounds = new ScreenBounds();
        bounds.Add(new Vector2(screen.x - GuideScreenRadius, screen.y - GuideScreenRadius));
        bounds.Add(new Vector2(screen.x + GuideScreenRadius, screen.y + GuideScreenRadius));
        rect = _card.ToOverlay(bounds.Min, bounds.Max);
        return true;
    }

    private void AddSlot(ref ScreenBounds bounds, SkillSlot slot)
    {
        if (_slots.TryGetValue(slot, out UI_SkillSlot view) && view != null)
        {
            bounds.Add((RectTransform)view.transform);
        }
    }

    private void AddPlayer(ref ScreenBounds bounds)
    {
        Camera camera = Camera.main;
        if (_player == null || camera == null)
        {
            return;
        }

        Bounds world = _player.TryGetComponent(out Collider collider)
            ? collider.bounds
            : new Bounds(_player.transform.position + Vector3.up * PlayerFallbackHeight * 0.5f, new Vector3(1f, PlayerFallbackHeight, 1f));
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
        private static readonly Vector3[] Corners = new Vector3[4];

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

            rect.GetWorldCorners(Corners);
            foreach (Vector3 corner in Corners)
            {
                Add(RectTransformUtility.WorldToScreenPoint(null, corner));
            }
        }
    }
}
