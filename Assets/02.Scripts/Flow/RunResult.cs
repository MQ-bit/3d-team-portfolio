namespace BoneBreaker
{
    /// <summary>
    /// 씬을 넘어 전하는 판 결과 (탈출 → 엔딩 씬 → 결과 화면). 던전 씬의 기록(BoneCounter·RunStats)은 씬과 함께 사라지므로
    /// 탈출할 때 ResultScreen이 기록 한 줄을 여기에 남기고, 엔딩 씬의 EndingResultScreen이 읽는다.
    /// 직업을 새로 고르거나 다시 시작할 때 지운다.
    /// </summary>
    public static class RunResult
    {
        /// <summary>이번 판을 탈출로 끝냈는지.</summary>
        public static bool HasCleared { get; private set; }

        /// <summary>결과 화면 기록 줄 ("부순 뼈 23    연계 5회    4:07"). 기록이 없으면 빈 문자열.</summary>
        public static string StatsLine { get; private set; } = string.Empty;

        public static void SetCleared(string statsLine)
        {
            HasCleared = true;
            StatsLine = statsLine ?? string.Empty;
        }

        public static void Clear()
        {
            HasCleared = false;
            StatsLine = string.Empty;
        }
    }
}
