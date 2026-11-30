using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 진행률에 맞춰 적을 스폰한다 (씬에 하나). 진행률 = 맵 진행률(DungeonRoute.MapProgress: 밟은 가장 먼 주 경로 구역, 11/26 뼈 진행률에서 바꿈).
    /// 진행률이 바뀌면 GameEvents.ProgressChanged로 알린다.
    /// Minion: 진행률 구간(SpawnTableData 구간)의 목표 수를 유지하도록 보충한다. 11/25: 묶음으로 한곳에 내면 같은 길로 줄줄이 따라와서
    /// 한 마리씩 따로 자리를 찾는다. 자리 찾기(경로 계산)는 비싸므로 한 프레임에 한 번만 한다 (다시 내기 → 특수 → 폭탄병 → Minion 순).
    /// 자리(SpawnPointFinder): 방향마다 화면 가장자리 바로 바깥. '앞' = 진행 방향(DungeonRoute, 주 경로 다음 구역 쪽).
    /// 사방에서 오게(11/25): 앞·옆·뒤를 비중대로 돌아가며 고르고(가중 라운드 로빈), 막힌 방향은 다음 방향으로 넘긴다.
    /// 앞·뒤는 먼저 주 경로를 따라(두 구역 앞·뒤) 화면을 벗어나는 지점을 찾는다 (던전은 화면 위쪽 멀리가 벽일 때가 많다).
    /// 화면 밖 자리를 연달아 못 찾으면(막다른 방) 화면 안이라도 떨어진 자리에 낸다 (적은 땅에서 솟아오르며 등장).
    /// 특수 몬스터(공식 HJ19·HJ21, 11/24): 종류별 규칙(SpawnTableData.SpecialRules)대로 한 마리씩 낸다.
    /// 등장 진행률 이상 · 그 종류 동시 최대 미만 · 특수 전체 동시 최대 미만 · 특수끼리 최소 간격 지남 · 그 종류 처치 후 재등장 대기 지남이면
    /// 그중 무작위로 하나를 낸다. 풀 칸이 없는 종류는 건너뛴다.
    /// 폭탄병: 일반 몹 취급. 등장 진행률 이상이면 동시 최대 수까지 한 마리씩 채우고, 처치되면 BomberRespawnSeconds 뒤에 다시 낸다 (특수 최대·간격에 세지 않음).
    /// 템포(공식 HJ23 리듬, 11/24): TensionRhythm의 강도(SpawnTableData.TensionCurve)를 Minion 목표 수에 곱하고, 특수 몬스터·폭탄병은
    /// 강도가 기준 이상(몰려오는 전투)일 때만 새로 낸다. 이미 나온 적은 그대로 두므로 쉬는 구간에도 남은 적과는 싸운다.
    /// 몰려오기 끝내기(11/24): 몰려오기마다 낼 특수 몬스터 수(해금된 종류 수, 최대 MaxSpecialAtOnce)를 정하고, 그만큼 낸 뒤
    /// 다 잡으면 곧장 내려가기 → 쉬기로 넘어간다. 못 잡으면 몰려오기 끝(PeakEndPosition)에서 PeakHoldMaxSeconds까지 버틴 뒤 넘어간다.
    /// 시작 구역(11/25): 플레이어가 시작 구역을 처음 벗어날 때까지 템포 시계를 멈추고 쉬는 구간 강도로 둔다
    /// (시작 구역엔 스폰 자리가 없어 첫 몰려오기가 그냥 지나가던 문제). 생성기 없는 씬은 멈추지 않는다.
    /// 자연스러운 접근(11/24): 새로 낸 적은 대상을 알아채기 전까지 천천히 다가온다 (EnemyController.BeginApproach).
    /// 습격 방(11/26, RaidRoom): 넓은 방에 들어서면 RaidRoom이 BeginRaid로 평소 스폰·템포 시계를 멈추고 방 안에 적을 직접 낸다
    /// (SpawnRaidEnemy). 다 막으면 EndRaid(true)로 이번 몰려오기를 끝낸 것으로 치고 다음 주기의 쉬는 구간부터 다시 시작한다.
    /// 탈출 버티기(11/27, GimmickKind.EscapeHold): 레버를 내려 버티는 동안 템포 시계를 멈추고 몰려오기 강도(1)로 고정한다.
    /// 특수 몬스터는 몰려오기 몫 없이, 처치될 때마다 SpawnTableData.EscapeSpecialRespawnSeconds 뒤 같은 종류를 다시 낸다 (동시 최대는 그대로).
    /// 막힌 벽 습격(공식 HJ23-1)은 나중에 얹는다.
    /// 11/26 송재현: 화면 밖 규칙을 없앴다 (SpawnCamera = null). 아래 "화면 밖·가장자리" 설명 대신 플레이어에게서 MinDistance~MaxDistance(걸어올 수 있는 곳)에 낸다.
    /// 무리와 함께 내기(11/26 송재현): 보충 때 잡몹을 먼저 내고, 특수 몬스터·폭탄병은 마지막 잡몹 자리 근처에 섞어 낸다 (SpawnTableData.EscortWindowSeconds).
    /// 뒤처진 적 다시 내기(HJ07 → 11/24 → 11/25): 플레이어에게서 멀고, 진행 방향 앞쪽이 아니고, 화면 밖에 오래 있는 적은
    /// 풀로 돌려보내고 같은 종류를 진행 방향 앞 화면 밖에 새로 낸다 (체력·상태 처음부터 — 플레이어는 다른 곳에서 온 적을 아까 그 적으로 보지 않는다).
    /// 처치가 아니라 재등장 대기·처치 수에 안 센다. 쫓는 중이 아니면(공격·돌진·덮치기·붙잡기 등) 다음 검사 때 다시.
    /// </summary>
    public class SpawnDirector : MonoBehaviour
    {
        private const float OffscreenCheckInterval = 0.5f;
        // 화면 밖 자리를 이만큼 연달아 못 찾으면 화면 안 대비책을 쓴다 (한두 번 운 나쁘게 실패한 것으로 화면 안에 내지 않게)
        private const int FallbackAfterFailures = 3;
        // 진행 방향에서 이 각도(코사인) 안쪽에 있는 먼 적은 앞에서 다가오는 중이라 다시 내지 않는다 (cos 60°)
        private const float AheadCos = 0.5f;
        // 경로 따라 스폰할 때 목표 구역 거리 (두 구역 앞·뒤)
        private const int RouteGoalZones = 2;
        // 목표 구역까지 길이 화면 안에서 끝나면(화면 위쪽으로 곧게 뻗은 길) 이만큼 구역을 더 앞(뒤)으로 늘려 본다 (11/26 송재현)
        private const int RouteGoalExtraZones = 2;
        // 무리와 함께 낼 때(11/26 송재현) 마지막 잡몹 자리에서 흩뜨리는 반경과 NavMesh를 찾는 반경(m). 위치 찾기 여유값
        private const float EscortJitter = 1.5f;
        private const float EscortSampleRadius = 2f;
        private static readonly Vector3 FrontOnly = new Vector3(1f, 0f, 0f);
        private static readonly Vector3 SideOnly = new Vector3(0f, 1f, 0f);
        private static readonly Vector3 BackOnly = new Vector3(0f, 0f, 1f);

        [SerializeField] private GameConfig _config;
        [SerializeField] private EnemyPool _pool;

        [Header("디버그")]
        [Tooltip("켜면 모은 뼈 대신 아래 진행률을 쓴다")]
        [SerializeField] private bool _useDebugProgress;
        [SerializeField, Range(0f, 1f)] private float _debugProgress;

        private readonly Dictionary<EnemyType, float> _respawnReadyTime = new Dictionary<EnemyType, float>();
        private readonly List<int> _eligibleSpecials = new List<int>();
        private readonly TensionRhythm _rhythm = new TensionRhythm();
        private readonly DungeonRoute _route = new DungeonRoute();
        private readonly Queue<EnemyController> _relocateQueue = new Queue<EnemyController>();
        private readonly HashSet<EnemyController> _relocateQueued = new HashSet<EnemyController>();
        private SpawnPointFinder _finder;
        private Camera _camera;
        private float _progress = -1f;
        private float _refillTimer;
        private float _offscreenTimer;
        private float _lastSpecialSpawnTime = float.NegativeInfinity;
        // 이번 보충 때 더 낼 Minion 수, 특수 몬스터·폭탄병을 확인할 차례인지 (보충 간격마다 다시 정한다)
        private int _minionBudget;
        private bool _specialPending;
        private bool _bomberPending;
        // 마지막으로 잡몹을 낸 자리·시각. 특수 몬스터·폭탄병을 그 무리에 섞어 낸다 (SpawnTableData.EscortWindowSeconds)
        private Vector3 _lastMinionPoint;
        private float _lastMinionTime = float.NegativeInfinity;
        private int _offscreenFailures;
        // 앞·옆·뒤 차례 (가중 라운드 로빈). 평소 스폰과 다시 내기는 비중이 달라 따로 센다
        private readonly float[] _spawnTurns = new float[3];
        private readonly float[] _relocateTurns = new float[3];
        private readonly bool[] _triedDirection = new bool[3];
        // 이번 몰려오기(주기)에 낸 특수 몬스터 수와 그 주기 번호. 몰려오기를 다 잡았는지·더 낼지를 센다
        private int _waveCycle = -1;
        private int _waveSpawned;
        private bool _waveCleared;
        private float _peakHeldSeconds;
        // 진행 중인 습격 방 수 (RaidRoom이 BeginRaid/EndRaid로 센다)
        private int _raidDepth;
        private readonly List<EnemyController> _strayBuffer = new List<EnemyController>();
        // 탈출 버티기 중인지 (GimmickStarted/Ended(EscapeHold))
        private bool _escapeHold;

        /// <summary>습격 방이 적을 내는 중인지. 이 동안 평소 스폰과 템포 시계는 멈춘다.</summary>
        public bool IsRaidActive => _raidDepth > 0;

        /// <summary>탈출 버티기 중인지. 이 동안 몰려오기 강도로 고정된다.</summary>
        public bool IsEscapeHoldActive => _escapeHold;

        /// <summary>지금 템포 강도 0~1 (쉬는 전투 ↔ 몰려오는 전투). 탈출 버티기 중에는 1.</summary>
        public float Intensity => _escapeHold ? 1f : _rhythm.Intensity;

        /// <summary>스폰 기준 진행률 0~1. 맵 진행률 기준 (맵이 없으면 0).</summary>
        public float Progress => _useDebugProgress ? _debugProgress : Mathf.Max(0f, _progress);

        private void Awake()
        {
            _camera = Camera.main;

            if (_pool == null)
                Debug.LogError($"[SpawnDirector] {name}: EnemyPool이 비어 있습니다.", this);
            if (_config == null || _config.SpawnTable == null)
            {
                Debug.LogError($"[SpawnDirector] {name}: GameConfig 또는 SpawnTable이 비어 있습니다.", this);
                return;
            }

            // 스폰 거리·화면 여유·방향 비중은 SpawnTableData에서 읽는다
            _finder = new SpawnPointFinder(SpawnPointSettings.FromTable(_config.SpawnTable));
            AttackSlotManager.Configure(_config.SpawnTable);
        }

        // 생성기는 Awake에서 맵을 만들므로 Start에서 한 번만 찾는다 (다시 만들면 Generated로 진행 정보를 초기화)
        private void Start()
        {
            _route.Bind(FindFirstObjectByType<Generation.DungeonGenerator>());
        }

        private void OnDestroy()
        {
            _route.Unbind();
        }

        private void OnEnable()
        {
            GameEvents.EnemyKilled += OnEnemyKilled;
            GameEvents.GimmickStarted += OnGimmickStarted;
            GameEvents.GimmickEnded += OnGimmickEnded;
        }

        private void OnDisable()
        {
            GameEvents.EnemyKilled -= OnEnemyKilled;
            GameEvents.GimmickStarted -= OnGimmickStarted;
            GameEvents.GimmickEnded -= OnGimmickEnded;
        }

        // 탈출 버티기가 시작되면 몰려오기 강도로 고정하고 곧바로 보충한다
        private void OnGimmickStarted(GimmickKind kind)
        {
            if (kind != GimmickKind.EscapeHold)
                return;

            _escapeHold = true;
            _refillTimer = 0f;
        }

        // 버티기가 끝나면(문이 열림) 멈췄던 템포 시계를 그 자리부터 이어 간다
        private void OnGimmickEnded(GimmickKind kind, bool completed)
        {
            if (kind == GimmickKind.EscapeHold)
                _escapeHold = false;
        }

        private void Update()
        {
            if (_pool == null || _finder == null || !Party.HasPlayer)
                return;

            // 카메라가 이 컴포넌트보다 늦게 생기거나 바뀌면 Awake에서 못 잡으므로 없을 때마다 다시 찾는다
            if (_camera == null)
                _camera = Camera.main;

            SpawnTableData table = _config.SpawnTable;
            _route.Tick(Party.Player.Object.transform.position);
            UpdateProgress();
            // 습격 방이 적을 내는 동안에는 평소 스폰·템포 시계·다시 내기를 멈춘다 (끝나면 EndRaid가 이어 준다)
            if (_raidDepth > 0)
                return;
            // 일시정지(레벨업·튜토리얼 창, timeScale 0) 중에는 정해 둔 보충분도 내지 않는다
            if (Time.deltaTime <= 0f)
                return;
            // 던전 시작 카메라 연출(탈출구 → 플레이어) 동안은 적을 내지 않는다 (11/30 송재현)
            if (DungeonIntroCamera.IsPlaying)
                return;

            TickRhythm(Time.deltaTime, table);
            TickOffscreenCleanup(Time.deltaTime, table);

            _refillTimer -= Time.deltaTime;
            if (_refillTimer <= 0f)
            {
                _refillTimer = table.RefillInterval;
                // 사망 연출 중인 적은 빼고 센다 (연출 시간과 상관없이 처치하면 바로 보충)
                int missing = GetMinionTarget() - _pool.AliveCount(EnemyType.Minion);
                _minionBudget = missing > 0 ? Mathf.Min(missing, PickGroupSize(table)) : 0;
                _specialPending = true;
                _bomberPending = true;
            }

            SpawnOneThisFrame(table);
        }

        // 자리 찾기는 한 프레임에 한 번 (경로 계산이 비싸다). 할 일이 여럿이면 다음 프레임으로 넘긴다
        private void SpawnOneThisFrame(SpawnTableData table)
        {
            if (TryRelocateNext(table))
                return;

            float progress = Progress;
            // 무리와 함께 내기(11/26): 이번 보충의 잡몹을 먼저 다 내고, 특수 몬스터·폭탄병은 그 뒤에 마지막 잡몹 자리 근처에 낸다
            bool minionsFirst = table.EscortWindowSeconds > 0f && _minionBudget > 0
                && GetMinionTarget() > _pool.AliveCount(EnemyType.Minion);
            if (_specialPending && !minionsFirst)
            {
                _specialPending = false;
                if (TrySpawnSpecial(table, progress))
                    return;
            }

            if (_bomberPending && !minionsFirst)
            {
                _bomberPending = false;
                if (TrySpawnBomber(table, progress))
                    return;
            }

            if (_minionBudget <= 0)
                return;

            _minionBudget--;
            if (GetMinionTarget() > _pool.AliveCount(EnemyType.Minion))
                SpawnSingle(EnemyType.Minion, table, progress);
        }

        // 템포를 진행한다. 이번 몰려오기의 특수 몬스터를 다 잡았으면 곧장 내려가기로, 남아 있으면 몰려오기 끝에서 (최대 시간까지) 버틴다
        private void TickRhythm(float deltaTime, SpawnTableData table)
        {
            // 탈출 버티기 중에는 시계를 멈춘다 (강도는 Intensity에서 1로 본다)
            if (_escapeHold)
                return;

            // 시작 구역을 나가기 전엔 시계를 멈추고 주기 처음(쉬는 구간)의 강도만 계산한다
            if (!_route.LeftStart)
            {
                _rhythm.Tick(0f, table.TensionCurve, table.TensionCycleSeconds, table.PeakEndPosition, false);
                return;
            }

            if (_rhythm.Cycle != _waveCycle)
            {
                _waveCycle = _rhythm.Cycle;
                _waveSpawned = 0;
                _waveCleared = false;
                _peakHeldSeconds = 0f;
            }

            int alive = CountAliveSpecials(table);
            bool beforePeakEnd = _rhythm.CyclePosition < table.PeakEndPosition;
            // 이번 몫을 다 낸 뒤 다 잡았을 때만 끝낸다 (첫 마리만 잡고 바로 쉬지 않게)
            if (!_waveCleared && _waveSpawned > 0 && _waveSpawned >= WaveSize(table, Progress) && alive == 0 && beforePeakEnd)
            {
                // 몰려온 특수 몬스터를 다 막아 냈다: 쉬는 구간을 보상으로 준다
                _waveCleared = true;
                _rhythm.SkipTo(table.PeakEndPosition, table.TensionCycleSeconds);
            }

            // 아직 이번 몰려오기를 못 끝냈으면(남아 있거나, 몫을 아직 다 못 냈으면) 몰려오기 끝에서 버틴다
            bool unfinished = !_waveCleared && (alive > 0 || _waveSpawned < WaveSize(table, Progress));
            bool hold = unfinished && _peakHeldSeconds < table.PeakHoldMaxSeconds;
            _rhythm.Tick(deltaTime, table.TensionCurve, table.TensionCycleSeconds, table.PeakEndPosition, hold);
            if (_rhythm.IsHeld)
                _peakHeldSeconds += deltaTime;
        }

        // 이번 몰려오기에 낼 특수 몬스터 수: 해금됐고 풀 칸이 있는 종류 수 (최대 MaxSpecialAtOnce)
        private int WaveSize(SpawnTableData table, float progress)
        {
            IReadOnlyList<SpecialSpawnRule> rules = table.SpecialRules;
            int count = 0;
            for (int i = 0; i < rules.Count; i++)
            {
                if (progress >= rules[i].UnlockProgress && rules[i].MaxAtOnce > 0 && _pool.HasPool(rules[i].Type))
                    count++;
            }

            return Mathf.Min(count, table.MaxSpecialAtOnce);
        }

        private int CountAliveSpecials(SpawnTableData table)
        {
            IReadOnlyList<SpecialSpawnRule> rules = table.SpecialRules;
            int alive = 0;
            for (int i = 0; i < rules.Count; i++)
                alive += _pool.AliveCount(rules[i].Type);
            return alive;
        }

        // 맵 진행률이 바뀔 때만 진행률을 다시 알린다 (11/26: 모은 뼈 → 맵 진행률)
        private void UpdateProgress()
        {
            float progress = _route.MapProgress;
            if (Mathf.Approximately(progress, _progress))
                return;

            _progress = progress;
            GameEvents.RaiseProgressChanged(progress);
        }

        // 폭탄병은 일반 몹: 동시 최대 미만이면 보충 간격마다 한 마리씩. 자리를 찾아봤으면 true
        private bool TrySpawnBomber(SpawnTableData table, float progress)
        {
            if (progress < table.BomberUnlockProgress || !_pool.HasPool(EnemyType.Bomber))
                return false;
            if (Intensity < table.BomberMinIntensity)
                return false;
            if (_pool.AliveCount(EnemyType.Bomber) >= table.BomberMaxAtOnce)
                return false;
            if (_respawnReadyTime.TryGetValue(EnemyType.Bomber, out float readyAt) && Time.time < readyAt)
                return false;

            SpawnSingle(EnemyType.Bomber, table, progress);
            return true;
        }

        // 조건을 모두 만족하는 특수 몬스터 종류 중 하나를 한 마리 낸다 (보충 간격마다 한 번). 자리를 찾아봤으면 true
        private bool TrySpawnSpecial(SpawnTableData table, float progress)
        {
            if (Time.time < _lastSpecialSpawnTime + table.SpecialMinGapSeconds)
                return false;
            // 쉬는 전투에는 새 특수 몬스터를 내지 않는다 (몰려오는 전투 때 함께 온다)
            if (Intensity < table.SpecialMinIntensity)
                return false;
            // 이번 몰려오기 몫을 다 냈으면 더 내지 않는다 (잡을수록 계속 나오면 몰려오기가 끝나지 않는다).
            // 탈출 버티기 중에는 몫 없이 처치될 때마다 다시 낸다 (재등장 대기는 OnEnemyKilled)
            if (!_escapeHold && (_waveCleared || _waveSpawned >= WaveSize(table, progress)))
                return false;

            IReadOnlyList<SpecialSpawnRule> rules = table.SpecialRules;
            // 규칙은 종류마다 한 줄이라고 보고 종류별 살아 있는 수를 더한다
            if (CountAliveSpecials(table) >= table.MaxSpecialAtOnce)
                return false;

            _eligibleSpecials.Clear();
            for (int i = 0; i < rules.Count; i++)
            {
                SpecialSpawnRule rule = rules[i];
                if (progress < rule.UnlockProgress || !_pool.HasPool(rule.Type))
                    continue;
                if (_pool.AliveCount(rule.Type) >= rule.MaxAtOnce)
                    continue;
                if (_respawnReadyTime.TryGetValue(rule.Type, out float readyAt) && Time.time < readyAt)
                    continue;

                _eligibleSpecials.Add(i);
            }

            if (_eligibleSpecials.Count == 0)
                return false;

            SpecialSpawnRule pick = rules[_eligibleSpecials[Random.Range(0, _eligibleSpecials.Count)]];
            _eligibleSpecials.Clear();

            // 자리가 없으면 다음 보충 때 다시 (간격은 시작하지 않는다)
            if (SpawnSingle(pick.Type, table, progress))
            {
                _lastSpecialSpawnTime = Time.time;
                _waveSpawned++;
            }

            return true;
        }

        // 한 마리를 플레이어를 바라보게 낸다. 자리가 없거나 풀이 가득이면 false
        private bool SpawnSingle(EnemyType type, SpawnTableData table, float progress)
        {
            // 특수 몬스터·폭탄병은 방금 낸 잡몹 무리 속에 섞는다 (무리 없이 혼자 오면 쉽게 잡힌다)
            if (type != EnemyType.Minion && TryFindEscortPoint(table, out Vector3 escort))
                return SpawnAt(type, escort, table, progress) != null;

            if (!TryFindPoint(table.SpawnDirectionWeights, _spawnTurns, true, out Vector3 point))
                return false;

            return SpawnAt(type, point, table, progress) != null;
        }

        private EnemyController SpawnAt(EnemyType type, Vector3 point, SpawnTableData table, float progress)
        {
            var toPlayer = Vector3.ProjectOnPlane(Party.Player.Object.transform.position - point, Vector3.up);
            Quaternion facePlayer = toPlayer.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(toPlayer) : Quaternion.identity;
            float hpScale = table.GetHpMultiplier(table.GetSegmentIndex(progress));
            EnemyController enemy = _pool.Spawn(type, point, facePlayer, hpScale);
            if (enemy != null)
            {
                enemy.BeginApproach(table.ApproachSpeedMultiplier, table.ApproachMaxSeconds);
                if (type == EnemyType.Minion)
                {
                    _lastMinionPoint = point;
                    _lastMinionTime = Time.time;
                }
            }

            return enemy;
        }

        // 스폰 자리를 고를 때 넘기는 카메라. null = 화면 안에도 낸다 (11/26 송재현: 땅에서 솟는 등장 연출이 있어 화면 밖 규칙을 없앰).
        // 뒤처진 적 판정(IsOffscreen)은 스폰이 아니라서 계속 _camera를 쓴다
        private Camera SpawnCamera => null;

        // 마지막 잡몹이 EscortWindowSeconds 안에 나왔으면 그 근처 NavMesh 자리
        private bool TryFindEscortPoint(SpawnTableData table, out Vector3 point)
        {
            point = default;
            if (table.EscortWindowSeconds <= 0f || Time.time - _lastMinionTime > table.EscortWindowSeconds)
                return false;

            Vector2 jitter = Random.insideUnitCircle * EscortJitter;
            Vector3 candidate = _lastMinionPoint + new Vector3(jitter.x, 0f, jitter.y);
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, EscortSampleRadius, NavMesh.AllAreas))
                return false;
            // 흩뜨리다 벽·창살 너머로 넘어가거나 플레이어 코앞(스폰 거리 밖)이면 쓰지 않는다 → 보통 자리 찾기로
            if (NavMesh.Raycast(_lastMinionPoint, hit.position, out _, NavMesh.AllAreas)
                || !_finder.IsInDistanceRange(hit.position, Party.Player.Object.transform.position))
            {
                return false;
            }

            point = hit.position;
            return true;
        }

        // 화면 밖 자리. 앞·옆·뒤 중 차례가 가장 많이 쌓인 방향부터 찾고, 막혀 있으면 다음 방향으로 (성공한 방향만 차례를 쓴다).
        // 모든 방향을 못 찾았으면 연달아 실패한 횟수를 세고, allowFallback이면 화면 안 대비책
        private bool TryFindPoint(Vector3 directionWeights, float[] turns, bool allowFallback, out Vector3 point)
        {
            point = default;
            float total = directionWeights.x + directionWeights.y + directionWeights.z;
            if (total > 0f)
            {
                for (int i = 0; i < 3; i++)
                {
                    turns[i] += directionWeights[i];
                    _triedDirection[i] = directionWeights[i] <= 0f;
                }

                for (int tried = 0; tried < 3; tried++)
                {
                    int pick = -1;
                    for (int i = 0; i < 3; i++)
                    {
                        if (!_triedDirection[i] && (pick < 0 || turns[i] > turns[pick]))
                            pick = i;
                    }

                    if (pick < 0)
                        break;

                    _triedDirection[pick] = true;
                    if (TryFindInDirection(pick, out point))
                    {
                        turns[pick] -= total;
                        _offscreenFailures = 0;
                        return true;
                    }
                }
            }

            _offscreenFailures++;
            Transform player = Party.Player.Object.transform;
            return allowFallback && _offscreenFailures >= FallbackAfterFailures && _finder.TryFindFallback(player.position, out point);
        }

        // 0 = 앞(경로 앞 → 방향), 1 = 옆(방향), 2 = 뒤(경로 뒤 → 방향)
        private bool TryFindInDirection(int direction, out Vector3 point)
        {
            Transform player = Party.Player.Object.transform;
            if (direction != 1)
            {
                int sign = direction == 0 ? 1 : -1;
                for (int extra = 0; extra <= RouteGoalExtraZones; extra++)
                {
                    if (_route.TryGetRouteGoal(sign * (RouteGoalZones + extra), out Vector3 goal) && _finder.TryFindAlongRoute(player.position, goal, SpawnCamera, out point))
                        return true;
                }
            }

            Vector3 forward = _route.GetForward(player.position, player.forward);
            Vector3 weights = direction == 0 ? FrontOnly : direction == 1 ? SideOnly : BackOnly;
            return _finder.TryFind(player.position, forward, SpawnCamera, weights, out point);
        }

        // 특수 몬스터·폭탄병이 처치되면 그 종류의 재등장 대기를 시작한다 (다시 내기로 돌아간 것은 처치가 아니라 대기 없음)
        private void OnEnemyKilled(EnemyType type)
        {
            if (_config == null || _config.SpawnTable == null)
                return;

            SpawnTableData table = _config.SpawnTable;
            if (type == EnemyType.Bomber)
            {
                StartRespawnWait(type, table.BomberRespawnSeconds);
                return;
            }

            IReadOnlyList<SpecialSpawnRule> rules = table.SpecialRules;
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i].Type == type)
                {
                    StartRespawnWait(type, _escapeHold ? table.EscapeSpecialRespawnSeconds : rules[i].RespawnSeconds);
                    return;
                }
            }
        }

        private void StartRespawnWait(EnemyType type, float seconds)
        {
            float readyAt = Time.time + Mathf.Max(0f, seconds);
            if (!_respawnReadyTime.TryGetValue(type, out float current) || readyAt > current)
                _respawnReadyTime[type] = readyAt;
        }

        // ── 습격 방 (RaidRoom, 송재현 11/26) ──
        // 습격 방은 자기 방 안에 적을 직접 낸다. 그동안 평소 스폰을 멈추고, 다 막으면 몰려오기를 끝낸 것과 같이 쉬는 구간으로 넘긴다.
        // 체력 배율·특수 몬스터 해금·동시 최대는 평소 규칙(SpawnTableData)을 그대로 쓴다.

        /// <summary>습격을 시작한다. 평소 스폰·템포 시계·뒤처진 적 다시 내기를 멈춘다.</summary>
        public void BeginRaid()
        {
            _raidDepth++;
            _minionBudget = 0;
            _specialPending = false;
            _bomberPending = false;
        }

        /// <summary>
        /// 습격 방 밖에 있는 살아 있는 적을 처치한다 (11/27). 방 출구가 막히면 밖의 적은 들어오지 못하고 맴돌기만 하므로,
        /// 습격 중에는 방 안이 아닌 적을 모두 죽인다. isInsideRoom은 월드 좌표가 방 안인지 답한다. 죽인 수를 돌려준다.
        /// </summary>
        public int KillEnemiesOutside(System.Func<Vector3, bool> isInsideRoom)
        {
            if (_pool == null || isInsideRoom == null)
                return 0;

            // 처치 중 목록이 바뀔 수 있어 복사본으로 돈다
            _strayBuffer.Clear();
            _strayBuffer.AddRange(_pool.Active);
            int killed = 0;
            foreach (EnemyController enemy in _strayBuffer)
            {
                if (enemy == null || !enemy.Health.IsAlive || isInsideRoom(enemy.transform.position))
                    continue;

                if (enemy.Health.Kill())
                    killed++;
            }

            _strayBuffer.Clear();
            return killed;
        }

        /// <summary>
        /// 습격을 끝낸다. cleared(다 막음)면 이번 몰려오기를 끝낸 것으로 치고 다음 주기의 쉬는 구간부터 다시 시작한다.
        /// 흐지부지 끝났으면(방을 벗어남) 멈췄던 자리부터 그대로 이어 간다.
        /// </summary>
        public void EndRaid(bool cleared)
        {
            if (_raidDepth <= 0)
                return;

            _raidDepth--;
            if (_raidDepth > 0 || _config == null || _config.SpawnTable == null)
                return;

            SpawnTableData table = _config.SpawnTable;
            _refillTimer = table.RefillInterval;
            if (!cleared)
                return;

            // 몰려오기 끝(PeakEndPosition)은 아직 강도가 높으므로, 다음 주기 처음(쉬는 구간)부터 다시 센다.
            // 새 주기라서 몰려오기 몫은 TickRhythm이 새로 센다
            _rhythm.StartNextCycle(table.TensionCycleSeconds);
        }

        /// <summary>지금 진행 구간의 잡몹 동시 수 (템포 강도를 곱하기 전). 습격 무리 크기의 기준.</summary>
        public int SegmentMinionCount
        {
            get
            {
                if (_config == null || _config.SpawnTable == null)
                    return 0;
                SpawnTableData table = _config.SpawnTable;
                return table.GetSegment(table.GetSegmentIndex(Progress)).MinionCount;
            }
        }

        /// <summary>
        /// 습격에 섞을 특수 몬스터 종류를 고른다. 진행률로 해금됐고, 그 종류·특수 전체 동시 최대 미만이고, 풀 칸이 있는 종류 중 무작위.
        /// 처치 후 재등장 대기와 특수끼리 간격은 보지 않는다 (습격은 따로 정한 사건).
        /// </summary>
        public bool TryPickRaidSpecial(out EnemyType type)
        {
            type = default;
            if (_config == null || _config.SpawnTable == null)
                return false;

            SpawnTableData table = _config.SpawnTable;
            if (CountAliveSpecials(table) >= table.MaxSpecialAtOnce)
                return false;

            float progress = Progress;
            IReadOnlyList<SpecialSpawnRule> rules = table.SpecialRules;
            _eligibleSpecials.Clear();
            for (int i = 0; i < rules.Count; i++)
            {
                SpecialSpawnRule rule = rules[i];
                if (progress >= rule.UnlockProgress && _pool.HasPool(rule.Type) && _pool.AliveCount(rule.Type) < rule.MaxAtOnce)
                    _eligibleSpecials.Add(i);
            }

            if (_eligibleSpecials.Count == 0)
                return false;

            type = rules[_eligibleSpecials[Random.Range(0, _eligibleSpecials.Count)]].Type;
            _eligibleSpecials.Clear();
            return true;
        }

        /// <summary>
        /// 습격 적 한 마리를 그 자리에 낸다 (땅에서 솟아나는 등장은 평소와 같다). 체력 배율은 진행 구간을 따르고,
        /// 방 안에서 바로 덤비므로 천천히 다가오기(BeginApproach)는 켜지 않는다. 풀이 가득이면 null.
        /// </summary>
        public EnemyController SpawnRaidEnemy(EnemyType type, Vector3 point)
        {
            if (_pool == null || _config == null || _config.SpawnTable == null || !Party.HasPlayer)
                return null;

            SpawnTableData table = _config.SpawnTable;
            var toPlayer = Vector3.ProjectOnPlane(Party.Player.Object.transform.position - point, Vector3.up);
            Quaternion facePlayer = toPlayer.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(toPlayer) : Quaternion.identity;
            float hpScale = table.GetHpMultiplier(table.GetSegmentIndex(Progress));
            EnemyController enemy = _pool.Spawn(type, point, facePlayer, hpScale);
            // 특수 몬스터를 냈으면 습격이 끝난 직후 평소 특수 몬스터가 곧장 겹쳐 나오지 않게 간격을 다시 센다
            if (enemy != null && type != EnemyType.Minion && type != EnemyType.Bomber)
                _lastSpecialSpawnTime = Time.time;
            return enemy;
        }

        [ContextMenu("Spawn Minion Now")]
        private void SpawnMinionNow()
        {
            if (_finder != null && Party.HasPlayer)
                SpawnSingle(EnemyType.Minion, _config.SpawnTable, Progress);
        }

        private static int PickGroupSize(SpawnTableData table)
        {
            Vector2Int range = table.GroupSizeRange;
            return Random.Range(range.x, Mathf.Max(range.x, range.y) + 1);
        }

        // 진행률 구간의 목표 수 × 템포 강도 (쉬는 전투에도 적어도 1마리)
        private int GetMinionTarget()
        {
            SpawnTableData table = _config.SpawnTable;
            int baseCount = table.GetSegment(table.GetSegmentIndex(Progress)).MinionCount;
            return Mathf.Max(1, Mathf.RoundToInt(baseCount * Intensity));
        }

        // 0.5초마다 활성 적을 훑는다. 뒤처져(멀고·앞쪽이 아니고·화면 밖) 있거나, 길이 끊겨(닫힌 벽·문 너머) 화면 밖에 갇혀 있으면
        // 시간을 쌓고, 아니면 0으로 돌린다. 오래 그런 적은 다시 낼 줄에 넣는다 (실제로 다시 내는 것은 한 프레임에 한 마리)
        private void TickOffscreenCleanup(float deltaTime, SpawnTableData table)
        {
            _offscreenTimer -= deltaTime;
            if (_offscreenTimer > 0f)
                return;
            _offscreenTimer += OffscreenCheckInterval;

            if (_camera == null)
                return;

            Transform player = Party.Player.Object.transform;
            Vector3 forward = _route.GetForward(player.position, player.forward);
            IReadOnlyList<EnemyController> active = _pool.Active;
            for (int i = 0; i < active.Count; i++)
            {
                EnemyController enemy = active[i];
                // 사망 연출 중인 적은 DeadState가 돌려보낸다
                bool stuck = enemy.Motor.HasPartialPath && IsOffscreen(enemy.transform.position, table);
                if (!enemy.Health.IsAlive || !(stuck || IsLeftBehind(enemy.transform.position, player.position, forward, table)))
                {
                    enemy.OffscreenSeconds = 0f;
                    continue;
                }

                enemy.OffscreenSeconds += OffscreenCheckInterval;
                if (enemy.OffscreenSeconds >= table.OffscreenDespawnSeconds && _relocateQueued.Add(enemy))
                    _relocateQueue.Enqueue(enemy);
            }
        }

        // 줄에서 하나 꺼내 진행 방향 앞에 같은 종류를 새로 낸다. 자리를 찾아봤으면 true
        private bool TryRelocateNext(SpawnTableData table)
        {
            while (_relocateQueue.Count > 0)
            {
                EnemyController enemy = _relocateQueue.Dequeue();
                _relocateQueued.Remove(enemy);
                // 그새 죽었거나 풀로 돌아갔거나 따라잡았으면 건너뛴다
                if (enemy == null || !enemy.isActiveAndEnabled || !enemy.Health.IsAlive
                    || enemy.OffscreenSeconds < table.OffscreenDespawnSeconds)
                {
                    continue;
                }

                // 쫓는 중인 적만 (공격·돌진·덮치기·붙잡기 등 하던 일은 끝난 뒤 다음 검사 때)
                IEnemyState state = enemy.CurrentState;
                if (state != enemy.ChaseState && state != enemy.Behaviour.SlotWaitState)
                    continue;

                // 다시 낼 때 비중(앞·옆)으로. 화면 안 대비책은 쓰지 않는다 (못 찾으면 다음 검사 때 다시)
                if (!TryFindPoint(table.RelocateDirectionWeights, _relocateTurns, false, out Vector3 point))
                    return true;

                EnemyType type = enemy.Type;
                _pool.Despawn(enemy);
                SpawnAt(type, point, table, Progress);
                return true;
            }

            return false;
        }

        // 멀고, 진행 방향 앞쪽(다가오는 중)이 아니고, 화면 밖이면 뒤처진 것
        private bool IsLeftBehind(Vector3 position, Vector3 player, Vector3 forward, SpawnTableData table)
        {
            Vector3 offset = position - player;
            offset.y = 0f;
            float distance = table.OffscreenDespawnDistance;
            if (offset.sqrMagnitude <= distance * distance)
                return false;
            if (Vector3.Dot(offset.normalized, forward) > AheadCos)
                return false;

            return IsOffscreen(position, table);
        }

        private bool IsOffscreen(Vector3 position, SpawnTableData table)
        {
            // Renderer.isVisible은 씬 뷰 카메라에도 true가 되므로 게임 카메라 뷰포트로 검사한다
            Vector3 viewport = _camera.WorldToViewportPoint(position);
            float min = -table.OffscreenViewportMargin;
            float max = 1f + table.OffscreenViewportMargin;
            bool isVisible = viewport.z > 0f
                && viewport.x >= min && viewport.x <= max
                && viewport.y >= min && viewport.y <= max;
            return !isVisible;
        }
    }
}
