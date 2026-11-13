using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>동료 대답 종류 (기획 정리 4.3).</summary>
    public enum BubbleKind
    {
        Accept = 0,      // 수락 (흰색)
        Adapted = 1,     // 방식 바꿔 수락 (흰색)
        Hold = 2,        // 보류 (노란색)
        Unable = 3,      // 불가 (회색)
        Question = 4,    // 의미 없음 (회색)
        Done = 5,        // 완료 (작은 흰색)
        Alert = 6,       // 상황 알림 (주황색)
        Player = 7,      // 플레이어 말풍선 (핑 색)
    }

    /// <summary>
    /// 머리 위 말풍선. 화면 표시는 SpeechBubbleView가 맡고, 누구든 Say만 부르면 된다.
    /// 시간은 실제 시간으로 센다 (핑 휠의 0.3배 슬로우와 무관하게 읽을 수 있게).
    /// </summary>
    public static class SpeechBubbles
    {
        public sealed class Bubble
        {
            public Transform Anchor;
            public string Text;
            public BubbleKind Kind;
            public Color Tint;
            public float ShowAt;
            public float HideAt;
        }

        private static readonly List<Bubble> Shown = new List<Bubble>();

        public static IReadOnlyList<Bubble> Bubbles => Shown;

        /// <summary>anchor 머리 위에 말풍선을 띄운다. 같은 대상의 이전 말풍선은 대체된다.</summary>
        public static void Say(Transform anchor, string text, BubbleKind kind, float delay = 0f, float seconds = 1.4f, Color? tint = null)
        {
            if (anchor == null || string.IsNullOrEmpty(text))
                return;

            float now = Time.unscaledTime;
            Shown.RemoveAll(b => b.Anchor == anchor && b.ShowAt <= now + delay);
            Shown.Add(new Bubble
            {
                Anchor = anchor,
                Text = text,
                Kind = kind,
                Tint = tint ?? DefaultTint(kind),
                ShowAt = now + delay,
                HideAt = now + delay + seconds,
            });
        }

        public static void Tick()
        {
            float now = Time.unscaledTime;
            Shown.RemoveAll(b => b.Anchor == null || now >= b.HideAt);
        }

        public static void Clear()
        {
            Shown.Clear();
        }

        public static Color DefaultTint(BubbleKind kind)
        {
            switch (kind)
            {
                case BubbleKind.Hold: return new Color(1f, 0.85f, 0.3f);
                case BubbleKind.Unable:
                case BubbleKind.Question: return new Color(0.65f, 0.65f, 0.65f);
                case BubbleKind.Alert: return new Color(1f, 0.6f, 0.25f);
                default: return Color.white;
            }
        }
    }
}
