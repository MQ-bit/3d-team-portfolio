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
/// 11/27 길잡이 안내 (송재현): 게임을 멈추지 않는다. 안내가 뜨면 길잡이 빛이 플레이어 곁에 나타나고, 그 옆 작은 말풍선으로 말한다.
/// 안내에 적힌 키(Keys)를 누르면 해낸 것으로 보고 닫는다. 키가 없는 안내는 읽을 시간이 지나면 저절로 사라진다. HUD 테두리 강조는 하지 않는다.
/// 다른 창(특성 팝업·캐릭터 책 등)이 게임을 멈춘 동안에는 새 안내를 띄우지 않고, 떠 있던 안내의 시간도 세지 않는다.
/// 11/28 (송재현): 안내는 판마다 항상 나온다 (예전엔 한 번 본 안내를 PlayerPrefs에 기록해 다음 판부터 건너뛰었다). 한 판 안에서는 안내마다 한 번만 뜬다.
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
    // 떠 있는 안내가 보인 시간 (다른 창이 게임을 멈춘 동안은 세지 않는다)
    private float _shownSeconds;
    private float _showLimit;
    private bool _actionDone;
    private readonly List<KeyBinding> _currentKeys = new List<KeyBinding>();
    private float _nextShowTime;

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
    private TraitBook _traitBook;
    private PlayerInteraction _interaction;
    private readonly bool[] _unlocked = new bool[PurchasableSlots.Length];

    // 안내의 키 글자 하나를 실제 입력으로 바꾼 것 (안내를 띄울 때 한 번 바꾼다)
    private struct KeyBinding
    {
        public Key Key;
        public bool Ctrl;
        public int MouseButton;   // -1: 키보드, 0: 좌클릭, 1: 우클릭
    }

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
            _current = null;
        }

        // 꺼진 동안은 LateUpdate가 사라지는 연출을 못 그리므로 바로 숨긴다
        _card?.HideNow();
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
        else if (_runStarted && Time.unscaledTime >= _nextShowTime && !TimeControl.IsPaused && !PlayerDown)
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
            // 11/30: 시작 카메라 연출이 끝나고 게임이 멈춰 있지 않을 때부터 시작 지연을 센다.
            // (카메라는 화면을 그릴 때만 연출 자리로 옮겨져 CameraSettled로는 연출 중인지 알 수 없다)
            if (DungeonIntroCamera.IsPlaying || TimeControl.IsPaused)
            {
                _startTime = Time.unscaledTime + _data.StartDelay;
                return;
            }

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
        // 스킬이 열림: 열린 칸을 직전과 비교한다 (레벨 해금, ISkillBook)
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

        // 11/26 뼈 재화 → 경험치로 되돌림: 처음 경험치를 얻으면 경험치 안내
        if (!Party.HasPlayer || !(Party.Player.Leveling is PlayerLeveling leveling))
        {
            return;
        }

        if (leveling.Exp > 0 || leveling.Level > 1)
        {
            Fire(TutorialTrigger.BonesCollected);
        }
    }

    // 11/27: 특성은 레벨업 증강 카드로 고른다. 카드 창이 게임을 멈춘 동안에는 안내가 뜨지 않으니, 처음 특성을 얻은 뒤(카드를 고른 뒤) 특성 안내를 띄운다
    private void OnTraitsChanged() => Fire(TutorialTrigger.SkillAffordable);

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

        if (_traitBook != null)
        {
            _traitBook.Changed -= OnTraitsChanged;
        }

        _player = player;
        _traitBook = null;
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
        if (player.TryGetComponent(out _traitBook))
        {
            _traitBook.Changed += OnTraitsChanged;
        }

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
            if (hint.Trigger != trigger || _fired.Contains(hint) || !ClassMatches(hint.Class))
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
                // 11/29: 보여 주지 못하고 버린 안내는 다음에 다시 그 상황이 되면 뜨게 한다
                // (다른 안내가 떠 있는 동안 첫 회복 제단을 지나치면 그 판에서 제단 안내가 다시 안 나오던 문제)
                _fired.Remove(hint);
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

        _current = hint;
        _shownSeconds = 0f;
        _actionDone = false;
        ParseKeys(hint.Keys);
        _showLimit = _currentKeys.Count > 0
            ? _data.ActionWaitSeconds
            : Mathf.Min(_data.MaxReadSeconds, _data.ReadSeconds + _data.ReadSecondsPerChar * ((hint.Title?.Length ?? 0) + (hint.Body?.Length ?? 0)));

        // 길잡이가 있으면 그 빛이 플레이어 곁에 나타나 안내를 말한다 (글 한 줄이 빛 옆에 뜬다. 제목·키 모양은 화면을 가려서 띄우지 않는다)
        Wayfinder.Current?.BeginNarration();
        _card.Show(BoldKeys(hint.Body));
        SoundManager.Play(SoundId.UI_HintShow);
    }

    // 안내에 적힌 키를 눌러 해냈을 때 (시간이 지나 저절로 사라질 때는 소리를 내지 않는다, 11/30)
    private void MarkActionDone()
    {
        if (_actionDone)
        {
            return;
        }

        _actionDone = true;
        SoundManager.Play(SoundId.UI_HintDone);
    }

    // 11/29 (송재현): 안내 문장 속 조작 키(WASD·Space·Shift·좌클릭·Q 등 한 글자 키)를 강조한다.
    // 말풍선 글은 원래 전부 굵게라 굵기만으로는 티가 안 나서, 색(밝은 호박색)을 바꾸고 조금 크게 한다 (연출 값)
    private static readonly System.Text.RegularExpressions.Regex KeyWords = new System.Text.RegularExpressions.Regex(
        @"(?<![A-Za-z])(WASD|Space|Shift|Ctrl|Tab|Esc|[A-Z]|[0-9])(?![A-Za-z])|좌클릭|우클릭");
    private const string KeyColor = "#FFC23D";
    private const int KeySize = 22;   // 말풍선 글자(UI_TutorialCard.TextSize 18)보다 조금 크게

    private static string BoldKeys(string body)
    {
        return string.IsNullOrEmpty(body)
            ? body
            : KeyWords.Replace(body, $"<size={KeySize}><color={KeyColor}><b>$0</b></color></size>");
    }

    private void TickCurrent()
    {
        TutorialData.Hint hint = _current;
        bool hasGuide = TryGetGuideRect(out Rect guide);
        _card.Tick(hasGuide, guide);

        if (_player == null || PlayerDown)
        {
            _card.Close();
            Finish();
            return;
        }

        // 지도 안내(M): 지도가 열리면 게임이 멈춰 키 입력을 세지 못하므로, 지도가 열린 것을 해낸 것으로 본다 (11/29)
        if (!_actionDone && MinimapView.IsFullMapOpen && WaitsForKey(Key.M))
        {
            MarkActionDone();
        }

        // 다른 창이 게임을 멈춘 동안은 시간도 입력도 세지 않는다
        if (TimeControl.IsPaused)
        {
            return;
        }

        _shownSeconds += Time.unscaledDeltaTime;
        if (!_actionDone && AnyKeyPressed())
        {
            MarkActionDone();
        }

        // 해냈으면(키를 눌렀으면) 조금 읽을 시간을 준 뒤 닫는다
        if (_actionDone && _shownSeconds >= _data.MinShowSeconds)
        {
            _card.Close();
            Finish();
            return;
        }

        // 시간이 다 됐거나, 그새 상황이 지나갔으면(감옥 앞을 떠남 등) 조용히 닫는다
        if (_shownSeconds >= _showLimit || (_shownSeconds >= _data.MinShowSeconds && !StillRelevant(hint)))
        {
            _card.Close();
            Finish();
        }
    }

    private void Finish()
    {
        Wayfinder.Current?.EndNarration();
        string id = _current.Id;
        _current = null;
        _nextShowTime = Time.unscaledTime + _data.GapSeconds;
        Fire(TutorialTrigger.After, afterId: id);
    }

    // ---- 키 입력 (안내에 적힌 키를 눌렀는지)

    // "W" "Space" "1" "Tab" "좌클릭" "Ctrl+Q" 같은 글자를 입력으로 바꾼다. 모르는 글자는 건너뛴다 (보여 주기만 한다)
    private void ParseKeys(string[] labels)
    {
        _currentKeys.Clear();
        if (labels == null)
        {
            return;
        }

        foreach (string label in labels)
        {
            if (string.IsNullOrEmpty(label))
            {
                continue;
            }

            if (label == "좌클릭" || label == "우클릭")
            {
                _currentKeys.Add(new KeyBinding { MouseButton = label == "좌클릭" ? 0 : 1 });
                continue;
            }

            string name = label;
            bool ctrl = name.StartsWith("Ctrl+", StringComparison.OrdinalIgnoreCase);
            if (ctrl)
            {
                name = name.Substring(5);
            }

            if (name.Length == 1 && char.IsDigit(name[0]))
            {
                name = "Digit" + name;
            }

            if (Enum.TryParse(name, true, out Key key) && key != Key.None)
            {
                _currentKeys.Add(new KeyBinding { Key = key, Ctrl = ctrl, MouseButton = -1 });
            }
        }
    }

    private bool WaitsForKey(Key key)
    {
        for (int i = 0; i < _currentKeys.Count; i++)
        {
            if (_currentKeys[i].MouseButton < 0 && _currentKeys[i].Key == key)
            {
                return true;
            }
        }

        return false;
    }

    // 누르고 있는 것도 친다 (이미 걷던 중이면 이동 안내는 해낸 것으로 본다)
    private bool AnyKeyPressed()
    {
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        for (int i = 0; i < _currentKeys.Count; i++)
        {
            KeyBinding binding = _currentKeys[i];
            if (binding.MouseButton >= 0)
            {
                if (mouse != null && (binding.MouseButton == 0 ? mouse.leftButton : mouse.rightButton).isPressed)
                {
                    return true;
                }

                continue;
            }

            if (keyboard != null && keyboard[binding.Key].isPressed && (!binding.Ctrl || keyboard.ctrlKey.isPressed))
            {
                return true;
            }
        }

        return false;
    }

    private void LateUpdate()
    {
        // 닫힌 뒤에도 사라지는 연출은 마저 그린다
        if (_current == null && _card != null && !_card.IsClosed)
        {
            _card.Tick(TryGetGuideRect(out Rect guide), guide);
        }
    }

    /// <summary>예전 버전이 남긴 본 안내 기록을 지운다 (DebugCheats Shift+F5도 부른다, 11/26 송재현). 11/28부터 안내는 기록과 상관없이 판마다 나온다.</summary>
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

    // 길잡이 빛 둘레의 작은 영역. 빛이 없거나 화면 뒤면 false (말풍선은 화면 오른쪽에 뜬다)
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

        var min = new Vector2(screen.x - GuideScreenRadius, screen.y - GuideScreenRadius);
        var max = new Vector2(screen.x + GuideScreenRadius, screen.y + GuideScreenRadius);
        rect = _card.ToOverlay(min, max);
        return true;
    }
}
