using UnityEngine;

namespace BoneBreaker
{
    /// <summary>핑 종류. 휠에는 4종(왼쪽 공격, 위 회피, 오른쪽 이동, 아래 방어)이 있고 가운데는 취소다.</summary>
    public enum PingType
    {
        Engage = 0,  // 공격 (왼쪽, G 톡)
        Watch = 1,   // 경계: 휠에서 뺐다 (뜻이 방어·회피와 겹침). 값은 지우지 않고 둔다
        Avoid = 2,   // 회피 (위)
        Rally = 3,   // 이동 (오른쪽)
        Guard = 4,   // 방어 (아래)
    }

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
                case PingType.Engage: return "공격";
                case PingType.Watch: return "경계";
                case PingType.Avoid: return "회피";
                case PingType.Rally: return "이동";
                case PingType.Guard: return "방어";
                default: return type.ToString();
            }
        }

        public static PingCategory CategoryOf(PingType type)
        {
            return type == PingType.Watch || type == PingType.Avoid ? PingCategory.Area : PingCategory.Action;
        }

        public static Color ColorOf(PingType type)
        {
            switch (type)
            {
                case PingType.Engage: return new Color(1f, 0.85f, 0.2f);
                case PingType.Watch: return new Color(0.95f, 0.95f, 0.95f);
                case PingType.Avoid: return new Color(1f, 0.3f, 0.25f);
                case PingType.Rally: return new Color(0.35f, 0.6f, 1f);
                case PingType.Guard: return new Color(0.35f, 0.9f, 0.45f);
                default: return Color.white;
            }
        }
    }
}
