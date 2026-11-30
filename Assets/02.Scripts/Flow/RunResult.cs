namespace BoneBreaker
{
    /// <summary>결과 화면에 보여 줄 판 기록 (11/23). 기록이 없는 칸은 음수·빈 문자열로 둔다.</summary>
    public struct RunSummary
    {
        /// <summary>처치 수. 없으면 -1.</summary>
        public int Kills;

        /// <summary>플레이 시간 ("4:07"). 없으면 빈 문자열.</summary>
        public string PlayTime;

        /// <summary>이번 판에 도달한 레벨 (11/26 뼈 재화 → 레벨로 되돌림). 없으면 -1.</summary>
        public int Level;

        /// <summary>동료 점수 0~100 (11/28, 구출한 동료 수 대신). 동료가 없었으면 -1.</summary>
        public int CompanionScore;

        /// <summary>동료 점수의 근거 (11/29): 도적에게 붙잡힌 동료를 구한 횟수와 동료가 쓰러진 횟수. 없으면 -1.</summary>
        public int CompanionRescues;
        public int CompanionDowns;

        /// <summary>동료 점수의 근거 (11/30): 적이 동료를 때렸을 때 플레이어가 도와준 비율(%). 없으면 -1.</summary>
        public int CompanionHelpPercent;

        public static RunSummary Empty => new RunSummary
        {
            Kills = -1,
            PlayTime = string.Empty,
            Level = -1,
            CompanionScore = -1,
            CompanionRescues = -1,
            CompanionDowns = -1,
            CompanionHelpPercent = -1
        };
    }

    /// <summary>
    /// 씬을 넘어 전하는 판 결과 (탈출 → 엔딩 씬 → 결과 화면). 던전 씬의 기록(BoneCounter·RunStats·파티)은 씬과 함께 사라지므로
    /// 탈출할 때 ResultScreen이 기록을 여기에 남기고, 엔딩 씬의 EndingResultScreen이 읽는다.
    /// 직업을 새로 고르거나 다시 시작할 때 지운다.
    /// </summary>
    public static class RunResult
    {
        /// <summary>이번 판을 탈출로 끝냈는지.</summary>
        public static bool HasCleared { get; private set; }

        /// <summary>결과 화면 기록.</summary>
        public static RunSummary Summary { get; private set; } = RunSummary.Empty;

        public static void SetCleared(RunSummary summary)
        {
            HasCleared = true;
            Summary = summary;
        }

        public static void Clear()
        {
            HasCleared = false;
            Summary = RunSummary.Empty;
        }
    }
}
