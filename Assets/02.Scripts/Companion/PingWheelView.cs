using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 핑 휠 그리기 (OnGUI, PingInput이 부른다).
    /// 원형 휠을 4조각으로 나누고 마우스 방향 조각을 핑 색으로 밝힌다. 가운데는 취소, 가운데에서 커서까지 선을 긋는다.
    /// 텍스처는 처음 한 번 코드로 굽는다 (프로토타입용. 정식 UI는 전술 휠 UI 작업을 대체할 때 UGUI로 만든다).
    /// </summary>
    public sealed class PingWheelView
    {
        public const float OuterRadius = 112f;
        public const float InnerRadius = 40f;   // PingInput 데드존과 같게

        private const float IconRadius = 76f;
        private const float IconSize = 40f;
        private const float OpenSeconds = 0.08f;
        private const int WheelTexSize = 256;
        private const float WheelTexOuter = 120f;   // 텍스처 안에서 바깥 반지름 (가장자리 여유 8px)
        private const int IconTexSize = 64;

        // 휠 위치 순서: 왼쪽, 위, 오른쪽, 아래
        private static readonly PingType[] Slots = { PingType.Attack, PingType.Avoid, PingType.Move, PingType.Defend };
        private static readonly float[] SlotAngles = { 180f, 90f, 0f, 270f };   // 텍스처 기준 (위가 +y)
        private static readonly Vector2[] SlotDirections = { Vector2.left, Vector2.down, Vector2.right, Vector2.up };   // GUI 기준 (아래가 +y)

        private static readonly Color BaseColor = new Color(0.11f, 0.10f, 0.10f, 0.85f);   // HUD 칸 안쪽과 같은 따뜻한 어두운 돌색 (차가운 파랑에서 바꿈)

        private static Texture2D[] _wedgeFill;
        private static Texture2D[] _wedgeEdge;
        private static Texture2D _centerFill;
        private static Texture2D _centerEdge;
        private static Texture2D[] _icons;
        private static Texture2D _cancelIcon;
        private static GUIStyle _label;

        /// <param name="center">휠 가운데 (GUI 좌표)</param>
        /// <param name="mouse">커서 (GUI 좌표)</param>
        /// <param name="hovered">고른 핑. null이면 가운데 = 취소</param>
        /// <param name="sinceShown">휠이 뜬 뒤 지난 실제 시간</param>
        public void Draw(Vector2 center, Vector2 mouse, PingType? hovered, float sinceShown)
        {
            EnsureAssets();

            // 화면 높이 1080 기준으로 크기를 맞춘다 (다른 HUD처럼 해상도에 따라 같은 비율). 휠 가운데를 기준으로 키운다
            Matrix4x4 previousMatrix = GUI.matrix;
            float uiScale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one) * Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1f))
                * Matrix4x4.TRS(-center, Quaternion.identity, Vector3.one) * previousMatrix;
            mouse = center + (mouse - center) / Mathf.Max(0.01f, uiScale);

            float t = Mathf.Clamp01(sinceShown / OpenSeconds);
            float scale = Mathf.Lerp(0.82f, 1f, t * t * (3f - 2f * t));
            float fade = Mathf.Lerp(0.3f, 1f, t);
            Color previous = GUI.color;

            // 조각
            for (int i = 0; i < Slots.Length; i++)
            {
                bool on = hovered.HasValue && hovered.Value == Slots[i];
                Color tint = PingNames.ColorOf(Slots[i]);
                Rect rect = WheelRect(center, scale * (on ? 1.06f : 1f));

                GUI.color = on ? WithAlpha(tint, 0.62f * fade) : WithAlpha(BaseColor, BaseColor.a * fade);
                GUI.DrawTexture(rect, _wedgeFill[i]);
                GUI.color = WithAlpha(tint, (on ? 1f : 0.35f) * fade);
                GUI.DrawTexture(rect, _wedgeEdge[i]);
            }

            // 가운데 (취소)
            bool cancel = !hovered.HasValue;
            Rect wheel = WheelRect(center, scale);
            GUI.color = WithAlpha(BaseColor, BaseColor.a * fade);
            GUI.DrawTexture(wheel, _centerFill);
            GUI.color = new Color(1f, 1f, 1f, (cancel ? 0.6f : 0.2f) * fade);
            GUI.DrawTexture(wheel, _centerEdge);

            // 가운데에서 커서까지 선
            Vector2 toMouse = mouse - center;
            if (toMouse.magnitude > InnerRadius * 0.5f)
            {
                Vector2 end = center + Vector2.ClampMagnitude(toMouse, OuterRadius * scale);
                Color lineColor = hovered.HasValue ? PingNames.ColorOf(hovered.Value) : Color.white;
                DrawLine(center, end, 2f, WithAlpha(lineColor, 0.75f * fade));
            }

            // 아이콘
            for (int i = 0; i < Slots.Length; i++)
            {
                bool on = hovered.HasValue && hovered.Value == Slots[i];
                float size = IconSize * scale * (on ? 1.18f : 1f);
                Vector2 position = center + SlotDirections[i] * IconRadius * scale * (on ? 1.06f : 1f);
                GUI.color = on ? WithAlpha(Color.white, fade) : WithAlpha(Color.Lerp(PingNames.ColorOf(Slots[i]), Color.white, 0.25f), 0.8f * fade);
                GUI.DrawTexture(new Rect(position.x - size * 0.5f, position.y - size * 0.5f, size, size), _icons[i]);
            }

            float cancelSize = 26f * scale;
            GUI.color = new Color(1f, 1f, 1f, (cancel ? 0.9f : 0.3f) * fade);
            GUI.DrawTexture(new Rect(center.x - cancelSize * 0.5f, center.y - cancelSize * 0.5f, cancelSize, cancelSize), _cancelIcon);

            // 고른 핑 이름
            string text = hovered.HasValue ? PingNames.Of(hovered.Value) : "취소";
            Color textColor = hovered.HasValue ? PingNames.ColorOf(hovered.Value) : new Color(0.85f, 0.85f, 0.85f);
            var labelRect = new Rect(center.x - 80f, center.y + OuterRadius * scale + 6f, 160f, 26f);
            GUI.color = new Color(0f, 0f, 0f, 0.8f * fade);
            GUI.Label(new Rect(labelRect.x + 1.5f, labelRect.y + 1.5f, labelRect.width, labelRect.height), text, _label);
            GUI.color = WithAlpha(textColor, fade);
            GUI.Label(labelRect, text, _label);

            GUI.color = previous;
            GUI.matrix = previousMatrix;
        }

        private static Rect WheelRect(Vector2 center, float scale)
        {
            float half = WheelTexSize * 0.5f * (OuterRadius / WheelTexOuter) * scale;
            return new Rect(center.x - half, center.y - half, half * 2f, half * 2f);
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private static void DrawLine(Vector2 from, Vector2 to, float width, Color color)
        {
            Vector2 delta = to - from;
            float length = delta.magnitude;
            if (length < 1f)
                return;

            Matrix4x4 matrix = GUI.matrix;
            GUI.color = color;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, from);
            GUI.DrawTexture(new Rect(from.x, from.y - width * 0.5f, length, width), Texture2D.whiteTexture);
            GUI.matrix = matrix;
        }

        // ---------------------------------------------------------------- 텍스처 굽기 (SDF)

        private delegate float Sdf(Vector2 p);

        private static void EnsureAssets()
        {
            if (_label == null)
            {
                _label = new GUIStyle(GUI.skin.label) { font = UIKit.Font, fontSize = 19, fontStyle = UIKit.Style(FontStyle.Bold), alignment = TextAnchor.MiddleCenter };
                _label.normal.textColor = Color.white;
            }

            if (_wedgeFill != null && _wedgeFill[0] != null)
                return;

            float scale = WheelTexOuter / OuterRadius;
            float wedgeInner = (InnerRadius + 4f) * scale;
            float centerRadius = (InnerRadius - 2f) * scale;
            const float gap = 5f;

            _wedgeFill = new Texture2D[Slots.Length];
            _wedgeEdge = new Texture2D[Slots.Length];
            for (int i = 0; i < Slots.Length; i++)
            {
                float angle = SlotAngles[i];
                _wedgeFill[i] = Bake(WheelTexSize, p => Wedge(p, angle, wedgeInner, WheelTexOuter, gap));
                _wedgeEdge[i] = Bake(WheelTexSize, p => Mathf.Abs(Wedge(p, angle, wedgeInner, WheelTexOuter, gap)) - 1.3f);
            }

            _centerFill = Bake(WheelTexSize, p => p.magnitude - centerRadius);
            _centerEdge = Bake(WheelTexSize, p => Mathf.Abs(p.magnitude - centerRadius) - 1.2f);

            _icons = new Texture2D[Slots.Length];
            for (int i = 0; i < Slots.Length; i++)
                _icons[i] = BakeIcon(IconOf(Slots[i]));

            _cancelIcon = BakeIcon(q => Mathf.Min(
                Segment(q, new Vector2(18f, 18f), new Vector2(46f, 46f), 4f),
                Segment(q, new Vector2(46f, 18f), new Vector2(18f, 46f), 4f)));
        }

        /// <summary>아이콘은 0~64 좌표(왼쪽 아래 0)로 그린다.</summary>
        private static Sdf IconOf(PingType type)
        {
            switch (type)
            {
                case PingType.Attack:   // 교차한 두 칼
                    return q => Mathf.Min(
                        Mathf.Min(Segment(q, new Vector2(16f, 16f), new Vector2(50f, 50f), 3f),
                                  Segment(q, new Vector2(48f, 16f), new Vector2(14f, 50f), 3f)),
                        Mathf.Min(
                            Mathf.Min(Segment(q, new Vector2(16f, 28f), new Vector2(28f, 16f), 2.5f),
                                      Segment(q, new Vector2(36f, 16f), new Vector2(48f, 28f), 2.5f)),
                            Mathf.Min(Circle(q, new Vector2(13f, 13f), 3.5f), Circle(q, new Vector2(51f, 13f), 3.5f))));

                case PingType.Avoid:    // 경고 삼각형
                    return q => Mathf.Min(
                        Mathf.Abs(Triangle(q, new Vector2(32f, 58f), new Vector2(6f, 10f), new Vector2(58f, 10f))) - 2.8f,
                        Mathf.Min(Segment(q, new Vector2(32f, 44f), new Vector2(32f, 28f), 3.5f), Circle(q, new Vector2(32f, 19f), 3.8f)));

                case PingType.Move:     // 깃발
                    return q => Mathf.Min(
                        Segment(q, new Vector2(18f, 7f), new Vector2(18f, 58f), 3f),
                        Triangle(q, new Vector2(20f, 58f), new Vector2(20f, 31f), new Vector2(55f, 44.5f)));

                case PingType.Defend:   // 방패
                    return q =>
                    {
                        float shield = Mathf.Min(
                            Box(q, new Vector2(32f, 45f), new Vector2(19f, 12f), 3f),
                            Triangle(q, new Vector2(13f, 36f), new Vector2(51f, 36f), new Vector2(32f, 5f)));
                        return Mathf.Min(Mathf.Abs(shield) - 3f, Segment(q, new Vector2(32f, 49f), new Vector2(32f, 18f), 2.5f));
                    };

                default:
                    return q => Circle(q, new Vector2(32f, 32f), 10f);
            }
        }

        private static Texture2D BakeIcon(Sdf icon)
        {
            float half = IconTexSize * 0.5f;
            return Bake(IconTexSize, p => icon(p + new Vector2(half, half)));
        }

        /// <param name="sdf">텍스처 가운데 기준 좌표(픽셀)에서 모양까지의 부호 있는 거리. 안쪽이 음수</param>
        private static Texture2D Bake(int size, Sdf sdf)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };

            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float alpha = Mathf.Clamp01(0.5f - sdf(new Vector2(x + 0.5f - half, y + 0.5f - half)));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static float Wedge(Vector2 p, float centerDegrees, float innerRadius, float outerRadius, float gap)
        {
            float radius = p.magnitude;
            float ring = Mathf.Max(radius - outerRadius, innerRadius - radius);
            float angle = Mathf.Abs(Mathf.DeltaAngle(centerDegrees, Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg));
            float side = (angle - 45f) * Mathf.Deg2Rad * Mathf.Max(radius, 1f) + gap * 0.5f;
            return Mathf.Max(ring, side);
        }

        private static float Circle(Vector2 p, Vector2 center, float radius)
        {
            return (p - center).magnitude - radius;
        }

        private static float Segment(Vector2 p, Vector2 a, Vector2 b, float radius)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude - radius;
        }

        private static float Box(Vector2 p, Vector2 center, Vector2 halfSize, float round)
        {
            Vector2 d = new Vector2(Mathf.Abs(p.x - center.x), Mathf.Abs(p.y - center.y)) - halfSize + Vector2.one * round;
            return new Vector2(Mathf.Max(d.x, 0f), Mathf.Max(d.y, 0f)).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0f) - round;
        }

        private static float Triangle(Vector2 p, Vector2 p0, Vector2 p1, Vector2 p2)
        {
            Vector2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2;
            Vector2 v0 = p - p0, v1 = p - p1, v2 = p - p2;
            Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
            Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
            Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));
            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            var d = Vector2.Min(Vector2.Min(
                    new Vector2(pq0.sqrMagnitude, s * (v0.x * e0.y - v0.y * e0.x)),
                    new Vector2(pq1.sqrMagnitude, s * (v1.x * e1.y - v1.y * e1.x))),
                new Vector2(pq2.sqrMagnitude, s * (v2.x * e2.y - v2.y * e2.x)));
            return -Mathf.Sqrt(d.x) * Mathf.Sign(d.y);
        }
    }
}
