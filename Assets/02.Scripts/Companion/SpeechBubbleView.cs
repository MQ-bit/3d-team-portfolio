using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 머리 위 말풍선 UI (JU31-2, 프로토타입은 IMGUI). 씬에 하나 둔다.
    /// 공통 이벤트 GameEvents.Spoke를 구독해서 그린다. 플레이어가 핑을 찍으며 하는 말은 그 핑 색으로 칠한다.
    /// </summary>
    public class SpeechBubbleView : MonoBehaviour
    {
        [SerializeField] private float _headHeight = 2.4f;

        private GUIStyle _style;
        private PingType? _lastPingType;
        private int _lastPingFrame = -1;

        private void OnEnable()
        {
            GameEvents.Spoke += OnSpoke;
            GameEvents.PingIssued += OnPingIssued;
        }

        private void OnDisable()
        {
            GameEvents.Spoke -= OnSpoke;
            GameEvents.PingIssued -= OnPingIssued;
        }

        // 핑 시스템은 핑을 올린 직후(같은 프레임) 플레이어 말을 올린다. 그 말을 핑 색으로 칠하려고 마지막 핑 종류를 기억한다
        private void OnPingIssued(PingInfo ping)
        {
            _lastPingType = ping.Type;
            _lastPingFrame = Time.frameCount;
        }

        private void OnSpoke(GameObject speaker, SpeechKind kind, string text)
        {
            if (speaker == null)
                return;

            // 같은 프레임에 핑이 올라왔을 때만 핑 색. 숫자 키 지시(JU30)처럼 핑 없는 플레이어 말은 기본색
            Color tint = kind == SpeechKind.Player && _lastPingType.HasValue && _lastPingFrame == Time.frameCount
                ? PingNames.ColorOf(_lastPingType.Value)
                : SpeechBubbles.DefaultTint(kind);
            SpeechBubbles.Show(speaker.transform, text, kind, tint);
        }

        private void OnGUI()
        {
            Camera cam = Camera.main;
            if (cam == null)
                return;

            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.box)
                {
                    fontSize = 16,
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = false,
                    padding = new RectOffset(10, 10, 5, 5),
                };
                _style.normal.textColor = Color.black;
                _style.normal.background = Texture2D.whiteTexture;
            }

            // 1) 각 말풍선의 원래 자리(머리 위)를 계산한다
            float now = Time.unscaledTime;
            _layout.Clear();
            foreach (SpeechBubbles.Bubble bubble in SpeechBubbles.Bubbles)
            {
                if (bubble.Anchor == null || now < bubble.ShowAt)
                    continue;

                Vector3 screen = cam.WorldToScreenPoint(bubble.Anchor.position + Vector3.up * _headHeight);
                if (screen.z < 0f)
                    continue;

                bool small = bubble.Kind == SpeechKind.Done;
                _style.fontSize = small ? 13 : 16;
                var content = new GUIContent(bubble.Text);
                Vector2 size = _style.CalcSize(content);
                var head = new Vector2(screen.x, Screen.height - screen.y);
                _layout.Add(new Placed
                {
                    Bubble = bubble,
                    Content = content,
                    Small = small,
                    Head = head,
                    Rect = new Rect(head.x - size.x * 0.5f, head.y - size.y, size.x, size.y),
                });
            }

            // 2) 겹치면 위로 쌓는다. 플레이어 말풍선이 제자리, 그다음 먼저 뜬 순서
            _layout.Sort((a, b) =>
            {
                int player = (b.Bubble.Kind == SpeechKind.Player).CompareTo(a.Bubble.Kind == SpeechKind.Player);
                return player != 0 ? player : a.Bubble.ShowAt.CompareTo(b.Bubble.ShowAt);
            });

            for (int i = 0; i < _layout.Count; i++)
            {
                Placed current = _layout[i];
                for (int guard = 0; guard < 8; guard++)
                {
                    bool overlapped = false;
                    for (int j = 0; j < i; j++)
                    {
                        Rect other = _layout[j].Rect;
                        if (!current.Rect.Overlaps(other))
                            continue;

                        current.Rect.y = other.y - current.Rect.height - BubbleGap;
                        overlapped = true;
                    }

                    if (!overlapped)
                        break;
                }

                _layout[i] = current;
            }

            // 3) 그리기. 밀려난 말풍선은 머리까지 가는 짧은 선으로 누구 말인지 보여 준다
            foreach (Placed placed in _layout)
            {
                _style.fontSize = placed.Small ? 13 : 16;
                Color previous = GUI.backgroundColor;
                Color previousColor = GUI.color;
                float drop = placed.Head.y - placed.Rect.yMax;
                if (drop > 2f)
                {
                    GUI.color = new Color(placed.Bubble.Tint.r, placed.Bubble.Tint.g, placed.Bubble.Tint.b, 0.8f);
                    GUI.DrawTexture(new Rect(placed.Head.x - 1f, placed.Rect.yMax, 2f, drop), Texture2D.whiteTexture);
                    GUI.color = previousColor;
                }

                GUI.backgroundColor = placed.Bubble.Tint;
                GUI.Box(placed.Rect, placed.Content, _style);
                GUI.backgroundColor = previous;
            }
        }

        private const float BubbleGap = 3f;

        private struct Placed
        {
            public SpeechBubbles.Bubble Bubble;
            public GUIContent Content;
            public bool Small;
            public Vector2 Head;
            public Rect Rect;
        }

        private readonly System.Collections.Generic.List<Placed> _layout = new System.Collections.Generic.List<Placed>();
    }
}
