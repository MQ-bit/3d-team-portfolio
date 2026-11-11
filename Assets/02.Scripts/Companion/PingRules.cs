using System.Collections.Generic;

namespace BoneBreaker
{
    /// <summary>어떤 적의 공격 점수를 올리나.</summary>
    public enum PingFocus
    {
        None = 0,
        Single = 1,        // 핑이 붙은 적 하나
        Area = 2,          // 핑 위치(또는 대상) 주변 AreaRadius 안의 적
        PlayerTarget = 3,  // 플레이어가 지금 치는 적
        AllyTarget = 4,    // 핑이 붙은 동료가 지금 치는 적
    }

    /// <summary>어디에 서나.</summary>
    public enum PingAnchor
    {
        None = 0,
        Point = 1,    // 핑 위치(대상이 있으면 대상 위치)로 가서 Leash 안에 머묾
        Between = 2,  // 플레이어와 핑 사이 (경계)
        Behind = 3,   // 대상의 뒤쪽 (동료·플레이어 등 뒤 봐주기)
        Front = 4,    // 대상(적)과 플레이어 사이 (막기)
    }

    public enum PingEnd
    {
        Time = 0,
        TargetDead = 1,
        PlayerArrives = 2,   // 플레이어가 핑 3m 안에 도착
        TargetSafe = 3,      // 대상 주변 3m에 적이 없는 상태로 2초
        AreaClear = 4,       // 핑 주변 AreaRadius 안에 적 0
        ClusterThin = 5,     // 핑 주변 AreaRadius 안에 적 2마리 이하
        AlliesTogether = 6,  // 반응한 동료가 대상 동료 3m 안
        Arrived = 7,         // 반응한 동료가 모두 플레이어 3m 안
    }

    /// <summary>
    /// 핑 한 칸(핑 종류 × 대상)의 정의. 기획 정리 4.2의 '다섯 가지'(무엇을, 누구를·어디를, 어디에 서서, 얼마나 멀리까지, 언제 끝)를 담는다.
    /// 프로토타입은 코드 표로 두고, 확정되면 ScriptableObject로 옮긴다.
    /// </summary>
    public sealed class PingRule
    {
        public bool Meaningful = true;
        public string PlayerLine;       // {0} = 대상 이름
        public string InvalidReply;     // 의미 없음일 때 동료가 되묻는 말

        // 무엇을 · 누구를
        public PingFocus Focus;
        public float FocusBonus;
        public float AreaRadius;
        public float SuppressOthers = 1f;    // 집중 대상이 아닌 적의 공격 점수 배율 (이동: 싸움 끊기)
        public bool ExcludeTarget;           // 대상 공격 금지 (회피 → Brute)

        // 어디에 서서 · 얼마나 멀리까지
        public PingAnchor Anchor;
        public float AnchorBonus;
        public float Leash;
        public bool Advance;                 // 앞으로 밀고 나가며 싸움 (공격 → 바닥)
        public bool ShowArea;                // 바닥에 지키는 범위 원 표시 (방어 → 바닥)
        public float GuardBonus;             // 대상 곁을 지키는 행동 점수
        public float AvoidRadius;            // 0보다 크면 이 반경 안에 들어가지 않음
        public bool Alert;                   // 대상의 경고(돌진·덮치기)에 즉시 반응
        public bool Caution;                 // 찍힌 동료가 조심함: 모든 경고에 즉시 반응하고 일찍 물러남 (회피 → 동료)

        // 누가 반응하나 · 언제 끝
        public bool OthersOnly;              // 핑이 붙은 동료는 빼고 나머지만 반응
        public bool SelfOnly;                // 핑이 붙은 동료만 반응
        public PingEnd End = PingEnd.Time;
        public float Strength = 1f;
        public float Hold = 3f;
        public float Duration = 8f;

        // 동료 대답 (직업 순서: 광전사, 쌍석궁, 메이지)
        public string[] Replies = { "알았어!", "알았어!", "알았어." };
    }

    public static class PingRules
    {
        private static readonly Dictionary<(PingType, PingTargetKind), PingRule> Table = Build();

        public static PingRule Get(PingType type, PingTargetKind kind)
        {
            return Table.TryGetValue((type, kind), out PingRule rule) ? rule : Invalid("…", "응?");
        }

        private static PingRule Invalid(string playerLine, string reply)
        {
            return new PingRule { Meaningful = false, PlayerLine = playerLine, InvalidReply = reply };
        }

        private static Dictionary<(PingType, PingTargetKind), PingRule> Build()
        {
            var t = new Dictionary<(PingType, PingTargetKind), PingRule>();

            // ---------------- 공격: "죽여" / "가서 싸워" (행동)
            t[(PingType.Engage, PingTargetKind.Ground)] = new PingRule
            {
                PlayerLine = "저기서 싸워!",
                Anchor = PingAnchor.Point,
                AnchorBonus = 0.8f,
                Leash = 8f,
                Advance = true,
                Focus = PingFocus.Area,
                AreaRadius = 8f,
                FocusBonus = 0.3f,
                Hold = 3f,
                Duration = 8f,
                Replies = new[] { "자리 잡는다!", "저 앞에서 쏠게!", "저기 맡을게." },
            };
            t[(PingType.Engage, PingTargetKind.Minion)] = new PingRule
            {
                PlayerLine = "저 무리 쓸어!",
                Focus = PingFocus.Area,
                AreaRadius = 4f,
                FocusBonus = 0.8f,
                End = PingEnd.ClusterThin,
                Hold = 2f,
                Duration = 7f,
                Replies = new[] { "쓸어버린다!", "밖에서 쏠게!", "한 번에 터뜨릴게." },
            };
            t[(PingType.Engage, PingTargetKind.Brute)] = new PingRule
            {
                PlayerLine = "{0} 잡아!",
                Focus = PingFocus.Single,
                FocusBonus = 0.8f,
                End = PingEnd.TargetDead,
                Hold = 2f,
                Duration = 6f,
                Replies = new[] { "내가 붙는다!", "옆에서 쏠게!", "맡겨." },
            };
            t[(PingType.Engage, PingTargetKind.Rogue)] = new PingRule
            {
                PlayerLine = "{0} 먼저!",
                Focus = PingFocus.Single,
                FocusBonus = 0.9f,
                End = PingEnd.TargetDead,
                Hold = 2f,
                Duration = 6f,
                Replies = new[] { "쫓아간다!", "먼저 끊을게!", "잡았다." },
            };
            t[(PingType.Engage, PingTargetKind.Ally)] = new PingRule
            {
                PlayerLine = "{0}이랑 같이 쳐!",
                Focus = PingFocus.AllyTarget,
                FocusBonus = 0.8f,
                SuppressOthers = 0.5f,   // 대가: 그 대상만 보느라 나를 때리는 적에게 덜 대응한다
                OthersOnly = true,
                Hold = 2f,
                Duration = 6f,
                Replies = new[] { "같이 간다!", "같이 간다!", "같이 갈게." },
            };
            t[(PingType.Engage, PingTargetKind.Self)] = new PingRule
            {
                PlayerLine = "내가 치는 거 같이 쳐!",
                Focus = PingFocus.PlayerTarget,
                FocusBonus = 0.8f,
                SuppressOthers = 0.5f,   // 대가: 연계를 노리는 대신 다른 적(나를 때리는 적, 측면 Rogue)에 덜 대응한다
                Hold = 3f,
                Duration = 8f,
                Replies = new[] { "같이 친다!", "따라 쏠게!", "맞출게." },
            };
            t[(PingType.Engage, PingTargetKind.Gimmick)] = new PingRule
            {
                PlayerLine = "{0} 주변 정리해!",
                Focus = PingFocus.Area,
                AreaRadius = 6f,
                FocusBonus = 0.7f,
                Anchor = PingAnchor.Point,
                AnchorBonus = 0.5f,
                Leash = 6f,
                End = PingEnd.AreaClear,
                Hold = 3f,
                Duration = 8f,
                Replies = new[] { "정리할게!", "정리할게!", "정리할게." },
            };

            // ---------------- 경계: "미리 대비해" (구역)
            var watchGround = new PingRule
            {
                PlayerLine = "저쪽 지켜봐!",
                Anchor = PingAnchor.Between,
                AnchorBonus = 0.5f,
                Leash = 2f,
                Focus = PingFocus.Area,
                AreaRadius = 8f,
                FocusBonus = 0.5f,
                Strength = 0.8f,
                Hold = 2f,
                Duration = 6f,
                Replies = new[] { "막고 있을게!", "보고 있을게!", "주시할게." },
            };
            t[(PingType.Watch, PingTargetKind.Ground)] = watchGround;
            t[(PingType.Watch, PingTargetKind.Minion)] = watchGround;
            t[(PingType.Watch, PingTargetKind.Gimmick)] = watchGround;
            t[(PingType.Watch, PingTargetKind.Brute)] = new PingRule
            {
                PlayerLine = "{0} 조심!",
                Alert = true,
                Focus = PingFocus.Single,
                FocusBonus = 0.2f,
                End = PingEnd.TargetDead,
                Hold = 2f,
                Duration = 6f,
                Replies = new[] { "보고 있다!", "Brute 보고 있을게!", "주시할게." },
            };
            t[(PingType.Watch, PingTargetKind.Rogue)] = new PingRule
            {
                PlayerLine = "{0} 조심!",
                Alert = true,
                Focus = PingFocus.Single,
                FocusBonus = 0.5f,
                End = PingEnd.TargetDead,
                Hold = 2f,
                Duration = 6f,
                Replies = new[] { "옆에 붙어 있을게!", "Rogue 감시 중!", "감시할게." },
            };
            t[(PingType.Watch, PingTargetKind.Ally)] = new PingRule
            {
                PlayerLine = "{0} 뒤 봐줘!",
                Anchor = PingAnchor.Behind,
                AnchorBonus = 0.7f,
                Leash = 2f,
                Focus = PingFocus.Area,
                AreaRadius = 5f,
                FocusBonus = 0.4f,
                OthersOnly = true,
                Hold = 2f,
                Duration = 6f,
                Replies = new[] { "뒤 맡을게!", "뒤 맡을게!", "뒤를 맡을게." },
            };
            t[(PingType.Watch, PingTargetKind.Self)] = new PingRule
            {
                PlayerLine = "내 뒤 봐줘!",
                Anchor = PingAnchor.Behind,
                AnchorBonus = 0.7f,
                Leash = 2f,
                Focus = PingFocus.Area,
                AreaRadius = 5f,
                FocusBonus = 0.4f,
                Hold = 2f,
                Duration = 6f,
                Replies = new[] { "등 뒤 맡을게!", "등 뒤 맡을게!", "등 뒤는 맡겨." },
            };

            // ---------------- 회피: "거리를 둬" (구역)
            t[(PingType.Avoid, PingTargetKind.Ground)] = new PingRule
            {
                PlayerLine = "거기 피해!",
                AvoidRadius = 3f,
                Hold = 2f,
                Duration = 5f,
                Replies = new[] { "알았어, 안 간다!", "안 갈게!", "피할게." },
            };
            t[(PingType.Avoid, PingTargetKind.Minion)] = new PingRule
            {
                PlayerLine = "저 무리 피해!",
                AvoidRadius = 4f,
                Hold = 2f,
                Duration = 5f,
                Replies = new[] { "밖에서 칠게!", "거리 둘게!", "거리 둘게." },
            };
            t[(PingType.Avoid, PingTargetKind.Brute)] = new PingRule
            {
                PlayerLine = "{0} 피해!",
                AvoidRadius = 5f,
                ExcludeTarget = true,
                Alert = true,
                End = PingEnd.TargetDead,
                Hold = 2f,
                Duration = 5f,
                Replies = new[] { "물러난다!", "떨어져 있을게!", "떨어져 있을게." },
            };
            t[(PingType.Avoid, PingTargetKind.Rogue)] = new PingRule
            {
                PlayerLine = "{0} 붙지 마!",
                AvoidRadius = 4f,
                Alert = true,
                End = PingEnd.TargetDead,
                Hold = 2f,
                Duration = 5f,
                Replies = new[] { "거리 둔다!", "거리 둘게!", "거리 둘게." },
            };
            t[(PingType.Avoid, PingTargetKind.Self)] = new PingRule
            {
                PlayerLine = "나한테서 떨어져!",
                AvoidRadius = 5f,
                Hold = 2f,
                Duration = 5f,
                Replies = new[] { "떨어질게!", "떨어질게!", "떨어질게." },
            };
            // 동료에 찍은 회피 = 그 동료에게 "조심해" (11/11 변경: 예전에는 의미 없음)
            t[(PingType.Avoid, PingTargetKind.Ally)] = new PingRule
            {
                PlayerLine = "{0} 조심해!",
                Caution = true,
                SelfOnly = true,
                Hold = 3f,
                Duration = 8f,
                Replies = new[] { "알았어, 조심하지!", "조심할게!", "주의할게." },
            };
            t[(PingType.Avoid, PingTargetKind.Gimmick)] = Invalid("…", "거길 왜 피해?");

            // ---------------- 이동: "싸움 끊고 가" (행동)
            t[(PingType.Rally, PingTargetKind.Ground)] = new PingRule
            {
                PlayerLine = "저기로 가!",
                Anchor = PingAnchor.Point,
                AnchorBonus = 1.0f,
                Leash = 2f,
                SuppressOthers = 0.3f,
                End = PingEnd.PlayerArrives,
                Hold = 3f,
                Duration = 10f,
                Replies = new[] { "뒤 정리하고 간다!", "먼저 갈게!", "이동할게." },
            };
            t[(PingType.Rally, PingTargetKind.Minion)] = Invalid("…", "싸우려면 공격으로!");
            t[(PingType.Rally, PingTargetKind.Brute)] = Invalid("…", "싸우려면 공격으로!");
            t[(PingType.Rally, PingTargetKind.Rogue)] = Invalid("…", "싸우려면 공격으로!");
            t[(PingType.Rally, PingTargetKind.Ally)] = new PingRule
            {
                PlayerLine = "{0}한테 가!",
                Anchor = PingAnchor.Point,
                AnchorBonus = 1.0f,
                Leash = 2.5f,
                SuppressOthers = 0.3f,
                OthersOnly = true,
                End = PingEnd.AlliesTogether,
                Hold = 3f,
                Duration = 8f,
                Replies = new[] { "합류한다!", "합류할게!", "합류할게." },
            };
            t[(PingType.Rally, PingTargetKind.Self)] = new PingRule
            {
                PlayerLine = "내 곁으로!",
                Anchor = PingAnchor.Point,
                AnchorBonus = 1.2f,
                Leash = 2f,
                SuppressOthers = 0.2f,
                End = PingEnd.Arrived,
                Hold = 3f,
                Duration = 6f,
                Replies = new[] { "돌아간다!", "돌아갈게!", "돌아갈게." },
            };
            t[(PingType.Rally, PingTargetKind.Gimmick)] = new PingRule
            {
                PlayerLine = "{0} 앞으로 가!",
                Anchor = PingAnchor.Point,
                AnchorBonus = 1.0f,
                Leash = 3f,
                SuppressOthers = 0.5f,
                End = PingEnd.PlayerArrives,
                Hold = 3f,
                Duration = 10f,
                Replies = new[] { "앞에서 기다린다!", "앞에서 기다릴게!", "앞에서 기다릴게." },
            };

            // ---------------- 방어: "막아" / "지켜" (행동)
            t[(PingType.Guard, PingTargetKind.Ground)] = new PingRule
            {
                PlayerLine = "여기 지켜!",
                Anchor = PingAnchor.Point,
                AnchorBonus = 0.9f,
                Leash = 4f,
                ShowArea = true,
                Focus = PingFocus.Area,
                AreaRadius = 4f,
                FocusBonus = 0.4f,
                Hold = 3f,
                Duration = 8f,
                Replies = new[] { "여긴 못 지나간다!", "여기 맡을게!", "지킬게." },
            };
            t[(PingType.Guard, PingTargetKind.Minion)] = new PingRule
            {
                PlayerLine = "저 무리 막아!",
                Anchor = PingAnchor.Front,
                AnchorBonus = 0.8f,
                Leash = 2f,
                Focus = PingFocus.Area,
                AreaRadius = 4f,
                FocusBonus = 0.4f,
                Hold = 3f,
                Duration = 7f,
                Replies = new[] { "내가 막는다!", "견제할게!", "견제할게." },
            };
            t[(PingType.Guard, PingTargetKind.Brute)] = new PingRule
            {
                PlayerLine = "{0} 막아!",
                Anchor = PingAnchor.Front,
                AnchorBonus = 0.8f,
                Leash = 2f,
                Focus = PingFocus.Single,
                FocusBonus = 0.5f,
                End = PingEnd.TargetDead,
                Hold = 3f,
                Duration = 7f,
                Replies = new[] { "이쪽이다, 덩치!", "견제할게!", "견제할게." },
            };
            t[(PingType.Guard, PingTargetKind.Rogue)] = Invalid("…", "Rogue는 못 막아, 피할까?");   // 경계를 휠에서 빼서 대비는 회피 → Rogue로
            t[(PingType.Guard, PingTargetKind.Ally)] = new PingRule
            {
                PlayerLine = "{0} 지켜!",
                GuardBonus = 0.9f,
                Focus = PingFocus.Area,
                AreaRadius = 4f,
                FocusBonus = 0.6f,
                OthersOnly = true,
                End = PingEnd.TargetSafe,
                Hold = 3f,
                Duration = 7f,
                Replies = new[] { "지킨다!", "지킬게!", "지킬게." },
            };
            t[(PingType.Guard, PingTargetKind.Self)] = new PingRule
            {
                PlayerLine = "나 지켜!",
                GuardBonus = 0.9f,
                Focus = PingFocus.Area,
                AreaRadius = 4f,
                FocusBonus = 0.6f,
                End = PingEnd.TargetSafe,
                Hold = 3f,
                Duration = 7f,
                Replies = new[] { "옆에 있을게!", "붙는 놈들 떼줄게!", "지킬게." },
            };
            t[(PingType.Guard, PingTargetKind.Gimmick)] = new PingRule
            {
                PlayerLine = "{0} 지켜!",
                Anchor = PingAnchor.Point,
                AnchorBonus = 0.9f,
                Leash = 6f,
                ShowArea = true,
                Focus = PingFocus.Area,
                AreaRadius = 6f,
                FocusBonus = 0.6f,
                Hold = 3f,
                Duration = 10f,
                Replies = new[] { "맡겨라!", "여기 맡을게!", "지킬게." },
            };

            return t;
        }
    }
}
