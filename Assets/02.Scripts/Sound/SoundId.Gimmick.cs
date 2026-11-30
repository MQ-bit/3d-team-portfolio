namespace BoneBreaker
{
    /// <summary>맵·기믹·동료·핑 소리 이름표 (송재현). 큐: 06.ScriptableObjects/Sound/Gimmick, UI(핑)</summary>
    public static partial class SoundId
    {
        public const string Gimmick_JailChain = nameof(Gimmick_JailChain);
        public const string Gimmick_JailBars = nameof(Gimmick_JailBars);
        public const string Gimmick_LockBreak = nameof(Gimmick_LockBreak);   // 감옥 자물쇠가 터지는 순간 (JailPadlock)
        public const string Gimmick_CompanionJoin = nameof(Gimmick_CompanionJoin);
        public const string Gimmick_WallActivate = nameof(Gimmick_WallActivate);
        public const string Gimmick_WallOpen = nameof(Gimmick_WallOpen);
        public const string Gimmick_ExitOpen = nameof(Gimmick_ExitOpen);
        public const string Gimmick_TrapWarn = nameof(Gimmick_TrapWarn);
        public const string Gimmick_TrapSpike = nameof(Gimmick_TrapSpike);
        public const string Gimmick_Lever = nameof(Gimmick_Lever);
        public const string Gimmick_HoldoutStart = nameof(Gimmick_HoldoutStart);   // 탈출구 버티기 시작, 습격 방 습격 시작
        public const string Gimmick_RaidGateClose = nameof(Gimmick_RaidGateClose); // 습격 방 출구 철창이 솟아 닫힘 (11/26, 소리 파일 가안)
        public const string Gimmick_RaidGateOpen = nameof(Gimmick_RaidGateOpen);   // 습격 방 출구 철창이 내려가 열림 (11/26, 소리 파일 가안)
        public const string Companion_Downed = nameof(Companion_Downed);
        public const string Companion_Revive = nameof(Companion_Revive);
        public const string UI_PingWheel = nameof(UI_PingWheel);
        public const string UI_Ping = nameof(UI_Ping);               // 종류별 소리가 없을 때 쓰는 기본 핑
        public const string UI_Ping_Attack = nameof(UI_Ping_Attack); // 공격 핑 (칼 뽑는 소리)
        public const string UI_Ping_Move = nameof(UI_Ping_Move);     // 이동 핑 (가벼운 확인음)
        public const string UI_Ping_Defend = nameof(UI_Ping_Defend); // 방어 핑 (묵직한 울림)
        public const string UI_Ping_Avoid = nameof(UI_Ping_Avoid);   // 회피 핑 (경고 종)
    }
}
