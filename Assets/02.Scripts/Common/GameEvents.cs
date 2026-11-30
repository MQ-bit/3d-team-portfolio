using System;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 여러 사람이 듣는 게임 단위 사건. UI, 사운드, 카운터, 결과 화면은 이것만 구독한다.
    /// 구독하는 쪽은 OnEnable에서 +=, OnDisable에서 -= 한다.
    /// 개별 오브젝트의 사건(피격, 회복, 상태 변화, 쿨타임)은 여기 넣지 않고 IHealth·IStatusReceiver·ISkillCooldowns의 이벤트를 쓴다.
    /// 새 이벤트를 추가하면 Clear에도 넣는다 (빠지면 씬을 다시 불러온 뒤에도 옛 구독이 남는다).
    /// </summary>
    public static class GameEvents
    {
        /// <summary>부순 뼈 카운터(JH24), 결과 화면(JH40).</summary>
        public static event Action<EnemyType> EnemyKilled;

        /// <summary>연계 인원 수 → 강조 연출(JU26), 결과 화면.</summary>
        public static event Action<int> ComboHit;

        /// <summary>동료 UI(JU09), 스폰·AI.</summary>
        public static event Action<ClassType> CompanionJoined;

        /// <summary>체력 0으로 쓰러짐 → 동료 UI 회색 처리 (JH33).</summary>
        public static event Action<ClassType> CompanionDowned;

        /// <summary>동료 스킬 지시 → 머리 위 아이콘(JU30), 지시음(JU44-5).</summary>
        public static event Action<ClassType> CommandIssued;

        /// <summary>0~1 → 레벨(JH23-1), 스폰(HJ19·HJ21).</summary>
        public static event Action<float> ProgressChanged;

        /// <summary>새 레벨 → 해금(JU25), 동료 성장, 레벨 UI(JU35).</summary>
        public static event Action<int> LevelChanged;

        /// <summary>아이콘 잠금 해제(JU07).</summary>
        public static event Action<SkillSlot> SkillUnlocked;

        public static event Action<SkillSlot, int> SkillRankChanged;

        public static event Action<TraitData> TraitLearned;

        public static event Action<SkillSlot, int> TraitChoiceChanged;

        /// <summary>true = 전투 중 (JH32) → 특성 화면 교체 버튼(JU35).</summary>
        public static event Action<bool> CombatStateChanged;

        [Obsolete("전술은 11/11 폐지됐다. 핑은 PingIssued·PingRemoved를 쓴다")]
        public static event Action<Tactic> TacticChanged;

        /// <summary>핑이 찍힘 (같은 핑을 다시 찍어 시간이 갱신될 때도) → 바닥 마커, 핑 효과음, 동료 칸 '따르는 핑' 아이콘.</summary>
        public static event Action<PingInfo> PingIssued;

        /// <summary>핑이 끝남 (시간 만료, 목표 달성, 다른 핑에 덮어써짐). 값은 PingInfo.Id → 마커·아이콘 제거.</summary>
        public static event Action<int> PingRemoved;

        /// <summary>
        /// 머리 위 말풍선 (화자, 종류, 문장). 플레이어의 핑 지시, 동료의 대답·상황 알림을 모두 이것으로 알린다 → 말풍선 UI.
        /// 화자가 화면 밖이면 UI가 화면 가장자리에 띄운다.
        /// </summary>
        public static event Action<GameObject, SpeechKind, string> Spoke;

        /// <summary>막힌 벽 열기 시작, 탈출구 버티기 시작 → 습격 스폰(HJ23-1·2), 사운드(JH38).</summary>
        public static event Action<GimmickKind> GimmickStarted;

        /// <summary>(종류, 완료했는지). 중간에 놓으면 false.</summary>
        public static event Action<GimmickKind, bool> GimmickEnded;

        /// <summary>게임오버(JH14), 체크포인트(JU37).</summary>
        public static event Action PlayerDied;

        /// <summary>체크포인트 부활 → 스폰 디렉터가 완화 단계로(HJ21).</summary>
        public static event Action PlayerRespawned;

        /// <summary>엔딩 컷(JU38) → 결과 화면(JH40).</summary>
        public static event Action Escaped;

        public static void RaiseEnemyKilled(EnemyType type) => EnemyKilled?.Invoke(type);

        public static void RaiseComboHit(int count) => ComboHit?.Invoke(count);

        public static void RaiseCompanionJoined(ClassType classType) => CompanionJoined?.Invoke(classType);

        public static void RaiseCompanionDowned(ClassType classType) => CompanionDowned?.Invoke(classType);

        public static void RaiseCommandIssued(ClassType classType) => CommandIssued?.Invoke(classType);

        public static void RaiseProgressChanged(float progress) => ProgressChanged?.Invoke(progress);

        public static void RaiseLevelChanged(int level) => LevelChanged?.Invoke(level);

        public static void RaiseSkillUnlocked(SkillSlot slot) => SkillUnlocked?.Invoke(slot);

        public static void RaiseSkillRankChanged(SkillSlot slot, int rank) => SkillRankChanged?.Invoke(slot, rank);

        public static void RaiseTraitLearned(TraitData trait) => TraitLearned?.Invoke(trait);

        public static void RaiseTraitChoiceChanged(SkillSlot slot, int choice) => TraitChoiceChanged?.Invoke(slot, choice);

        public static void RaiseCombatStateChanged(bool inCombat) => CombatStateChanged?.Invoke(inCombat);

        [Obsolete("전술은 11/11 폐지됐다")]
        public static void RaiseTacticChanged(Tactic tactic) => TacticChanged?.Invoke(tactic);

        public static void RaisePingIssued(in PingInfo ping) => PingIssued?.Invoke(ping);

        public static void RaisePingRemoved(int pingId) => PingRemoved?.Invoke(pingId);

        public static void RaiseSpoke(GameObject speaker, SpeechKind kind, string text) => Spoke?.Invoke(speaker, kind, text);

        public static void RaiseGimmickStarted(GimmickKind kind) => GimmickStarted?.Invoke(kind);

        public static void RaiseGimmickEnded(GimmickKind kind, bool completed) => GimmickEnded?.Invoke(kind, completed);

        public static void RaisePlayerDied() => PlayerDied?.Invoke();

        public static void RaisePlayerRespawned() => PlayerRespawned?.Invoke();

        public static void RaiseEscaped() => Escaped?.Invoke();

        /// <summary>씬을 다시 불러올 때 GameSession.Reset에서 한 번 호출한다. 모든 이벤트를 null로.</summary>
        public static void Clear()
        {
            EnemyKilled = null;
            ComboHit = null;
            CompanionJoined = null;
            CompanionDowned = null;
            CommandIssued = null;
            ProgressChanged = null;
            LevelChanged = null;
            SkillUnlocked = null;
            SkillRankChanged = null;
            TraitLearned = null;
            TraitChoiceChanged = null;
            CombatStateChanged = null;
#pragma warning disable CS0618 // 폐지된 전술 이벤트도 남아 있는 동안은 비운다
            TacticChanged = null;
#pragma warning restore CS0618
            PingIssued = null;
            PingRemoved = null;
            Spoke = null;
            GimmickStarted = null;
            GimmickEnded = null;
            PlayerDied = null;
            PlayerRespawned = null;
            Escaped = null;
        }
    }
}
