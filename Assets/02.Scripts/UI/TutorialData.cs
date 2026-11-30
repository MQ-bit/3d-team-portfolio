using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 상황 안내(UI_Tutorial)의 안내 목록 (11/26 개편: 처음에 한꺼번에 보여 주던 12단계 안내를 필요할 때마다 하나씩 뜨는 짧은 안내로 바꿨다).
/// 안내마다 언제 뜨는지(Trigger), 어느 직업에만 뜨는지(Class)를 정한다.
/// 11/27 길잡이 안내 (송재현): 게임을 멈추지 않는다. 길잡이 빛이 플레이어 곁에 나타나 짧은 말풍선으로 말하고,
/// Keys에 적은 키를 누르면(해 보면) 닫히고, 키가 없는 안내는 읽을 시간이 지나면 저절로 사라진다. 문구는 길잡이가 말하는 말투로 쓴다.
/// 본문은 그대로 띄운다 (11/27: 스킬 이름은 말하지 않고 키만 알려 준다).
/// 문구는 짧게 핵심만 쓴다 (한두 줄).
/// 11/28 (송재현): 안내는 판마다 항상 나온다 (본 기록으로 건너뛰지 않는다). SeenKeyPrefix는 예전 기록을 지울 때(UI_Tutorial.ResetSeen)만 쓴다.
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
        [Tooltip("키 모양으로 보여 줄 글자 (W, Space, Q, 1, Tab, 좌클릭, 우클릭, Ctrl+Q …). 이 중 하나를 누르면 해낸 것으로 보고 닫는다")]
        public string[] Keys;
    }

    [Tooltip("예전 버전이 남긴 본 안내 기록(PlayerPrefs) 키 앞부분. 기록을 지울 때만 쓴다 (11/28부터 안내는 판마다 나온다)")]
    [SerializeField] private string _seenKeyPrefix = "Tutorial.Hint.";
    [Tooltip("안내 카드의 테두리·판·글자색. 비우면 지금 쓰는 공통 테마(UIKit.Theme)")]
    [SerializeField] private UIThemeData _theme;

    [Header("시간 (초, 실제 시간 · 연출 값)")]
    [Tooltip("던전에 들어와 카메라가 자리를 잡은 뒤 첫 안내까지")]
    [SerializeField] private float _startDelay = 1.2f;
    [Tooltip("안내가 닫히고 다음 안내가 뜨기까지 (요정이 너무 자주 말하지 않게, 가안)")]
    [SerializeField] private float _gapSeconds = 1.5f;
    [Tooltip("키를 바로 눌러도 이 시간만큼은 보여 준다 (이미 걷던 중이면 읽기도 전에 사라지지 않게)")]
    [SerializeField] private float _minShowSeconds = 1.5f;
    [Tooltip("키가 없는 안내: 기본 표시 시간 + 글자당 시간 (최대 _maxReadSeconds)")]
    [SerializeField] private float _readSeconds = 2.5f;
    [SerializeField] private float _readSecondsPerChar = 0.07f;
    [SerializeField] private float _maxReadSeconds = 6f;
    [Tooltip("키가 있는 안내: 이 시간 안에 안 누르면 그냥 사라진다 (게임은 계속되니 다그치지 않는다)")]
    [SerializeField] private float _actionWaitSeconds = 8f;

    [Header("판정 (연출 값)")]
    [Tooltip("플레이어에게서 이 거리(m) 안에 살아 있는 적이 있으면 '전투 중'으로 본다")]
    [SerializeField] private float _combatRadius = 12f;

    [SerializeField] private Hint[] _hints;

    public string SeenKeyPrefix => _seenKeyPrefix;
    public UIThemeData Theme => _theme;
    public float StartDelay => _startDelay;
    public float GapSeconds => _gapSeconds;
    public float MinShowSeconds => _minShowSeconds;
    public float ReadSeconds => _readSeconds;
    public float ReadSecondsPerChar => _readSecondsPerChar;
    public float MaxReadSeconds => _maxReadSeconds;
    public float ActionWaitSeconds => _actionWaitSeconds;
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
// 11/29: 에셋에 번호로 저장되므로 번호를 적어 둔다. 새 항목은 맨 뒤에 다음 번호로 넣는다 (중간에 넣으면 기존 안내의 트리거가 밀린다)
public enum TutorialTrigger
{
    RunStart = 0,           // 던전에 들어와 카메라가 자리를 잡았을 때
    After = 1,              // After에 적은 안내가 닫혔을 때 (안내를 차례로 잇는다)
    CombatStart = 2,        // 처음 근처에 적이 나타났을 때
    PlayerHurt = 3,         // 조종 중인 캐릭터가 처음 맞았을 때
    HitsLanded = 4,         // 조종 중인 캐릭터가 Count번 맞혔을 때
    SkillAffordable = 5,    // 처음 특성을 얻었을 때 = 레벨업 증강 카드를 처음 고른 뒤 (11/27, 이름은 에셋 호환으로 유지)
    SkillUnlocked = 6,      // Slot 칸이 열렸을 때
    JailInRange = 7,        // 감옥 앞에 서서 F 대상이 됐을 때
    WallInRange = 8,        // 막힌 벽 앞
    AltarInRange = 9,       // 회복 제단 앞
    LeverInRange = 10,       // 탈출구 레버 앞
    CompanionJoined = 11,    // 동료가 처음 합류했을 때
    CompanionGrabbed = 12,   // 동료가 적에게 붙잡혔을 때
    CompanionDowned = 13,    // 동료가 쓰러졌을 때
    EscapeHoldStarted = 14,  // 탈출구 버티기가 시작됐을 때
    WayfinderGuide = 15,     // 오래 헤매서 길잡이가 길 안내를 시작했을 때
    BonesCollected = 16,     // 처음 경험치를 얻었을 때 (11/26 뼈 재화 → 경험치, 이름은 에셋 호환으로 유지)
}
