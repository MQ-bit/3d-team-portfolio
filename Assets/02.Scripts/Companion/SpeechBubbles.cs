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
    /// 11/29 (송재현): 말하던 대상이 말하는 도중 쓰러지거나(체력 0) 사라지면(꺼짐·풀 반납·파괴) 말풍선은 그 자리에 멈춰 짧게 사라진다
    /// (시체를 따라가거나 풀 자리로 튀지 않게). 아직 말하지 않은 말은 버린다.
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
            /// <summary>말하는 대상의 체력 (쓰러졌는지 본다, 없으면 null).</summary>
            public IDamageable Health;
            /// <summary>말하는 대상의 마지막 자리. 대상이 쓰러지거나 사라지면 이 자리에 멈춘다.</summary>
            public Vector3 LastPosition;
            /// <summary>대상이 쓰러지거나 사라져 사라지는 중.</summary>
            public bool Ended;
            /// <summary>말을 시작할 때 살아 있었는지 (쓰러지며 외친 말은 쓰러진 뒤에도 끝까지 보인다).</summary>
            public bool StartedAlive;

            /// <summary>말풍선을 띄울 자리 (사라지는 중이면 멈춘 자리).</summary>
            public Vector3 Position => !Ended && Anchor != null ? Anchor.position : LastPosition;
        }

        // 말하던 대상이 쓰러지거나 사라지면 말풍선이 이만큼 뒤 사라진다 (실제 시간, 연출 값)
        private const float EndedFadeSeconds = 0.3f;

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
                Health = anchor.GetComponentInParent<IDamageable>(),
                LastPosition = anchor.position,
                StartedAlive = !IsDown(anchor.GetComponentInParent<IDamageable>()),
            });
        }

        /// <summary>미뤄 둔 말을 내보내고 시간이 지난 말풍선을 지운다. 핑 시스템이 매 프레임 부른다.</summary>
        public static void Tick()
        {
            float now = Time.unscaledTime;
            for (int i = Waiting.Count - 1; i >= 0; i--)
            {
                Pending pending = Waiting[i];
                if (pending.Anchor == null || !pending.Anchor.gameObject.activeInHierarchy || IsDown(pending.Anchor.GetComponentInParent<IDamageable>()))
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

            foreach (Bubble bubble in Shown)
            {
                if (bubble.Ended)
                {
                    continue;
                }

                bool gone = bubble.Anchor == null || !bubble.Anchor.gameObject.activeInHierarchy || (bubble.StartedAlive && IsDown(bubble.Health));
                if (gone)
                {
                    // 그 자리에 멈춰 짧게 사라진다
                    bubble.Ended = true;
                    bubble.HideAt = Mathf.Min(bubble.HideAt, now + EndedFadeSeconds);
                }
                else
                {
                    bubble.LastPosition = bubble.Anchor.position;
                }
            }

            Shown.RemoveAll(b => now >= b.HideAt);
        }

        private static bool IsDown(IDamageable health)
        {
            return health is Object unityObject ? unityObject != null && !health.IsAlive : health != null && !health.IsAlive;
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
