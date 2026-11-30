namespace BoneBreaker
{
    // 화면 흐름 (타이틀·직업 선택·엔딩·결과 화면) 소리. 11/30 추가
    public static partial class SoundId
    {
        // 배경음악: 화면마다 고정 곡 (SoundEventBridge.SetSceneMusic)
        public const string BGM_Title = nameof(BGM_Title);               // 타이틀 (직접 만든 던전 홀 분위기)
        public const string BGM_ClassSelect = nameof(BGM_ClassSelect);   // 직업 선택·오프닝 이야기 (Freesound #488108)
        public const string BGM_Ending = nameof(BGM_Ending);             // 엔딩 컷신·후일담·결과 (Freesound #324923)

        // 탈출 성공 순간 (던전에서 탈출구를 빠져나갈 때, 씬이 바뀌어도 끝까지)
        public const string Gimmick_Escape = nameof(Gimmick_Escape);     // Freesound #859482

        // 결과 화면
        public const string UI_GameOver = nameof(UI_GameOver);           // 게임 오버 판이 뜰 때
        public const string UI_Victory = nameof(UI_Victory);             // 탈출 성공 판이 뜰 때
        public const string UI_ResultSlot = nameof(UI_ResultSlot);       // 기록 칸이 하나씩 떠오를 때
        public const string UI_ResultTick = nameof(UI_ResultTick);       // 기록 숫자가 올라가는 동안

        // 메뉴
        public const string UI_MenuHover = nameof(UI_MenuHover);         // 메뉴 항목을 옮길 때
        public const string UI_MenuConfirm = nameof(UI_MenuConfirm);     // 시작하기처럼 다음 화면으로 넘어가는 결정
    }
}
