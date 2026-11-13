using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 머리 위 말풍선. 말하는 쪽은 Say만 부르고, 실제로 말하는 순간 공통 이벤트 GameEvents.Spoke를 올린다.
    /// 화면 표시(SpeechBubbleView 등)는 Spoke를 구독해서 Show로 이 목록에 넣고 그린다 (공통 인터페이스 13장).
    /// 시간은 실제 시간으로 센다 (핑 휠의 0.3배 슬로우와 무관하게 읽을 수 있게).
    /// </summary>
    public static class SpeechBubbles
    {
        public sealed class Bubble
        {
            public Transform Anchor;
            public string Text;
            public SpeechKind Kind;
            public Color Tint;
            public float ShowAt;
            public float HideAt;
        }

        private sealed class Pending
        {
            public Transform Anchor;
            public string Text;
            public SpeechKind Kind;
            public float SayAt;
        }

        private static readonly List<Bubble> Shown = new List<Bubble>();
        private static readonly List<Pending> Waiting = new List<Pending>();

        public static IReadOnlyList<Bubble> Bubbles => Shown;

        /// <summary>
        /// anchor가 말한다. delay초 뒤(실제 시간)에 GameEvents.Spoke를 올린다.
        /// 같은 대상이 아직 말하지 않은 이전 말은 새 말로 대체된다.
        /// </summary>
        public static void Say(Transform anchor, string text, SpeechKind kind, float delay = 0f)
        {
            if (anchor == null || string.IsNullOrEmpty(text))
                return;

            Waiting.RemoveAll(p => p.Anchor == anchor);
            if (delay <= 0f)
            {
                GameEvents.RaiseSpoke(anchor.gameObject, kind, text);
                return;
            }

            Waiting.Add(new Pending { Anchor = anchor, Text = text, Kind = kind, SayAt = Time.unscaledTime + delay });
        }

        /// <summary>Spoke를 받은 화면 쪽이 부른다. 같은 대상의 이전 말풍선은 대체된다.</summary>
        public static void Show(Transform anchor, string text, SpeechKind kind, Color tint)
        {
            if (anchor == null || string.IsNullOrEmpty(text))
                return;

            float now = Time.unscaledTime;
            Shown.RemoveAll(b => b.Anchor == anchor);
            Shown.Add(new Bubble
            {
                Anchor = anchor,
                Text = text,
                Kind = kind,
                Tint = tint,
                ShowAt = now,
                HideAt = now + SecondsFor(kind),
            });
        }

        /// <summary>미뤄 둔 말을 내보내고 시간이 지난 말풍선을 지운다. 핑 시스템이 매 프레임 부른다.</summary>
        public static void Tick()
        {
            float now = Time.unscaledTime;
            for (int i = Waiting.Count - 1; i >= 0; i--)
            {
                Pending pending = Waiting[i];
                if (pending.Anchor == null)
                {
                    Waiting.RemoveAt(i);
                    continue;
                }

                if (now >= pending.SayAt)
                {
                    Waiting.RemoveAt(i);
                    GameEvents.RaiseSpoke(pending.Anchor.gameObject, pending.Kind, pending.Text);
                }
            }

            Shown.RemoveAll(b => b.Anchor == null || now >= b.HideAt);
        }

        public static void Clear()
        {
            Shown.Clear();
            Waiting.Clear();
        }

        /// <summary>종류별 표시 시간 (초, 실제 시간).</summary>
        public static float SecondsFor(SpeechKind kind)
        {
            switch (kind)
            {
                case SpeechKind.Player: return 1.5f;
                case SpeechKind.Done: return 1.2f;
                case SpeechKind.Alert: return 1.6f;
                default: return 1.4f;
            }
        }

        public static Color DefaultTint(SpeechKind kind)
        {
            switch (kind)
            {
                case SpeechKind.Hold: return new Color(1f, 0.85f, 0.3f);
                case SpeechKind.Unable:
                case SpeechKind.Question: return new Color(0.65f, 0.65f, 0.65f);
                case SpeechKind.Alert: return new Color(1f, 0.6f, 0.25f);
                default: return Color.white;
            }
        }
    }
}
