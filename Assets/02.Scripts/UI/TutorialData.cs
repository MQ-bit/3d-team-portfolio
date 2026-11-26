using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 상황 안내(UI_Tutorial)의 안내 목록 (11/26 개편: 처음에 한꺼번에 보여 주던 12단계 안내를 필요할 때마다 하나씩 뜨는 짧은 안내로 바꿨다).
/// 안내마다 언제 뜨는지(Trigger), 어느 직업에만 뜨는지(Class)를 정한다. 안내가 뜨면 게임이 멈추고 좌클릭으로 넘긴다.
/// 본문에 {Basic} {Heavy} {Dodge} {Q} {E} {R} {Passive}를 쓰면 지금 직업의 그 칸 스킬 이름(SkillData.DisplayName)으로 바뀐다.
/// 문구는 짧게 핵심만 쓴다 (한두 줄).
/// 한 번 본 안내는 PlayerPrefs(SeenKeyPrefix + Id)에 기록해 다음 판부터 다시 뜨지 않는다. 안내를 고쳐 다시 보여 주고 싶으면 Id를 바꾼다.
/// 시간·거리 값은 모두 안내 연출 값이다 (게임플레이 수치 아님).
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Tutorial", fileName = "TutorialData")]
public class TutorialData : ScriptableObject
{
    [Serializable]
    public class Hint
    {
        [Tooltip("본 적 있는지 기억하는 이름. 직업마다 다른 안내는 직업 이름을 붙인다 (예: Berserker.Attack)")]
        public string Id;
        [Tooltip("이 직업을 조종할 때만 뜬다. Any면 모든 직업")]
        public TutorialClass Class;
        public TutorialTrigger Trigger;
        [Tooltip("Trigger가 After일 때: 이 Id의 안내를 넘긴 뒤에 뜬다")]
        public string After;
        [Tooltip("Trigger가 SkillUnlocked일 때: 이 칸이 열리면 뜬다")]
        public SkillSlot Slot = SkillSlot.None;
        [Tooltip("Trigger가 HitsLanded일 때: 이만큼 맞힌 뒤에 뜬다")]
        public int Count;
        [Tooltip("켜면 근처에 적이 있을 때까지 기다렸다가 뜬다 (동료 지시처럼 싸울 때 써야 하는 조작)")]
        public bool OnlyInCombat;
        [Tooltip("켜면 기다리는 다른 안내보다 먼저 뜬다 (동료가 붙잡힘 등 급한 일)")]
        public bool Urgent;

        public string Title;
        [TextArea(1, 3)] public string Body;
        [Tooltip("키 모양으로 보여 줄 글자 (W, Space, Q, 좌클릭, 우클릭, Ctrl+Q …)")]
        public string[] Keys;
        [Tooltip("빛나는 테두리를 두를 대상. None이면 테두리 없이 길잡이 빛 옆에 뜬다")]
        public TutorialTarget Target;
        public TutorialPlacement Placement;
    }

    [Tooltip("본 적 있는지 기억하는 PlayerPrefs 키 앞부분. 바꾸면 모든 안내가 다시 나온다")]
    [SerializeField] private string _seenKeyPrefix = "Tutorial.Hint.";
    [Tooltip("안내 카드의 테두리·판·글자색. 비우면 지금 쓰는 공통 테마(UIKit.Theme)")]
    [SerializeField] private UIThemeData _theme;

    [Header("시간 (초, 실제 시간 · 연출 값)")]
    [Tooltip("던전에 들어와 카메라가 자리를 잡은 뒤 첫 안내까지")]
    [SerializeField] private float _startDelay = 1.2f;
    [Tooltip("안내가 뜬 뒤 이 시간 동안은 좌클릭을 받지 않는다 (공격하던 클릭으로 바로 넘어가지 않게)")]
    [SerializeField] private float _inputLockSeconds = 0.4f;
    [Tooltip("안내를 넘기고 다음 안내가 뜨기까지 (같은 때 뜰 안내는 기다리지 않고 바로 잇는다)")]
    [SerializeField] private float _gapSeconds = 1.5f;

    [Header("판정 (연출 값)")]
    [Tooltip("플레이어에게서 이 거리(m) 안에 살아 있는 적이 있으면 '전투 중'으로 본다")]
    [SerializeField] private float _combatRadius = 12f;

    [SerializeField] private Hint[] _hints;

    public string SeenKeyPrefix => _seenKeyPrefix;
    public UIThemeData Theme => _theme;
    public float StartDelay => _startDelay;
    public float InputLockSeconds => _inputLockSeconds;
    public float GapSeconds => _gapSeconds;
    public float CombatRadius => _combatRadius;
    public IReadOnlyList<Hint> Hints => _hints ?? Array.Empty<Hint>();
}

public enum TutorialClass
{
    Any,
    Berserker,
    Crossbow,
    Mage,
}

/// <summary>안내가 뜨는 때. 판마다 처음 한 번만 본다 (이미 본 안내는 다시 뜨지 않는다).</summary>
public enum TutorialTrigger
{
    RunStart,           // 던전에 들어와 카메라가 자리를 잡았을 때
    After,              // After에 적은 안내가 닫혔을 때 (안내를 차례로 잇는다)
    CombatStart,        // 처음 근처에 적이 나타났을 때
    PlayerHurt,         // 조종 중인 캐릭터가 처음 맞았을 때
    HitsLanded,         // 조종 중인 캐릭터가 Count번 맞혔을 때
    SkillAffordable,    // 처음 특성 포인트가 생겼을 때 (11/26 뼈 재화 → 레벨로 되돌림, 이름은 에셋 호환으로 유지)
    SkillUnlocked,      // Slot 칸이 열렸을 때
    JailInRange,        // 감옥 앞에 서서 F 대상이 됐을 때
    WallInRange,        // 막힌 벽 앞
    AltarInRange,       // 회복 제단 앞
    LeverInRange,       // 탈출구 레버 앞
    CompanionJoined,    // 동료가 처음 합류했을 때
    CompanionGrabbed,   // 동료가 적에게 붙잡혔을 때
    CompanionDowned,    // 동료가 쓰러졌을 때
    EscapeHoldStarted,  // 탈출구 버티기가 시작됐을 때
    WayfinderGuide,     // 오래 헤매서 길잡이가 길 안내를 시작했을 때
    BonesCollected,     // 처음 경험치를 얻었을 때 (11/26 뼈 재화 → 경험치, 이름은 에셋 호환으로 유지)
}

/// <summary>
/// 안내에서 테두리를 두를 대상. UI_Tutorial이 HUD에서 찾아 화면 영역으로 바꾼다. 에셋에 숫자로 저장되므로 뒤에만 추가한다.
/// None·Guide는 테두리 없이 길잡이 빛 옆에 카드를 띄운다 (길잡이가 없는 씬이면 화면 오른쪽).
/// </summary>
public enum TutorialTarget
{
    None,
    Player,
    Health,
    BoneCounter,
    ExpBar,
    MiniMap,
    Party,
    SkillQER,
    SkillDodge,
    SkillMouse,
    SkillQ,
    SkillE,
    SkillR,
    SkillPassive,
    Guide,
}

public enum TutorialPlacement
{
    Auto,
    Center,
    Above,
    Below,
    Left,
    Right,
}
