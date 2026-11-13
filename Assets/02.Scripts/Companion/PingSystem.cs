using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 핑의 수명(끝나는 조건)을 판정하고, 바닥 마커·경고 영역을 그리고, 플레이어 말풍선을 띄운다.
    /// 씬에 하나 둔다.
    /// </summary>
    public class PingSystem : MonoBehaviour
    {
        private const float SafeSeconds = 2f;
        private const int CircleSegments = 40;

        private readonly Dictionary<Ping, LineRenderer> _markers = new Dictionary<Ping, LineRenderer>();
        private readonly Dictionary<Ping, LineRenderer> _areas = new Dictionary<Ping, LineRenderer>();
        private readonly Dictionary<DangerZone, LineRenderer> _zones = new Dictionary<DangerZone, LineRenderer>();
        private readonly List<Ping> _toEnd = new List<Ping>();
        private readonly List<DangerZone> _toRemove = new List<DangerZone>();
        private Material _lineMaterial;

        private void OnEnable()
        {
            PingBoard.Issued += OnIssued;
            PingBoard.Ended += OnEnded;
            PingBoard.Rejected += OnRejected;
            PingBoard.Refreshed += OnRefreshed;
            PingBoard.OutOfCharges += OnOutOfCharges;
        }

        private void OnDisable()
        {
            PingBoard.Issued -= OnIssued;
            PingBoard.Ended -= OnEnded;
            PingBoard.Rejected -= OnRejected;
            PingBoard.Refreshed -= OnRefreshed;
            PingBoard.OutOfCharges -= OnOutOfCharges;
        }

        private void Update()
        {
            float now = Time.time;
            _toEnd.Clear();
            foreach (Ping ping in PingBoard.Active)
            {
                if (ping.Age(now) >= ping.Rule.Duration)
                {
                    _toEnd.Add(ping);
                    continue;
                }

                if (IsCompleted(ping, now))
                    _toEnd.Add(ping);
            }

            foreach (Ping ping in _toEnd)
            {
                bool completed = ping.Age(now) < ping.Rule.Duration;
                PingBoard.End(ping, completed);
            }

            DrawMarkers(now);
            DrawZones();
        }

        private static bool IsCompleted(Ping ping, float now)
        {
            PingRule rule = ping.Rule;
            switch (rule.End)
            {
                case PingEnd.TargetDead:
                    return !ping.TargetAlive;
                case PingEnd.PlayerArrives:
                    return Party.HasPlayer && CombatRegistry.FlatSqr(Party.Player.Object.transform.position - ping.Position) <= 9f;
                case PingEnd.AreaClear:
                    return CombatRegistry.CountNear(ping.Position, rule.AreaRadius) == 0;
                case PingEnd.ClusterThin:
                    return CombatRegistry.CountNear(ping.Position, rule.AreaRadius) <= 2;
                case PingEnd.TargetSafe:
                    if (CombatRegistry.CountNear(ping.Position, 3f) > 0)
                    {
                        ping.SafeSince = -1f;
                        return false;
                    }

                    if (ping.SafeSince < 0f)
                        ping.SafeSince = now;

                    return now - ping.SafeSince >= SafeSeconds;
                case PingEnd.AlliesTogether:
                    return AllRespondersNear(ping, ping.Position, 3f);
                case PingEnd.Arrived:
                    return Party.HasPlayer && AllRespondersNear(ping, Party.Player.Object.transform.position, 3f);
                default:
                    return false;
            }
        }

        private static bool AllRespondersNear(Ping ping, Vector3 position, float radius)
        {
            bool any = false;
            foreach (CompanionBrain companion in CompanionBrain.All)
            {
                if (!companion.IsAvailable || !companion.RespondsTo(ping))
                    continue;

                any = true;
                if (CombatRegistry.FlatSqr(companion.transform.position - position) > radius * radius)
                    return false;
            }

            return any;
        }

        // ---------------------------------------------------------------- 플레이어 말풍선

        private static void OnIssued(Ping ping)
        {
            if (Party.HasPlayer)
                SpeechBubbles.Say(Party.Player.Object.transform, ping.PlayerLine, BubbleKind.Player, 0f, 1.5f, PingNames.ColorOf(ping.Type));
        }

        private void OnEnded(Ping ping, bool completed)
        {
            RemoveLine(_markers, ping);
            RemoveLine(_areas, ping);
        }

        // 같은 핑을 다시 찍으면 시간이 처음으로 돌아간다. 플레이어 말만 다시 띄우고 동료는 다시 대답하지 않는다
        private static void OnRefreshed(Ping ping)
        {
            if (Party.HasPlayer)
                SpeechBubbles.Say(Party.Player.Object.transform, ping.PlayerLine, BubbleKind.Player, 0f, 1f, PingNames.ColorOf(ping.Type));
        }

        // 핑을 다 썼을 때 (롤의 핑 연타 제한)
        private static void OnOutOfCharges(float wait)
        {
            if (Party.HasPlayer)
                SpeechBubbles.Say(Party.Player.Object.transform, $"(핑 대기 {wait:F1}초)", BubbleKind.Question, 0f, 0.8f);
        }

        private static void OnRejected(PingType type, PingTargetKind kind, PingRule rule, Vector3 point)
        {
            if (Party.HasPlayer)
                SpeechBubbles.Say(Party.Player.Object.transform, rule.PlayerLine, BubbleKind.Question, 0f, 1.2f);

            // 동료 한 명이 되물어서 어떤 핑을 써야 하는지 힌트를 준다
            foreach (CompanionBrain companion in CompanionBrain.All)
            {
                if (!companion.IsAvailable)
                    continue;

                SpeechBubbles.Say(companion.transform, rule.InvalidReply, BubbleKind.Question, 0.3f, 1.6f);
                break;
            }
        }

        // ---------------------------------------------------------------- 그리기

        private void DrawMarkers(float now)
        {
            foreach (Ping ping in PingBoard.Active)
            {
                if (!_markers.TryGetValue(ping, out LineRenderer marker))
                {
                    marker = CreateLine("Ping_" + PingNames.Of(ping.Type), PingNames.ColorOf(ping.Type), 0.12f);
                    _markers[ping] = marker;
                }

                // 바깥 링이 남은 시간에 맞춰 줄어든다
                float radius = Mathf.Lerp(0.35f, 1.2f, ping.Remaining(now));
                Color color = PingNames.ColorOf(ping.Type);
                color.a = Mathf.Lerp(0.35f, 1f, ping.Strength(now));
                marker.startColor = color;
                marker.endColor = color;
                SetCircle(marker, ping.Position, radius);

                if (ping.Rule.ShowArea)
                {
                    if (!_areas.TryGetValue(ping, out LineRenderer area))
                    {
                        area = CreateLine("PingArea", PingNames.ColorOf(ping.Type), 0.06f);
                        _areas[ping] = area;
                    }

                    SetCircle(area, ping.Position, ping.Rule.Leash);
                }
            }
        }

        private void DrawZones()
        {
            foreach (DangerZone zone in CombatRegistry.Zones)
            {
                if (!_zones.TryGetValue(zone, out LineRenderer line))
                {
                    line = CreateLine("DangerZone", new Color(1f, 0.2f, 0.15f, 0.9f), 0.1f);
                    _zones[zone] = line;
                }

                float blink = Time.time > zone.HitTime - 0.4f ? Mathf.PingPong(Time.time * 8f, 1f) : 0.6f;
                var color = new Color(1f, 0.2f, 0.15f, 0.4f + blink * 0.6f);
                line.startColor = color;
                line.endColor = color;
                if (zone.IsCircle)
                    SetCircle(line, zone.Origin, zone.Radius);
                else
                    SetRectangle(line, zone);
            }

            _toRemove.Clear();
            foreach (KeyValuePair<DangerZone, LineRenderer> pair in _zones)
            {
                bool alive = false;
                foreach (DangerZone zone in CombatRegistry.Zones)
                {
                    if (zone == pair.Key)
                    {
                        alive = true;
                        break;
                    }
                }

                if (!alive)
                    _toRemove.Add(pair.Key);
            }

            foreach (DangerZone zone in _toRemove)
            {
                Destroy(_zones[zone].gameObject);
                _zones.Remove(zone);
            }
        }

        private LineRenderer CreateLine(string lineName, Color color, float width)
        {
            if (_lineMaterial == null)
            {
                var shader = Shader.Find("Sprites/Default");
                if (shader == null)
                    shader = Shader.Find("Universal Render Pipeline/Unlit");

                _lineMaterial = new Material(shader);
            }

            var go = new GameObject(lineName);
            go.transform.SetParent(transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = _lineMaterial;
            line.loop = true;
            line.useWorldSpace = true;
            line.widthMultiplier = width;
            line.startColor = color;
            line.endColor = color;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private static void SetCircle(LineRenderer line, Vector3 center, float radius)
        {
            line.positionCount = CircleSegments;
            for (int i = 0; i < CircleSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / CircleSegments;
                line.SetPosition(i, new Vector3(center.x + Mathf.Cos(angle) * radius, 0.08f, center.z + Mathf.Sin(angle) * radius));
            }
        }

        private static void SetRectangle(LineRenderer line, DangerZone zone)
        {
            Vector3 side = Vector3.Cross(Vector3.up, zone.Direction) * zone.HalfWidth;
            var start = new Vector3(zone.Origin.x, 0.08f, zone.Origin.z);
            Vector3 end = start + zone.Direction * zone.Length;
            line.positionCount = 4;
            line.SetPosition(0, start - side);
            line.SetPosition(1, end - side);
            line.SetPosition(2, end + side);
            line.SetPosition(3, start + side);
        }

        private static void RemoveLine(Dictionary<Ping, LineRenderer> lines, Ping ping)
        {
            if (!lines.TryGetValue(ping, out LineRenderer line))
                return;

            if (line != null)
                Destroy(line.gameObject);

            lines.Remove(ping);
        }
    }
}
