using UnityEngine;

namespace BoneBreaker
{
    // 핑 종류(PingType)는 공통 열거형(Common/Enums.cs)을 쓴다: Attack, Move, Defend, Avoid

    /// <summary>행동 핑은 동시에 1개(마지막 것), 구역 핑은 최대 2개까지 함께 적용된다.</summary>
    public enum PingCategory
    {
        Action = 0,
        Area = 1,
    }

    /// <summary>핑이 찍힌 대상의 종류. 같은 핑도 대상에 따라 뜻이 다르다 (기획 정리 4.2).</summary>
    public enum PingTargetKind
    {
        Ground = 0,
        Minion = 1,
        Brute = 2,
        Rogue = 3,
        Ally = 4,
        Self = 5,
        Gimmick = 6,
    }

    /// <summary>핑을 받을 수 있는 대상(적, 동료, 기믹). 플레이어 자신은 Party.Player로 판정한다.</summary>
    public interface IPingTarget
    {
        PingTargetKind PingKind { get; }
        string PingName { get; }
        bool IsPingAlive { get; }
        Transform PingTransform { get; }
    }

    public static class PingNames
    {
        public static string Of(PingType type)
        {
            switch (type)
            {
                case PingType.Attack: return "공격";
                case PingType.Avoid: return "회피";
                case PingType.Move: return "이동";
                case PingType.Defend: return "방어";
                default: return type.ToString();
            }
        }

        public static PingCategory CategoryOf(PingType type)
        {
            return type == PingType.Avoid ? PingCategory.Area : PingCategory.Action;
        }

        public static Color ColorOf(PingType type)
        {
            switch (type)
            {
                case PingType.Attack: return new Color(1f, 0.85f, 0.2f);
                case PingType.Avoid: return new Color(1f, 0.3f, 0.25f);
                case PingType.Move: return new Color(0.35f, 0.6f, 1f);
                case PingType.Defend: return new Color(0.35f, 0.9f, 0.45f);
                default: return Color.white;
            }
        }
    }
}
