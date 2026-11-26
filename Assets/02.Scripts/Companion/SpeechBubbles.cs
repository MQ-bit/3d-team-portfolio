using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 머리 위 말풍선. 말하는 쪽은 Say만 부르고, 실제로 말하는 순간 공통 이벤트 GameEvents.Spoke를 올린다.
    /// 화면 표시(SpeechBubbleView 등)는 Spoke를 구독해서 Show로 이 목록에 넣고 그린다 (공통 인터페이스 13장).
    /// 시간은 실제 시간으로 센다 (핑 휠의 0.3배 슬로우와 무관하게 읽을 수 있게).
    /// 말하는 대상마다 모양(SpeakerStyle)을 정해 둘 수 있다 (11/26): 테두리 색·초상화·화면 밖이면 가장자리에 붙이기·표시 시간.
    /// 감옥에 갇힌 동료가 구출을 부르는 말(RescueMarkers)이 쓴다. 정해 두지 않은 대상은 말 종류별 기본 모양.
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
            /// <summary>말풍선 왼쪽에 넣을 초상화 (없으면 null).</summary>
            public Sprite Portrait;
            /// <summary>말하는 대상이 화면 밖이면 화면 가장자리(그쪽 방향)에 붙여 보여 준다.</summary>
            public bool PinToEdge;
        }

        /// <summary>말하는 대상의 말풍선 모양.</summary>
        public struct SpeakerStyle
        {
            public Color Tint;
            public Sprite Portrait;
            public bool PinToEdge;
            /// <summary>표시 시간 (초, 실제 시간). 0이면 말 종류별 기본.</summary>
            public float Seconds;
        }

        private static readonly Dictionary<Transform, SpeakerStyle> Styles = new Dictionary<Transform, SpeakerStyle>();

        /// <summary>이 대상이 하는 말의 모양을 정한다 (ClearStyle 전까지 유지).</summary>
        public static void SetStyle(Transform speaker, SpeakerStyle style)
        {
            if (speaker != null)
                Styles[speaker] = style;
        }

        public static void ClearStyle(Transform speaker)
        {
            if (speaker != null)
                Styles.Remove(speaker);
        }

        public static bool TryGetStyle(Transform speaker, out SpeakerStyle style)
        {
            style = default;
            return speaker != null && Styles.TryGetValue(speaker, out style);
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
            bool styled = Styles.TryGetValue(anchor, out SpeakerStyle style);
            Shown.RemoveAll(b => b.Anchor == anchor);
            Shown.Add(new Bubble
            {
                Anchor = anchor,
                Text = text,
                Kind = kind,
                Tint = styled ? style.Tint : tint,
                ShowAt = now,
                HideAt = now + (styled && style.Seconds > 0f ? style.Seconds : SecondsFor(kind)),
                Portrait = styled ? style.Portrait : null,
                PinToEdge = styled && style.PinToEdge,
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
            Styles.Clear();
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
