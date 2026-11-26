using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 씬의 핑 시스템. 켜지면 공통 핑 창구(Pings.Board, IPingBoard)로 등록한다 (공통 인터페이스 8-1).
    /// G 입력은 Pings.Board.Issue만 부르고, 대상 붙이기·덮어쓰기·연타 제한·동료 반응은 여기(와 PingBoard)가 맡는다.
    /// 핑의 수명(끝나는 조건)을 판정하고, 바닥 마커·경고 영역을 그리고, 플레이어 말을 올린다. 씬에 하나 둔다.
    /// </summary>
    public class PingSystem : MonoBehaviour, IPingBoard
    {
        private const int CircleSegments = 40;
        // 선이 바닥과 겹쳐 깜빡이지 않게 띄우는 높이 (연출값)
        private const float GroundOffset = 0.08f;

        [Tooltip("핑 수치(연타 제한, 대상 붙이기 반경, 덮어쓰기 거리, 달성 조건)를 읽는다 (06.ScriptableObjects/Rules/CombatRules)")]
        [SerializeField] private CombatRulesData _rules;

        private readonly Dictionary<Ping, LineRenderer> _markers = new Dictionary<Ping, LineRenderer>();
        private readonly Dictionary<Ping, LineRenderer> _areas = new Dictionary<Ping, LineRenderer>();
        private readonly Dictionary<DangerZone, LineRenderer> _zones = new Dictionary<DangerZone, LineRenderer>();
        private readonly List<Ping> _toEnd = new List<Ping>();
        private readonly List<DangerZone> _toRemove = new List<DangerZone>();
        private Material _lineMaterial;

        /// <summary>연타 제한에 걸리지 않았는지. 걸렸으면 플레이어 말풍선으로 남은 시간을 알린다.</summary>
        public bool CanIssue => PingBoard.CheckCharge();

        /// <summary>point 주변 PingSnapRadius 안의 대상에 붙여 찍는다. 찍혔으면 true (의미 없는 조합·연타 제한이면 false, 이유는 말풍선으로).</summary>
        public bool Issue(PingType type, Vector3 point)
        {
            IPingTarget target = PingTargeting.Pick(type, point, _rules.PingSnapRadius, out PingTargetKind kind);
            Vector3 at = target != null ? target.PingTransform.position : point;
            return PingBoard.Issue(type, at, target, kind, Time.time) != null;
        }

        private void Awake()
        {
            if (_rules == null)
            {
                Debug.LogError($"[PingSystem] {name}: CombatRulesData가 연결되지 않아 핑 시스템을 끕니다.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            PingBoard.Configure(_rules);
            Pings.Register(this);
            PingBoard.Issued += OnIssued;
            PingBoard.Ended += OnEnded;
            PingBoard.Rejected += OnRejected;
            PingBoard.Refreshed += OnRefreshed;
            PingBoard.OutOfCharges += OnOutOfCharges;
        }

        private void OnDisable()
        {
            Pings.Unregister(this);
            PingBoard.Issued -= OnIssued;
            PingBoard.Ended -= OnEnded;
            PingBoard.Rejected -= OnRejected;
            PingBoard.Refreshed -= OnRefreshed;
            PingBoard.OutOfCharges -= OnOutOfCharges;
        }

        private void Update()
        {
            // 미뤄 둔 말(동료 대답 등)을 공통 이벤트로 내보내고 지난 말풍선을 지운다
            SpeechBubbles.Tick();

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

        private bool IsCompleted(Ping ping, float now)
        {
            PingRule rule = ping.Rule;
            switch (rule.End)
            {
                case PingEnd.TargetDead:
                    return !ping.TargetAlive;
                case PingEnd.PlayerArrives:
                    return Party.HasPlayer && CombatRegistry.FlatSqr(Party.Player.Object.transform.position - ping.Position) <= _rules.PingArriveDistance * _rules.PingArriveDistance;
                case PingEnd.AreaClear:
                    return CombatRegistry.CountNear(ping.Position, rule.AreaRadius) == 0;
                case PingEnd.ClusterThin:
                    return CombatRegistry.CountNear(ping.Position, rule.AreaRadius) <= _rules.PingClusterThinCount;
                case PingEnd.TargetSafe:
                    if (CombatRegistry.CountNear(ping.Position, _rules.PingSafeRadius) > 0)
                    {
                        ping.SafeSince = -1f;
                        return false;
                    }

                    if (ping.SafeSince < 0f)
                        ping.SafeSince = now;

                    return now - ping.SafeSince >= _rules.PingSafeSeconds;
                case PingEnd.AlliesTogether:
                    return AllRespondersNear(ping, ping.Position, _rules.PingArriveDistance);
                case PingEnd.Arrived:
                    return Party.HasPlayer && AllRespondersNear(ping, Party.Player.Object.transform.position, _rules.PingArriveDistance);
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
                SpeechBubbles.Say(Party.Player.Object.transform, LineFor(ping), SpeechKind.Player);
        }

        // 들을 동료가 없으면(아직 구출 전·모두 쓰러짐) 지시 대신 동료가 있었으면 하는 말
        private static string LineFor(Ping ping) => HasListener() ? ping.PlayerLine : ping.SoloLine;

        private static bool HasListener()
        {
            foreach (CompanionBrain companion in CompanionBrain.All)
            {
                if (companion.IsAvailable)
                    return true;
            }

            return false;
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
                SpeechBubbles.Say(Party.Player.Object.transform, LineFor(ping), SpeechKind.Player);
        }

        // 핑을 다 썼을 때 (롤의 핑 연타 제한)
        private static void OnOutOfCharges(float wait)
        {
            if (Party.HasPlayer)
                SpeechBubbles.Say(Party.Player.Object.transform, $"(핑 대기 {wait:F1}초)", SpeechKind.Question);
        }

        private static void OnRejected(PingType type, PingTargetKind kind, PingRule rule, Vector3 point)
        {
            if (Party.HasPlayer)
                SpeechBubbles.Say(Party.Player.Object.transform, rule.PlayerLine, SpeechKind.Question);

            // 동료 한 명이 되물어서 어떤 핑을 써야 하는지 힌트를 준다
            foreach (CompanionBrain companion in CompanionBrain.All)
            {
                if (!companion.IsAvailable)
                    continue;

                SpeechBubbles.Say(companion.transform, rule.InvalidReply, SpeechKind.Question, 0.3f);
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
                    SetCircle(line, zone.Origin, zone.Radius, zone.Origin.y + GroundOffset);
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

        private static void SetCircle(LineRenderer line, Vector3 center, float radius, float y = GroundOffset)
        {
            line.positionCount = CircleSegments;
            for (int i = 0; i < CircleSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / CircleSegments;
                line.SetPosition(i, new Vector3(center.x + Mathf.Cos(angle) * radius, y, center.z + Mathf.Sin(angle) * radius));
            }
        }

        // 위험 구역은 Origin 높이(바닥) 기준으로 그린다. 높은 층 바닥의 함정이 Y=0에 그려져 바닥에 묻히던 문제
        private static void SetRectangle(LineRenderer line, DangerZone zone)
        {
            Vector3 side = Vector3.Cross(Vector3.up, zone.Direction) * zone.HalfWidth;
            var start = new Vector3(zone.Origin.x, zone.Origin.y + GroundOffset, zone.Origin.z);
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
