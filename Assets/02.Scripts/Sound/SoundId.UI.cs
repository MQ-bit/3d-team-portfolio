namespace BoneBreaker
{
    // 화면 UI 소리 (증강 선택·캐릭터 책·일시정지·설정·상황 안내·붙잡힘 연타·F 길게 누르기·습격 알림). 11/30 추가
    public static partial class SoundId
    {
        // 증강 선택 (UI_LevelUpReward)
        public const string UI_RewardOpen = nameof(UI_RewardOpen);     // 카드가 한 장씩 떠오를 때 (Kenney Casino card-slide-3)
        public const string UI_RewardHover = nameof(UI_RewardHover);   // 카드에 마우스를 새로 올릴 때 (Kenney card-slide-5)
        public const string UI_RewardPick = nameof(UI_RewardPick);     // 카드를 고를 때 (Kenney card-place-1 + Freesound #743246)

        // 캐릭터 책 (UI_CharacterBook)
        public const string UI_BookOpen = nameof(UI_BookOpen);         // Freesound #614081
        public const string UI_BookClose = nameof(UI_BookClose);       // Freesound #614082 (펼침과 같은 녹음)
        public const string UI_BookPage = nameof(UI_BookPage);         // Freesound #397548

        // 일시정지 (UI_PauseMenu). 멈춘 동안에도 들리게 PlayPersistentUI로 낸다
        public const string UI_PauseOpen = nameof(UI_PauseOpen);       // Freesound #878253
        public const string UI_PauseClose = nameof(UI_PauseClose);     // 열림 소리를 낮춘 것

        // 설정 소리 막대 (UI_SettingsPanel)
        public const string UI_SliderTick = nameof(UI_SliderTick);     // Freesound #878237

        // 상황 안내 말풍선 (UI_Tutorial)
        public const string UI_HintShow = nameof(UI_HintShow);         // Freesound #878249
        public const string UI_HintDone = nameof(UI_HintDone);         // Freesound #878606

        // 붙잡힘 연타 (UI_GrabEscapePrompt)
        public const string UI_MashPress = nameof(UI_MashPress);       // Space 한 번 (Freesound #257927, 진행할수록 음 올림)
        public const string UI_MashEscape = nameof(UI_MashEscape);     // 풀려남 (연타 뼈 소리 3겹 + Freesound #60013)

        // F 길게 누르기 (UI_InteractionPrompt)
        public const string UI_HoldTick = nameof(UI_HoldTick);         // 게이지 1/3마다 삐걱 (Kenney RPG creak2)

        // 습격 방 알림 (RaidWaveBanner)
        public const string Gimmick_RaidWave = nameof(Gimmick_RaidWave);           // 무리 등장 뿔피리 (Freesound #392180)
        public const string Gimmick_RaidWaveClear = nameof(Gimmick_RaidWaveClear); // 무리 막음 종 (Kenney Impact impactBell_heavy_000)

        // 동료 말풍선·궁극기 요청 (SoundEventBridge.OnSpoke, UltimateRequestPrompt). 직접 만든 소리
        public const string UI_Speech = nameof(UI_Speech);             // 동료가 말할 때 웅얼 두 음절
        public const string UI_SpeechAlert = nameof(UI_SpeechAlert);   // 급한 "도와줘!" — 같은 목소리로 빠르게 세 번
        public const string UI_UltRequest = nameof(UI_UltRequest);     // 궁극기 요청: 차오름 → 밝은 종 두 번

        // 맵 기믹 (HealingAltar·RecoveryBurst·JailSeal)
        public const string Gimmick_AltarOn = nameof(Gimmick_AltarOn);     // 회복 제단 켜짐: 촛불이 차례로 붙음 (Freesound #370362) + 따뜻한 울림
        public const string Gimmick_HealLoop = nameof(Gimmick_HealLoop);   // 제단 원 안에서 체력이 차는 동안 이어지는 회복 기운 (직접 만든 4초 반복)
        public const string Gimmick_Heal = nameof(Gimmick_Heal);           // 증강 회복처럼 한 번 회복될 때 (같은 소리를 짧게)
        public const string Gimmick_SealBreak = nameof(Gimmick_SealBreak); // 감옥 봉인이 깨질 때 (직접 만든 것 + Kenney 유리)
    }
}
