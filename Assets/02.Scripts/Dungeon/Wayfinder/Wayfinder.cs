using System.Collections.Generic;
using BoneBreaker.Generation;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>
    /// 길잡이 빛. 플레이어가 오래 헤매면 작은 빛이 나타나 탈출구 쪽으로 날아가며 길을 알려 준다.
    /// 끝까지 데려가지 않고, 진행률이 멈춘 곳(탈출구에 가장 가까이 갔던 만큼)을 조금 지난 데까지만 안내한다.
    ///
    /// 헤맴 판정: 탈출구까지 남은 길의 최단 기록(진행률)이 일정 시간 줄지 않으면 헤맨 것으로 본다.
    /// 직선거리가 아니라 NavMesh 경로 길이로 재므로, 막다른 잔가지에서 직선으로만 가까워지는 것은 진행으로 치지 않는다.
    /// 막힌 벽(철창)이 닫혀 있어 길이 끊기면 갈 수 있는 데까지의 경로(Partial)로 재고,
    /// 안내는 걸어서 갈 수 있는 닫힌 벽 앞을 향한다 (끊긴 길의 끝은 출구에 직선으로 가까운 아무 곳이라서).
    ///
    /// 빛은 플레이어보다 너무 앞서면 멈춰서 기다리고, 끝 지점에 닿거나 따라오지 않으면 흩어진다.
    /// ProceduralDungeon(DungeonLayout이 있는 오브젝트)에 붙인다. 다른 곳에 붙이면 씬의 DungeonLayout을 한 번 찾는다.
    /// 수치는 WayfinderData(06.ScriptableObjects/Dungeon)에서 읽는다.
    ///
    /// 11/26 안내자 확장: 상황 안내(UI_Tutorial)가 카드를 띄우는 동안(BeginNarration ~ EndNarration) 같은 빛이 플레이어 어깨 곁에 나타나 떠 있고,
    /// 안내 카드는 이 빛 옆에 뜬다 (빛이 말하는 것처럼). 길 안내 중이면 길 위에 그대로 있고, 카드가 그 자리를 따라간다.
    /// 길 안내를 시작하면 GuideStarted를 알린다 (안내자가 "따라오세요"라고 처음 한 번 말한다).
    ///
    /// 11/26 끝까지 안내 (송재현): 플레이어가 빛과 다른 길로 가서 빛보다 앞선 진행률에 닿아도 거두지 않고, 안내 끝(최대 진행률 너머)까지 이어 간다.
    /// 그때 빛은 플레이어의 진행률까지 따라잡은 뒤 다시 앞장선다. 플레이어가 안내 끝보다 더 나아가면 거둔다.
    /// 11/26 빠뜨린 목표 우선 (송재현): 아직 안 구한 감옥이나 안 연 막힌 벽이 주 경로에서 플레이어가 가장 멀리 간 구역보다 앞(이미 지나친 쪽)에 있으면
    /// 빠뜨린 것으로 본다 (닫힌 벽 때문에 출구까지 남은 길은 믿을 수 없어 주 경로 순번으로 잰다). 그러면 진행률이 올라도 헤맴 시간을 계속 세고, 안내할 때 출구 쪽 대신 가장 가까운 빠뜨린 목표 앞까지 끝까지 데려간다.
    /// 11/28 (송재현):
    /// - 헤맴 판정을 널널하게: 최대 진행률이 조금 오르는 것으로는 헤맴 시간을 되돌리지 않는다. 마지막으로 되돌린 뒤 ProgressStepMeters만큼 쌓여야 진척으로 본다
    ///   (LostSeconds 안에 그만큼 못 나아가면 안내한다). 안내 끝은 그대로 진짜 최대 진행률(_best) 기준.
    /// - 습격(RaidRoom) 중·탈출구 버티기 중에는 길 안내를 하지 않는다 (떠 있던 안내는 거두고, 헤맴 시간도 세지 않는다). 상황 안내(요정 말풍선)는 그대로.
    /// - 바닥에 파묻히지 않게: NavMesh 모서리는 꺾이는 곳에만 있어 언덕·계단 꼭대기를 직선으로 잇는 길이 바닥을 뚫었다. 길을 1m마다 나눠 NavMesh 높이로 올린다.
    /// </summary>
    public sealed class Wayfinder : MonoBehaviour
    {
        /// <summary>지금 맵의 길잡이. 없으면(시험 씬) null.</summary>
        public static Wayfinder Current { get; private set; }

        /// <summary>헤매는 플레이어에게 길 안내를 시작했을 때 → 상황 안내.</summary>
        public static event System.Action GuideStarted;

        // 안내자로 떠 있을 때 자리: 플레이어 기준 카메라 오른쪽·위 (연출 파라미터)
        private const float NarrateSideMeters = 0.9f;
        private const float NarrateHeight = 2.1f;
        // 연출 파라미터
        private const float HoverHeight = 1.3f;
        private const float WobbleMeters = 0.25f;
        private const float WobbleSpeed = 2.4f;
        private const float FadeSeconds = 1f;
        // 말을 마친 안내자가 그 자리에서 작아지며 사라지는 시간 (11/27, 날아가며 흩어지지 않게)
        private const float VanishSeconds = 0.2f;
        private const float LightRange = 5f;
        private const float LightIntensity = 2.5f;
        // 위치에서 NavMesh를 찾는 반경 (판정 여유값)
        private const float NavSampleRadius = 3f;
        // 막힌 벽 앞 자리를 벽에서 얼마나 떨어진 곳으로 잡을지 (판정 여유값. 창살 NavMesh 구멍 밖)
        private const float GateFrontMeters = 3f;
        // 경로 길이 오차로 빛 옆에 서 있기만 해도 앞지른 것으로 보지 않게 두는 여유 (판정 여유값)
        private const float PassGuideMeters = 1f;
        // 플레이어가 빛보다 앞선 진행률에 있을 때 빛이 따라잡는 속도 배율 (연출 값)
        private const float CatchUpSpeedMultiplier = 2.5f;
        // 감옥 앞 자리: 감옥 +X(창살 쪽)로 이만큼 (판정 여유값, DebugCheats와 같은 기준)
        private const float JailFrontMeters = 4f;
        // 빛 길을 나누는 간격 (연출 값). 나눈 점마다 NavMesh 높이로 올려 바닥을 뚫지 않게 한다
        private const float RouteStepMeters = 1f;
        // 나눈 점이 NavMesh에서 수평으로 이만큼 안에 있을 때만 높이를 맞춘다 (판정 여유값, 옆 층으로 튀지 않게)
        private const float RouteSnapFlatMeters = 0.5f;

        [SerializeField] private WayfinderData _data;

        private readonly List<Vector3> _route = new List<Vector3>();
        private readonly List<float> _routeDistances = new List<float>();
        // 길이만큼 자른 경로 모서리 (바닥 높이). BuildRoute가 잘게 나누기 전에 쓴다
        private readonly List<Vector3> _routeCorners = new List<Vector3>();
        // 막힌 벽과 그 앞(진행 반대쪽) NavMesh 자리. 길이 끊겼을 때 안내 목표로 쓴다
        private readonly List<IInteractable> _gates = new List<IInteractable>();
        private readonly List<Vector3> _gateFronts = new List<Vector3>();
        // 빠뜨렸는지 보는 목표: 감옥(구출)과 막힌 벽(열기), 그리고 그 앞 NavMesh 자리
        private readonly List<IInteractable> _objectives = new List<IInteractable>();
        private readonly List<Vector3> _objectiveFronts = new List<Vector3>();
        // 목표가 놓인 주 경로 구역 순번 (주 경로가 아니면 -1 → 빠뜨림을 보지 않는다)
        private readonly List<int> _objectiveMainIndex = new List<int>();
        // 플레이어가 지금까지 들어간 주 경로 구역 중 가장 먼 순번
        private int _furthestMain = -1;
        // 지금 안내가 빠뜨린 목표로 가는 안내인지 (출구 진행률로 거두지 않는다)
        private bool _guidingMissed;
        private NavMeshPath _gatePath;
        private DungeonLayout _layout;
        private DungeonGenerator _generator;
        private NavMeshPath _path;
        private Vector3[] _corners = new Vector3[32];
        private int _cornerCount;
        private Vector3 _goal;
        private bool _hasGoal;

        // 헤맴 판정
        private float _best;
        // 헤맴 시간을 마지막으로 되돌렸을 때의 최단 기록. 여기서 ProgressStepMeters만큼 더 줄어야 진척으로 본다
        private float _progressAnchor;
        private float _lostTimer;
        // 탈출구 버티기 중 (GimmickStarted/Ended EscapeHold)
        private bool _holding;
        private float _checkTimer;

        // 안내 중
        private GameObject _guide;
        private ParticleSystem _sparkles;
        private TrailRenderer _trail;
        private Light _light;
        private bool _guiding;
        // 안내를 시작할 때 플레이어가 출구까지 남았던 길. 여기서 빛이 날아간 거리를 빼면 빛 자리의 진행률이다
        private float _guideStartRemaining;
        private float _travelled;
        // 마지막으로 잰 플레이어의 출구까지 남은 길 (빛이 뒤처졌는지 본다)
        private float _playerRemaining = float.PositiveInfinity;
        private float _waitTimer;
        private float _fadeTimer;
        private float _vanishTimer;

        // 안내자로 말하는 중 (상황 안내 카드가 떠 있는 동안)
        private bool _narrating;

        /// <summary>빛의 색 (안내 카드의 말하는 이 표시가 같은 색을 쓴다).</summary>
        public Color GuideColor => _data != null ? _data.Color : Color.white;

        /// <summary>빛이 보이는 동안 그 자리. 안내 카드를 이 옆에 띄운다.</summary>
        public bool TryGetGuidePosition(out Vector3 position)
        {
            bool visible = _guide != null && _guide.activeSelf && (_guiding || _narrating);
            position = visible ? _guide.transform.position : default;
            return visible;
        }

        /// <summary>안내 카드를 띄우는 동안 플레이어 곁에 나타나 떠 있는다. 길 안내 중이면 길 위에 그대로 있다.</summary>
        public void BeginNarration()
        {
            if (_data == null)
            {
                return;
            }

            _narrating = true;
            if (_guiding)
            {
                return;
            }

            bool wasVisible = _guide != null && _guide.activeSelf && _fadeTimer > 0f;
            if (_guide == null)
            {
                CreateGuide();
            }

            if (_vanishTimer > 0f)
            {
                wasVisible = true;
            }

            _fadeTimer = 0f;
            _vanishTimer = 0f;
            _guide.transform.localScale = Vector3.one;
            _guide.SetActive(true);
            if (!wasVisible && Party.HasPlayer && Party.Player.Object != null)
            {
                // 화면 밖에서 날아오지 않게 플레이어 곁에서 바로 나타난다
                _guide.transform.position = NarratePoint(Party.Player.Object.transform.position);
                if (_trail != null)
                {
                    _trail.Clear();
                }
            }

            ShowGuideEffects();
        }

        /// <summary>안내가 닫히면 플레이어 곁 그 자리에서 작아지며 바로 사라진다 (길 안내 중이면 계속 길을 비춘다).</summary>
        public void EndNarration()
        {
            if (!_narrating)
            {
                return;
            }

            _narrating = false;
            if (!_guiding && _guide != null && _guide.activeSelf)
            {
                Vanish();
            }
        }

        private void Awake()
        {
            Current = this;
        }

        private void OnEnable()
        {
            GameEvents.GimmickStarted += OnGimmickStarted;
            GameEvents.GimmickEnded += OnGimmickEnded;
        }

        private void OnDisable()
        {
            GameEvents.GimmickStarted -= OnGimmickStarted;
            GameEvents.GimmickEnded -= OnGimmickEnded;
        }

        private void OnGimmickStarted(GimmickKind kind)
        {
            if (kind == GimmickKind.EscapeHold)
            {
                _holding = true;
            }
        }

        private void OnGimmickEnded(GimmickKind kind, bool completed)
        {
            if (kind == GimmickKind.EscapeHold)
            {
                _holding = false;
            }
        }

        // 습격·탈출구 버티기 중에는 길 안내를 쉰다
        // 시작 카메라 연출 중에는 조작이 막혀 있으니 헤맴 시간도 세지 않는다 (11/30)
        private bool GuideBlocked => _holding || RaidRoom.AnyRunning || DungeonIntroCamera.IsPlaying;

        private void Start()
        {
            if (_data == null)
            {
                Debug.LogError($"[Wayfinder] {name}: WayfinderData가 연결되지 않았습니다.", this);
                enabled = false;
                return;
            }

            _path = new NavMeshPath();
            _gatePath = new NavMeshPath();
            _layout = GetComponentInParent<DungeonLayout>();
            if (_layout == null)
            {
                // 씬에 하나뿐인 맵을 시작할 때 한 번만 찾는다
                _layout = FindFirstObjectByType<DungeonLayout>();
            }

            _generator = _layout != null ? _layout.GetComponent<DungeonGenerator>() : null;
            if (_generator != null)
            {
                _generator.Generated += OnGenerated;
            }

            ResetForMap();
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
            }

            if (_generator != null)
            {
                _generator.Generated -= OnGenerated;
            }
        }

        private void OnGenerated(DungeonGenerator generator) => ResetForMap();

        private void ResetForMap()
        {
            HideGuideNow();
            _best = float.PositiveInfinity;
            _progressAnchor = float.PositiveInfinity;
            _holding = false;
            _lostTimer = 0f;
            _checkTimer = 0f;
            _hasGoal = false;

            Transform escape = _layout != null ? _layout.EscapePoint : null;
            if (escape != null && NavMesh.SamplePosition(escape.position, out NavMeshHit hit, NavSampleRadius, NavMesh.AllAreas))
            {
                _goal = hit.position;
                _hasGoal = true;
            }

            CollectGates();
        }

        private void CollectGates()
        {
            _gates.Clear();
            _gateFronts.Clear();
            _objectives.Clear();
            _objectiveFronts.Clear();
            _objectiveMainIndex.Clear();
            _furthestMain = -1;
            if (_layout == null)
            {
                return;
            }

            foreach (Jail jail in _layout.Jails)
            {
                if (jail != null && NavMesh.SamplePosition(jail.transform.position + jail.transform.right * JailFrontMeters, out NavMeshHit jailFront, NavSampleRadius, NavMesh.AllAreas))
                {
                    _objectives.Add(jail);
                    _objectiveFronts.Add(jailFront.position);
                    _objectiveMainIndex.Add(MainIndexAt(jail.transform.position));
                }
            }

            foreach (Transform point in _layout.BlockedWallPoints)
            {
                IInteractable gate = point != null ? point.GetComponentInChildren<IInteractable>() : null;
                // 막힌 벽 자리는 +Z가 진행 방향이므로 -Z 쪽이 플레이어가 다가오는 앞이다
                if (gate != null && NavMesh.SamplePosition(point.position - point.forward * GateFrontMeters, out NavMeshHit front, NavSampleRadius, NavMesh.AllAreas))
                {
                    _gates.Add(gate);
                    _gateFronts.Add(front.position);
                    _objectives.Add(gate);
                    _objectiveFronts.Add(front.position);
                    _objectiveMainIndex.Add(MainIndexAt(point.position));
                }
            }
        }

        /// <summary>
        /// 출구 길이 닫힌 막힌 벽에 끊겼을 때, 지금 걸어서 갈 수 있는 닫힌 벽 앞 중 가장 가까운 곳으로 길을 다시 잡는다.
        /// 잡았으면 _path·_corners를 그 길로 바꾸고 true.
        /// </summary>
        private bool RouteToBlockingGate(Vector3 player, out float pathLength)
        {
            pathLength = float.PositiveInfinity;
            int best = -1;
            if (!NavMesh.SamplePosition(player, out NavMeshHit from, NavSampleRadius, NavMesh.AllAreas))
            {
                return false;
            }

            for (int i = 0; i < _gates.Count; i++)
            {
                if (_gates[i] is not Object alive || alive == null || !_gates[i].CanInteract(Party.Player.Object)
                    || !NavMesh.CalculatePath(from.position, _gateFronts[i], NavMesh.AllAreas, _gatePath)
                    || _gatePath.status != NavMeshPathStatus.PathComplete)
                {
                    continue;
                }

                ReadCorners(_gatePath);
                float length = CornersLength();
                if (length < pathLength)
                {
                    pathLength = length;
                    best = i;
                }
            }

            if (best < 0)
            {
                return false;
            }

            NavMesh.CalculatePath(from.position, _gateFronts[best], NavMesh.AllAreas, _path);
            ReadCorners(_path);
            return _cornerCount > 0;
        }

        private void ReadCorners(NavMeshPath path)
        {
            _cornerCount = path.GetCornersNonAlloc(_corners);
            if (_cornerCount == _corners.Length)
            {
                // 모서리가 버퍼보다 많을 수 있다. 늘려서 다시 받는다 (맵마다 한두 번)
                _corners = new Vector3[_corners.Length * 2];
                _cornerCount = path.GetCornersNonAlloc(_corners);
            }
        }

        private float CornersLength()
        {
            float length = 0f;
            for (int i = 1; i < _cornerCount; i++)
            {
                length += Vector3.Distance(_corners[i - 1], _corners[i]);
            }

            return length;
        }

        private void Update()
        {
            if (!Party.HasPlayer || Party.Player.Object == null)
            {
                return;
            }

            if (Party.Player.Health != null && Party.Player.Health.Current <= 0f)
            {
                // 죽으면 (게임 오버 화면 뒤에 남지 않게) 바로 거둔다. 부활하면 판정을 다시 시작한다
                if (_guiding || _fadeTimer > 0f || _vanishTimer > 0f || _narrating)
                {
                    HideGuideNow();
                }

                _lostTimer = 0f;
                return;
            }

            Vector3 player = Party.Player.Object.transform.position;
            if (GuideBlocked)
            {
                // 습격·버티기 중: 떠 있던 길 안내는 거두고 헤맴 시간을 세지 않는다 (끝나면 처음부터 다시 센다)
                if (_guiding)
                {
                    Dismiss();
                }

                _lostTimer = 0f;
            }
            else if (_hasGoal)
            {
                _checkTimer -= Time.deltaTime;
                if (_checkTimer <= 0f)
                {
                    _checkTimer = _data.CheckInterval;
                    Check(player);
                }
            }

            if (_guiding)
            {
                MoveGuide(player);
            }
            else if (_narrating && _guide != null && _guide.activeSelf)
            {
                Hover(player);
            }
            else if (_vanishTimer > 0f)
            {
                TickVanish(player);
            }
            else if (_fadeTimer > 0f)
            {
                Fade();
            }
        }

        // 꼬리·반짝이를 바로 지워 남은 빛이 떠다니지 않게 한다
        private void Vanish()
        {
            _lostTimer = 0f;
            _vanishTimer = VanishSeconds;
            if (_trail != null)
            {
                _trail.emitting = false;
                _trail.Clear();
            }

            if (_sparkles != null)
            {
                _sparkles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        // 플레이어 곁을 따라가며 작아지고 어두워진다
        private void TickVanish(Vector3 player)
        {
            Hover(player);
            _vanishTimer -= Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_vanishTimer / VanishSeconds);
            _guide.transform.localScale = Vector3.one * t;
            if (_light != null)
            {
                _light.intensity = LightIntensity * t;
            }

            if (_vanishTimer <= 0f)
            {
                HideGuideNow();
            }
        }

        // ── 안내자 ──

        // 플레이어 어깨 위 (카메라 기준 오른쪽). 카메라가 돌아도 늘 화면에서 같은 쪽에 보이게
        private static Vector3 NarratePoint(Vector3 player)
        {
            Camera camera = Camera.main;
            Vector3 right = camera != null ? Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized : Vector3.right;
            return player + right * NarrateSideMeters + Vector3.up * NarrateHeight;
        }

        // 안내 카드가 떠 있는 동안은 게임이 멈추므로 실제 시간으로 맴돈다
        private void Hover(Vector3 player)
        {
            float time = Time.unscaledTime * WobbleSpeed;
            Vector3 wobble = new Vector3(Mathf.Sin(time * 1.3f), Mathf.Sin(time * 2.1f) * 0.6f, Mathf.Cos(time)) * WobbleMeters;
            _guide.transform.position = Vector3.Lerp(_guide.transform.position, NarratePoint(player) + wobble, 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime));
        }

        private void ShowGuideEffects()
        {
            if (_trail != null)
            {
                _trail.emitting = true;
            }

            if (_sparkles != null && !_sparkles.isPlaying)
            {
                _sparkles.Play();
            }

            if (_light != null)
            {
                _light.intensity = LightIntensity;
            }
        }

        // ── 헤맴 판정 ──

        private void Check(Vector3 player)
        {
            if (!Measure(player, out float remaining, out float pathLength))
            {
                return;
            }

            // 빠뜨린 목표가 있으면 출구 쪽으로 나아가도 헤맴 시간을 0으로 돌리지 않는다 (그쪽 안내가 우선)
            _furthestMain = Mathf.Max(_furthestMain, MainIndexAt(player));
            bool missed = !_guiding && FindMissedObjective(player, out _);
            // 최단 기록은 늘 갱신하고(안내 끝 기준), 헤맴 시간은 마지막으로 되돌린 뒤 ProgressStepMeters만큼 쌓였을 때만 되돌린다
            // (최대 진행률이 조금씩만 오르면 잘 나아가지 못하는 것으로 보고 계속 센다)
            bool first = float.IsPositiveInfinity(_best);
            _best = Mathf.Min(_best, remaining);
            if (first || _best <= _progressAnchor - _data.ProgressStepMeters)
            {
                _progressAnchor = _best;
                if (!missed)
                {
                    _lostTimer = 0f;
                }
            }

            if (_guiding)
            {
                // 안내 중에는 헤맴 판정을 쉰다. 플레이어가 빛보다 출구에 더 가까워졌으면(빛을 앞질렀으면) 거둔다.
                // 빠뜨린 목표 안내는 출구 진행률과 상관없으니 도착·포기로만 거둔다
                // 11/26: 빛을 앞질러도 안내 끝(최대 진행률 너머)까지는 이어 간다. 그보다 더 나아갔을 때만 거둔다
                _playerRemaining = remaining;
                float routeLength = _routeDistances.Count > 0 ? _routeDistances[_routeDistances.Count - 1] : 0f;
                if (!_guidingMissed && remaining < _guideStartRemaining - routeLength - PassGuideMeters)
                {
                    Dismiss();
                }

                return;
            }

            // 진행률이 오르지 않은 시간을 센다 (위에서 기록을 줄이면 0으로 돌아간다)
            _lostTimer += _data.CheckInterval;
            if (_lostTimer >= _data.LostSeconds)
            {
                _lostTimer = 0f;
                StartGuide(player, remaining, pathLength);
            }
        }

        /// <summary>플레이어에서 탈출구까지 남은 길. 끊긴 길이면 갈 수 있는 끝에서 출구까지 직선거리를 더한다. 경로는 _corners에 남는다.</summary>
        private bool Measure(Vector3 from, out float remaining, out float pathLength)
        {
            remaining = pathLength = 0f;
            if (!NavMesh.SamplePosition(from, out NavMeshHit hit, NavSampleRadius, NavMesh.AllAreas)
                || !NavMesh.CalculatePath(hit.position, _goal, NavMesh.AllAreas, _path)
                || _path.status == NavMeshPathStatus.PathInvalid)
            {
                return false;
            }

            ReadCorners(_path);
            if (_cornerCount == 0)
            {
                return false;
            }

            pathLength = CornersLength();
            remaining = pathLength + Vector3.Distance(_corners[_cornerCount - 1], _goal);
            return true;
        }

        // ── 안내 ──

        /// <summary>
        /// 빠뜨린 목표 중 플레이어에게서 걸어서 가장 가까운 것. 아직 상호작용할 수 있고(안 구한 감옥·안 연 벽),
        /// 주 경로 순번이 플레이어가 가장 멀리 간 구역보다 앞이면 지나친 것으로 본다.
        /// _corners를 덮어쓰므로 다 쓴 뒤에 부른다.
        /// </summary>
        private bool FindMissedObjective(Vector3 player, out int index)
        {
            index = -1;
            if (_objectives.Count == 0 || !NavMesh.SamplePosition(player, out NavMeshHit from, NavSampleRadius, NavMesh.AllAreas))
            {
                return false;
            }

            float bestLength = float.PositiveInfinity;
            for (int i = 0; i < _objectives.Count; i++)
            {
                if (_objectives[i] is not Object alive || alive == null || !_objectives[i].CanInteract(Party.Player.Object))
                {
                    continue;
                }

                int main = _objectiveMainIndex[i];
                if (main < 0 || main >= _furthestMain)
                {
                    continue;
                }

                if (!NavMesh.CalculatePath(from.position, _objectiveFronts[i], NavMesh.AllAreas, _gatePath) || _gatePath.status != NavMeshPathStatus.PathComplete)
                {
                    continue;
                }

                ReadCorners(_gatePath);
                float length = CornersLength();
                if (length < bestLength)
                {
                    bestLength = length;
                    index = i;
                }
            }

            return index >= 0;
        }

        // 월드 위치가 놓인 주 경로 구역 순번. 주 경로가 아니거나 생성기가 없으면 -1
        private int MainIndexAt(Vector3 world)
        {
            if (_generator == null || _generator.Plan == null || _generator.Rules == null)
            {
                return -1;
            }

            MapPlan plan = _generator.Plan;
            Vector3 local = _generator.transform.InverseTransformPoint(world);
            float tileSize = _generator.Rules.TileSize;
            var tile = new Vector2Int(Mathf.FloorToInt(local.x / tileSize), Mathf.FloorToInt(local.z / tileSize));
            if (!plan.InTiles(tile))
            {
                return -1;
            }

            Zone zone = plan.ZoneOfTile(tile);
            return zone.Used && zone.IsMain ? zone.MainIndex : -1;
        }

        // 빠뜨린 목표 앞까지 끝까지 안내한다
        private bool StartMissedGuide(Vector3 player, float remaining)
        {
            if (!FindMissedObjective(player, out int index)
                || !NavMesh.SamplePosition(player, out NavMeshHit from, NavSampleRadius, NavMesh.AllAreas)
                || !NavMesh.CalculatePath(from.position, _objectiveFronts[index], NavMesh.AllAreas, _path))
            {
                return false;
            }

            ReadCorners(_path);
            float length = CornersLength();
            if (_cornerCount == 0 || length < _data.MinGuideMeters)
            {
                return false;
            }

            BuildRoute(length);
            BeginGuide(remaining, true);
            return true;
        }

        private void StartGuide(Vector3 player, float remaining, float pathLength)
        {
            if (StartMissedGuide(player, remaining))
            {
                return;
            }

            // 위에서 _path·_corners를 덮어썼을 수 있으니 출구 길을 다시 잰다
            if (!Measure(player, out remaining, out pathLength))
            {
                return;
            }

            // 출구 길이 닫힌 막힌 벽에 끊겼으면, 끊긴 길의 끝은 출구에 직선으로 가까운 아무 곳이라 믿을 수 없다.
            // 걸어서 갈 수 있는 닫힌 벽 앞으로 길을 다시 잡는다 (안내는 그 벽 앞을 넘지 않는다)
            if (_path.status == NavMeshPathStatus.PathPartial && RouteToBlockingGate(player, out float gatePathLength))
            {
                pathLength = gatePathLength;
            }

            // 진행률이 멈춘 곳까지 되돌아갈 거리 + 조금 더
            float guideLength = Mathf.Min(pathLength, remaining - _best + _data.GuideBeyondMeters);
            if (guideLength < _data.MinGuideMeters)
            {
                return;
            }

            BuildRoute(guideLength);
            BeginGuide(remaining, false);
        }

        private void BeginGuide(float remaining, bool missed)
        {
            if (_guide == null)
            {
                CreateGuide();
            }

            _guidingMissed = missed;
            _guideStartRemaining = remaining;
            _playerRemaining = remaining;
            _travelled = 0f;
            _waitTimer = 0f;
            _fadeTimer = 0f;
            _vanishTimer = 0f;
            _guiding = true;
            _guide.transform.localScale = Vector3.one;
            _guide.transform.position = _route[0];
            _guide.SetActive(true);
            if (_trail != null)
            {
                _trail.Clear();
                _trail.emitting = true;
            }

            if (_sparkles != null)
            {
                _sparkles.Play();
            }

            if (_light != null)
            {
                _light.intensity = LightIntensity;
            }

            GuideStarted?.Invoke();
        }

        private void BuildRoute(float length)
        {
            // 경로 모서리를 length까지 자른다 (바닥 높이)
            _routeCorners.Clear();
            _routeCorners.Add(_corners[0]);
            float total = 0f;
            for (int i = 1; i < _cornerCount; i++)
            {
                float segment = Vector3.Distance(_corners[i - 1], _corners[i]);
                if (total + segment >= length)
                {
                    float t = segment > 0f ? (length - total) / segment : 0f;
                    _routeCorners.Add(Vector3.Lerp(_corners[i - 1], _corners[i], t));
                    break;
                }

                total += segment;
                _routeCorners.Add(_corners[i]);
            }

            // 모서리는 꺾이는 곳에만 있어 언덕·계단 꼭대기를 직선으로 이으면 바닥을 뚫는다.
            // RouteStepMeters마다 나눠 각 점을 그 자리 NavMesh 높이로 맞춘 뒤 HoverHeight만큼 띄운다
            _route.Clear();
            _routeDistances.Clear();
            AddRoutePoint(_routeCorners[0]);
            for (int i = 1; i < _routeCorners.Count; i++)
            {
                Vector3 from = _routeCorners[i - 1];
                Vector3 to = _routeCorners[i];
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / RouteStepMeters));
                for (int step = 1; step <= steps; step++)
                {
                    var point = Vector3.Lerp(from, to, step / (float)steps);
                    if (step < steps && NavMesh.SamplePosition(point, out NavMeshHit hit, NavSampleRadius, NavMesh.AllAreas))
                    {
                        Vector3 flat = hit.position - point;
                        flat.y = 0f;
                        if (flat.sqrMagnitude <= RouteSnapFlatMeters * RouteSnapFlatMeters)
                        {
                            point.y = hit.position.y;
                        }
                    }

                    AddRoutePoint(point);
                }
            }
        }

        // 바닥 높이 점을 HoverHeight만큼 띄워 길에 붙인다
        private void AddRoutePoint(Vector3 ground)
        {
            Vector3 point = ground + Vector3.up * HoverHeight;
            int last = _route.Count - 1;
            _routeDistances.Add(last >= 0 ? _routeDistances[last] + Vector3.Distance(_route[last], point) : 0f);
            _route.Add(point);
        }

        private void MoveGuide(Vector3 player)
        {
            float routeLength = _routeDistances[_routeDistances.Count - 1];
            Vector3 onRoute = PointOnRoute(_travelled);
            Vector3 toGuide = onRoute - player;
            toGuide.y = 0f;
            bool playerClose = toGuide.magnitude < _data.LeadMeters;

            // 플레이어가 가까이 있을 때만 나아가고, 앞서 나가면 제자리에서 맴돌며 기다린다.
            // 11/26: 플레이어가 다른 길로 빛보다 앞선 진행률에 닿았으면 기다리지 않고 그 진행률까지 빠르게 따라잡는다
            bool playerAhead = !_guidingMissed && _playerRemaining < _guideStartRemaining - _travelled - PassGuideMeters;
            if (playerAhead)
            {
                _travelled = Mathf.Min(routeLength, _travelled + _data.Speed * CatchUpSpeedMultiplier * Time.deltaTime);
                _waitTimer = 0f;
            }
            else if (playerClose)
            {
                _travelled = Mathf.Min(routeLength, _travelled + _data.Speed * Time.deltaTime);
                _waitTimer = 0f;
            }
            else
            {
                _waitTimer += Time.deltaTime;
            }

            float time = Time.time * WobbleSpeed;
            Vector3 wobble = new Vector3(Mathf.Sin(time * 1.3f), Mathf.Sin(time * 2.1f) * 0.6f, Mathf.Cos(time)) * WobbleMeters;
            _guide.transform.position = Vector3.Lerp(_guide.transform.position, PointOnRoute(_travelled) + wobble, 1f - Mathf.Exp(-12f * Time.deltaTime));

            Vector3 toEnd = _route[_route.Count - 1] - player;
            toEnd.y = 0f;
            bool arrived = _travelled >= routeLength && toEnd.magnitude <= _data.ArriveMeters;
            if (arrived || _waitTimer >= _data.GiveUpSeconds)
            {
                Dismiss();
            }
        }

        private Vector3 PointOnRoute(float distance)
        {
            for (int i = 1; i < _route.Count; i++)
            {
                if (distance <= _routeDistances[i])
                {
                    float span = _routeDistances[i] - _routeDistances[i - 1];
                    float t = span > 0f ? (distance - _routeDistances[i - 1]) / span : 1f;
                    return Vector3.Lerp(_route[i - 1], _route[i], t);
                }
            }

            return _route[_route.Count - 1];
        }

        private void Dismiss()
        {
            _guiding = false;
            _lostTimer = 0f;
            if (_narrating)
            {
                // 안내 카드가 떠 있으면 흩어지지 않고 플레이어 곁으로 돌아와 계속 떠 있는다
                return;
            }

            _fadeTimer = FadeSeconds;
            if (_trail != null)
            {
                _trail.emitting = false;
            }

            if (_sparkles != null)
            {
                _sparkles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private void Fade()
        {
            _fadeTimer -= Time.deltaTime;
            if (_light != null)
            {
                _light.intensity = LightIntensity * Mathf.Clamp01(_fadeTimer / FadeSeconds);
            }

            if (_fadeTimer <= 0f)
            {
                HideGuideNow();
            }
        }

        private void HideGuideNow()
        {
            _guiding = false;
            _narrating = false;
            _fadeTimer = 0f;
            _vanishTimer = 0f;
            if (_guide != null)
            {
                _guide.transform.localScale = Vector3.one;
                _guide.SetActive(false);
            }
        }

        // ── 빛 모양 ──

        private void CreateGuide()
        {
            if (_data.GuidePrefab != null)
            {
                _guide = Instantiate(_data.GuidePrefab, transform);
                _trail = _guide.GetComponentInChildren<TrailRenderer>();
                _sparkles = _guide.GetComponentInChildren<ParticleSystem>();
                _light = _guide.GetComponentInChildren<Light>();
                return;
            }

            Color color = _data.Color;
            var clear = new Color(color.r, color.g, color.b, 0f);
            _guide = new GameObject("WayfinderGuide");
            _guide.transform.SetParent(transform, false);

            _light = _guide.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.color = color;
            _light.range = LightRange;
            _light.intensity = LightIntensity;
            _light.shadows = LightShadows.None;

            _trail = _guide.AddComponent<TrailRenderer>();
            _trail.sharedMaterial = _data.Material;
            _trail.time = 0.7f;
            _trail.minVertexDistance = 0.05f;
            _trail.widthMultiplier = 0.18f;
            _trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            _trail.startColor = color;
            _trail.endColor = clear;
            _trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            _sparkles = _guide.AddComponent<ParticleSystem>();
            _sparkles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = _sparkles.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
            main.startColor = color;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            // 안내 카드로 게임이 멈춘 동안에도 반짝이가 살아 있게 실제 시간으로 돈다
            main.useUnscaledTime = true;
            main.maxParticles = 120;
            ParticleSystem.EmissionModule emission = _sparkles.emission;
            emission.rateOverTime = 35f;
            ParticleSystem.ShapeModule shape = _sparkles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.15f;
            ParticleSystem.ColorOverLifetimeModule fade = _sparkles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            _guide.GetComponent<ParticleSystemRenderer>().sharedMaterial = _data.Material;
        }
    }
}
