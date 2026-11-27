using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 핑 버프를 받을 수 있는 공간을 바닥에 옅게 보여 준다 (동료가 있을 때만). 판정은 PingBuffs가 하고, 여기는 그리기만 한다.
    /// 모든 공간은 핑을 찍은 땅 자리(Ping.Point)에 고정한다. 대상(적·동료)에 붙은 핑이라도 대상을 따라다니지 않는다.
    /// - 방어 핑: 버프 반경의 옅은 원판 + 테두리, 가장자리에서 안쪽으로 모이는 물결 (안에 있으면 받는 피해 감소)
    /// - 위험 핑: 버프 범위(AvoidRange)의 옅은 원판, 가운데에서 바깥으로 퍼지는 물결 (멀어지면 빨라짐)
    /// - 공격 핑: 무리 반경의 옅은 원판 + 테두리 (안의 적이 받는 피해 증가)
    /// - 이동 핑: 도착 반경(MoveArriveDistance)의 옅은 원판 + 테두리, 핑으로 모이는 물결, 플레이어에서 핑까지 옅은 안내 선 (핑 쪽으로 가면 빨라짐)
    /// 핑이 약해질수록(Strength) 함께 옅어진다. 반경은 PingBuffData(가안)에서 읽고, 색·투명도·물결 속도는 연출 파라미터.
    /// </summary>
    public sealed class PingBuffZones : MonoBehaviour
    {
        private const int Segments = 48;
        private const float GroundOffset = 0.15f;      // 연출값: 울퉁불퉁한 바닥 타일과 겹쳐 줄무늬가 생기지 않게 띄운다
        private const float DiscCenterAlpha = 0.03f;   // 연출값: 원판 가운데 투명도
        private const float DiscEdgeAlpha = 0.13f;     // 연출값: 원판 가장자리 투명도
        private const float OutlineAlpha = 0.35f;      // 연출값
        private const float RippleAlpha = 0.4f;        // 연출값
        private const float GuideAlpha = 0.3f;         // 연출값
        private const float RippleSeconds = 1.8f;      // 연출값: 물결 한 번의 길이
        private const float LineWidth = 0.05f;         // 연출값
        private const float MoveRippleRadius = 2.5f;   // 연출값: 이동 핑에 모이는 물결의 시작 반경
        private const float WideZoneFade = 0.45f;      // 연출값: 위험 핑(12m)처럼 넓은 공간은 방 전체가 물들지 않게 더 옅게

        private sealed class Zone
        {
            public GameObject Root;
            public Mesh Mesh;
            public Color[] Colors;
            public Transform Disc;
            public LineRenderer Outline;
            public LineRenderer Ripple;
            public LineRenderer Guide;
        }

        private PingBuffData _data;
        private Material _material;
        private readonly Dictionary<Ping, Zone> _zones = new Dictionary<Ping, Zone>();
        private readonly HashSet<Ping> _alive = new HashSet<Ping>();
        private readonly List<Ping> _gone = new List<Ping>();

        public void Init(PingBuffData data)
        {
            _data = data;
        }

        private void LateUpdate()
        {
            _alive.Clear();
            if (_data != null && PingBuffs.HasCompanion())
            {
                float now = Time.time;
                IReadOnlyList<Ping> pings = PingBoard.Active;
                for (int i = 0; i < pings.Count; i++)
                {
                    if (Draw(pings[i], now))
                    {
                        _alive.Add(pings[i]);
                    }
                }
            }

            _gone.Clear();
            foreach (Ping ping in _zones.Keys)
            {
                if (!_alive.Contains(ping))
                {
                    _gone.Add(ping);
                }
            }

            foreach (Ping ping in _gone)
            {
                Release(_zones[ping]);
                _zones.Remove(ping);
            }
        }

        private void OnDisable()
        {
            foreach (Zone zone in _zones.Values)
            {
                Release(zone);
            }

            _zones.Clear();
        }

        // 그릴 공간이 있으면 그리고 true
        private bool Draw(Ping ping, float now)
        {
            float radius;
            int rippleDirection;   // 1 = 바깥으로, -1 = 안으로
            bool outline = true;
            switch (ping.Type)
            {
                case PingType.Defend:
                    radius = ping.Rule.ShowArea && ping.Rule.Leash > 0f ? ping.Rule.Leash : _data.DefendRadius;
                    rippleDirection = -1;
                    break;
                case PingType.Avoid:
                    radius = _data.AvoidRange;
                    rippleDirection = 1;
                    outline = false;   // 12m는 넓어서 테두리 없이 옅게만
                    break;
                case PingType.Attack:
                    if (!IsEnemyOrGround(ping.Kind))
                    {
                        return false;
                    }

                    radius = _data.AttackGroupRadius;
                    rippleDirection = 0;
                    break;
                case PingType.Move:
                    radius = _data.MoveArriveDistance;
                    rippleDirection = -1;
                    break;
                default:
                    return false;
            }

            if (!_zones.TryGetValue(ping, out Zone zone))
            {
                zone = Create(ping.Type == PingType.Move);
                _zones[ping] = zone;
            }

            Color color = PingNames.ColorOf(ping.Type);
            float fade = Mathf.Lerp(0.4f, 1f, ping.Strength(now)) * (ping.Type == PingType.Avoid ? WideZoneFade : 1f);
            Vector3 center = ping.Point;   // 찍은 땅 자리에 고정 (대상을 따라가지 않는다)
            center.y += GroundOffset;

            zone.Disc.gameObject.SetActive(radius > 0f);
            if (radius > 0f)
            {
                zone.Disc.position = center;
                zone.Disc.localScale = new Vector3(radius, 1f, radius);
                SetDiscColor(zone, color, fade);
            }

            zone.Outline.enabled = outline && radius > 0f;
            if (zone.Outline.enabled)
            {
                SetCircle(zone.Outline, center, radius);
                SetAlpha(zone.Outline, color, OutlineAlpha * fade);
            }

            // 물결: 버프를 받는 방향으로 흐른다
            float rippleRadius = ping.Type == PingType.Move ? Mathf.Max(radius, MoveRippleRadius) : radius;
            zone.Ripple.enabled = rippleDirection != 0;
            if (zone.Ripple.enabled)
            {
                float t = Mathf.Repeat(now / RippleSeconds, 1f);
                float r = rippleDirection > 0 ? t * rippleRadius : (1f - t) * rippleRadius;
                SetCircle(zone.Ripple, center, Mathf.Max(r, 0.05f));
                SetAlpha(zone.Ripple, color, RippleAlpha * fade * Mathf.Sin(t * Mathf.PI));
            }

            if (zone.Guide != null)
            {
                bool show = Party.HasPlayer && !IsTargetPlayer(ping);
                zone.Guide.enabled = show;
                if (show)
                {
                    Vector3 from = Party.Player.Object.transform.position;
                    from.y = center.y;
                    zone.Guide.SetPosition(0, from);
                    zone.Guide.SetPosition(1, center);
                    Color start = color;
                    start.a = 0f;
                    Color end = color;
                    end.a = GuideAlpha * fade;
                    zone.Guide.startColor = start;
                    zone.Guide.endColor = end;
                }
            }

            return true;
        }

        private static bool IsTargetPlayer(Ping ping) =>
            ping.HasTarget && ping.Target.PingTransform != null && Party.HasPlayer && ping.Target.PingTransform.gameObject == Party.Player.Object;

        private static bool IsEnemyOrGround(PingTargetKind kind) =>
            kind == PingTargetKind.Ground || kind == PingTargetKind.Minion || kind == PingTargetKind.Brute || kind == PingTargetKind.Rogue;

        // ---------------------------------------------------------------- 만들기

        private Zone Create(bool guide)
        {
            var zone = new Zone { Root = new GameObject("PingBuffZone") };
            zone.Root.transform.SetParent(transform, false);

            var disc = new GameObject("Disc");
            disc.transform.SetParent(zone.Root.transform, false);
            zone.Disc = disc.transform;
            zone.Mesh = CreateDiscMesh(out zone.Colors);
            disc.AddComponent<MeshFilter>().sharedMesh = zone.Mesh;
            MeshRenderer renderer = disc.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = GetMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            zone.Outline = CreateLine(zone.Root, "Outline", true);
            zone.Ripple = CreateLine(zone.Root, "Ripple", true);
            if (guide)
            {
                zone.Guide = CreateLine(zone.Root, "Guide", false);
                zone.Guide.positionCount = 2;
            }

            return zone;
        }

        private static void Release(Zone zone)
        {
            if (zone.Root != null)
            {
                Destroy(zone.Root);
            }

            if (zone.Mesh != null)
            {
                Destroy(zone.Mesh);
            }
        }

        // 반지름 1인 원판. 가운데 정점 하나 + 둘레 Segments개. 색은 SetDiscColor가 칠한다
        private static Mesh CreateDiscMesh(out Color[] colors)
        {
            var vertices = new Vector3[Segments + 1];
            colors = new Color[Segments + 1];
            int[] triangles = new int[Segments * 3];
            vertices[0] = Vector3.zero;
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * Mathf.PI * 2f / Segments;
                vertices[i + 1] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = (i + 1) % Segments + 1;
                triangles[i * 3 + 2] = i + 1;
            }

            var mesh = new Mesh { name = "PingBuffZoneDisc" };
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void SetDiscColor(Zone zone, Color color, float fade)
        {
            Color center = color;
            center.a = DiscCenterAlpha * fade;
            Color edge = color;
            edge.a = DiscEdgeAlpha * fade;
            zone.Colors[0] = center;
            for (int i = 1; i < zone.Colors.Length; i++)
            {
                zone.Colors[i] = edge;
            }

            zone.Mesh.colors = zone.Colors;
        }

        private LineRenderer CreateLine(GameObject parent, string lineName, bool loop)
        {
            var go = new GameObject(lineName);
            go.transform.SetParent(parent.transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = GetMaterial();
            line.loop = loop;
            line.useWorldSpace = true;
            line.widthMultiplier = LineWidth;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            if (loop)
            {
                line.positionCount = Segments;
            }

            return line;
        }

        private static void SetCircle(LineRenderer line, Vector3 center, float radius)
        {
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * Mathf.PI * 2f / Segments;
                line.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
            }
        }

        private static void SetAlpha(LineRenderer line, Color color, float alpha)
        {
            color.a = alpha;
            line.startColor = line.endColor = color;
        }

        private Material GetMaterial()
        {
            if (_material == null)
            {
                var shader = Shader.Find("Sprites/Default");
                if (shader == null)
                {
                    shader = Shader.Find("Universal Render Pipeline/Unlit");
                }

                _material = new Material(shader);
            }

            return _material;
        }

        private void OnDestroy()
        {
            if (_material != null)
            {
                Destroy(_material);
            }
        }
    }
}
