using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 진행률에 맞춰 적을 스폰한다 (씬에 하나). 진행률 = 이번 판에 모은 뼈 ÷ BoneEconomyData.FullDifficultyBones (BoneWallet.Difficulty, 11/23 성장 개편).
    /// 진행률이 바뀌면 GameEvents.ProgressChanged로 알린다.
    /// Minion: 진행률 구간(SpawnTableData 구간)의 목표 수를 유지하도록 묶음 단위로 보충한다.
    /// 특수 몬스터(공식 HJ19·HJ21, 11/24): 종류별 규칙(SpawnTableData.SpecialRules)대로 한 마리씩 낸다.
    /// 등장 진행률 이상 · 그 종류 동시 최대 미만 · 특수 전체 동시 최대 미만 · 특수끼리 최소 간격 지남 · 그 종류 처치 후 재등장 대기 지남이면
    /// 그중 무작위로 하나를 낸다. 풀 칸이 없는 종류는 건너뛴다.
    /// 폭탄병: 일반 몹 취급. 등장 진행률 이상이면 동시 최대 수까지 한 마리씩 채우고, 처치되면 BomberRespawnSeconds 뒤에 다시 낸다 (특수 최대·간격에 세지 않음).
    /// 템포(공식 HJ23 리듬, 11/24): TensionRhythm의 강도(SpawnTableData.TensionCurve)를 Minion 목표 수에 곱하고, 특수 몬스터·폭탄병은
    /// 강도가 기준 이상(몰려오는 전투)일 때만 새로 낸다. 이미 나온 적은 그대로 두므로 쉬는 구간에도 남은 적과는 싸운다.
    /// 몰려오기 끝내기(11/24): 몰려오기마다 낼 특수 몬스터 수(해금된 종류 수, 최대 MaxSpecialAtOnce)를 정하고, 그만큼 낸 뒤
    /// 다 잡으면 곧장 내려가기 → 쉬기로 넘어간다. 못 잡으면 몰려오기 끝(PeakEndPosition)에서 PeakHoldMaxSeconds까지 버틴 뒤 넘어간다.
    /// 자연스러운 접근(11/24): 새로 낸 적은 대상을 알아채기 전까지 천천히 다가온다 (EnemyController.BeginApproach).
    /// 구역 습격(공식 HJ23-1/2)은 나중에 얹는다.
    /// HJ07 → 11/24: 플레이어에게서 멀고 화면 밖에 오래 있는 적은 풀로 돌려보내지 않고 가까운 화면 밖 자리로 옮긴다
    /// (체력·상태 그대로). 쫓는 중이 아니면(공격·돌진·덮치기·붙잡기 등) 끝날 때까지 기다린다. 자리를 못 찾으면 다음 검사 때 다시.
    /// </summary>
    public class SpawnDirector : MonoBehaviour
    {
        private const float GroupSampleRadius = 1f;
        private const int GroupScatterAttempts = 4;
        private const float OffscreenCheckInterval = 0.5f;

        [SerializeField] private GameConfig _config;
        [SerializeField] private EnemyPool _pool;

        [Header("디버그")]
        [Tooltip("켜면 모은 뼈 대신 아래 진행률을 쓴다")]
        [SerializeField] private bool _useDebugProgress;
        [SerializeField, Range(0f, 1f)] private float _debugProgress;

        private readonly Dictionary<EnemyType, float> _respawnReadyTime = new Dictionary<EnemyType, float>();
        private readonly List<int> _eligibleSpecials = new List<int>();
        private readonly TensionRhythm _rhythm = new TensionRhythm();
        private SpawnPointFinder _finder;
        private Camera _camera;
        private float _progress = -1f;
        private float _refillTimer;
        private float _offscreenTimer;
        private float _lastSpecialSpawnTime = float.NegativeInfinity;
        // 이번 몰려오기(주기)에 낸 특수 몬스터 수와 그 주기 번호. 몰려오기를 다 잡았는지·더 낼지를 센다
        private int _waveCycle = -1;
        private int _waveSpawned;
        private bool _waveCleared;
        private float _peakHeldSeconds;

        /// <summary>지금 템포 강도 0~1 (쉬는 전투 ↔ 몰려오는 전투).</summary>
        public float Intensity => _rhythm.Intensity;

        /// <summary>스폰 기준 진행률 0~1. 이번 판에 모은 뼈 기준 (BoneWallet이 없으면 0).</summary>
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

        private void OnEnable()
        {
            GameEvents.EnemyKilled += OnEnemyKilled;
        }

        private void OnDisable()
        {
            GameEvents.EnemyKilled -= OnEnemyKilled;
        }

        private void Update()
        {
            if (_pool == null || _finder == null || !Party.HasPlayer)
                return;

            SpawnTableData table = _config.SpawnTable;
            UpdateProgress();
            TickRhythm(Time.deltaTime, table);
            TickOffscreenCleanup(Time.deltaTime, table);

            _refillTimer -= Time.deltaTime;
            if (_refillTimer > 0f)
                return;
            _refillTimer = table.RefillInterval;

            // 사망 연출 중인 적은 빼고 센다 (연출 시간과 상관없이 처치하면 바로 보충)
            int missing = GetMinionTarget() - _pool.AliveCount(EnemyType.Minion);
            if (missing > 0)
                SpawnMinionGroup(Mathf.Min(missing, PickGroupSize(table)));

            float progress = Progress;
            TrySpawnBomber(table, progress);
            TrySpawnSpecial(table, progress);
        }

        // 템포를 진행한다. 이번 몰려오기의 특수 몬스터를 다 잡았으면 곧장 내려가기로, 남아 있으면 몰려오기 끝에서 (최대 시간까지) 버틴다
        private void TickRhythm(float deltaTime, SpawnTableData table)
        {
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

        // 모은 뼈가 바뀔 때만 진행률을 다시 알린다 (11/23까지는 임시 TempSpecialSpawner가 하던 일)
        private void UpdateProgress()
        {
            BoneWallet wallet = BoneWallet.Current;
            float progress = wallet != null ? wallet.Difficulty : 0f;
            if (Mathf.Approximately(progress, _progress))
                return;

            _progress = progress;
            GameEvents.RaiseProgressChanged(progress);
        }

        // 폭탄병은 일반 몹: 동시 최대 미만이면 보충 간격마다 한 마리씩
        private void TrySpawnBomber(SpawnTableData table, float progress)
        {
            if (progress < table.BomberUnlockProgress || !_pool.HasPool(EnemyType.Bomber))
                return;
            if (_rhythm.Intensity < table.BomberMinIntensity)
                return;
            if (_pool.AliveCount(EnemyType.Bomber) >= table.BomberMaxAtOnce)
                return;
            if (_respawnReadyTime.TryGetValue(EnemyType.Bomber, out float readyAt) && Time.time < readyAt)
                return;

            SpawnSingle(EnemyType.Bomber, table, progress);
        }

        // 조건을 모두 만족하는 특수 몬스터 종류 중 하나를 한 마리 낸다 (보충 간격마다 한 번)
        private void TrySpawnSpecial(SpawnTableData table, float progress)
        {
            if (Time.time < _lastSpecialSpawnTime + table.SpecialMinGapSeconds)
                return;
            // 쉬는 전투에는 새 특수 몬스터를 내지 않는다 (몰려오는 전투 때 함께 온다)
            if (_rhythm.Intensity < table.SpecialMinIntensity)
                return;
            // 이번 몰려오기 몫을 다 냈으면 더 내지 않는다 (잡을수록 계속 나오면 몰려오기가 끝나지 않는다)
            if (_waveCleared || _waveSpawned >= WaveSize(table, progress))
                return;

            IReadOnlyList<SpecialSpawnRule> rules = table.SpecialRules;
            // 규칙은 종류마다 한 줄이라고 보고 종류별 살아 있는 수를 더한다
            if (CountAliveSpecials(table) >= table.MaxSpecialAtOnce)
                return;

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
                return;

            SpecialSpawnRule pick = rules[_eligibleSpecials[Random.Range(0, _eligibleSpecials.Count)]];
            _eligibleSpecials.Clear();

            // 자리가 없으면 다음 보충 때 다시 (간격은 시작하지 않는다)
            if (SpawnSingle(pick.Type, table, progress))
            {
                _lastSpecialSpawnTime = Time.time;
                _waveSpawned++;
            }
        }

        // 한 마리를 플레이어를 바라보게 낸다. 자리가 없거나 풀이 가득이면 false
        private bool SpawnSingle(EnemyType type, SpawnTableData table, float progress)
        {
            if (_camera == null)
                _camera = Camera.main;

            Transform player = Party.Player.Object.transform;
            if (!_finder.TryFind(player.position, player.forward, _camera, out Vector3 point))
                return false;

            var facePlayer = Quaternion.LookRotation(Vector3.ProjectOnPlane(player.position - point, Vector3.up));
            float hpScale = table.GetHpMultiplier(table.GetSegmentIndex(progress));
            EnemyController enemy = _pool.Spawn(type, point, facePlayer, hpScale);
            if (enemy == null)
                return false;

            enemy.BeginApproach(table.ApproachSpeedMultiplier, table.ApproachMaxSeconds);
            return true;
        }

        // 특수 몬스터·폭탄병이 처치되면 그 종류의 재등장 대기를 시작한다 (화면 밖 정리로 돌아간 것은 처치가 아니라 대기 없음)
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
                    StartRespawnWait(type, rules[i].RespawnSeconds);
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

        [ContextMenu("Spawn Minion Group Now")]
        private void SpawnMinionGroupNow()
        {
            if (_finder != null)
                SpawnMinionGroup(PickGroupSize(_config.SpawnTable));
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
            return Mathf.Max(1, Mathf.RoundToInt(baseCount * _rhythm.Intensity));
        }

        private void SpawnMinionGroup(int count)
        {
            if (count <= 0 || !Party.HasPlayer)
                return;

            Transform player = Party.Player.Object.transform;
            // TODO(HJ21): ‘앞’은 플레이어가 보는 방향이 아니라 진행 방향이어야 한다 (JH16 진행률과 확인)
            if (!_finder.TryFind(player.position, player.forward, _camera, out Vector3 anchor))
                return;

            SpawnTableData table = _config.SpawnTable;
            float hpScale = table.GetHpMultiplier(table.GetSegmentIndex(Progress));
            var facePlayer = Quaternion.LookRotation(Vector3.ProjectOnPlane(player.position - anchor, Vector3.up));

            for (int i = 0; i < count; i++)
            {
                Vector3 position = PickGroupMemberPosition(anchor, player.position);
                EnemyController enemy = _pool.Spawn(EnemyType.Minion, position, facePlayer, hpScale);
                if (enemy == null)
                    return;    // 풀 최대 수 도달
                enemy.BeginApproach(table.ApproachSpeedMultiplier, table.ApproachMaxSeconds);
            }
        }

        // 묶음 기준점 주변에 흩뿌리되, 흩뿌린 결과가 스폰 거리 범위를 벗어나면 버린다.
        // 기준점은 SpawnPointFinder가 범위 안을 보장하므로, 마땅한 자리가 없으면 기준점을 쓴다.
        private Vector3 PickGroupMemberPosition(Vector3 anchor, Vector3 playerPosition)
        {
            float scatterRadius = _config.SpawnTable.GroupScatterRadius;
            for (int attempt = 0; attempt < GroupScatterAttempts; attempt++)
            {
                Vector2 scatter = Random.insideUnitCircle * scatterRadius;
                Vector3 candidate = anchor + new Vector3(scatter.x, 0f, scatter.y);
                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, GroupSampleRadius, NavMesh.AllAreas))
                    continue;

                // 기준점에서 NavMesh로 곧장 이어지지 않는 자리(창살 너머 감옥 안, 벽 너머)는 버린다
                if (NavMesh.Raycast(anchor, hit.position, out _, NavMesh.AllAreas))
                    continue;

                if (_finder.IsInDistanceRange(hit.position, playerPosition))
                    return hit.position;
            }

            return anchor;
        }

        // 0.5초마다 활성 적을 훑는다. 멀고 화면 밖이면 시간을 쌓고, 가깝거나 보이면 0으로 돌린다
        private void TickOffscreenCleanup(float deltaTime, SpawnTableData table)
        {
            _offscreenTimer -= deltaTime;
            if (_offscreenTimer > 0f)
                return;
            _offscreenTimer += OffscreenCheckInterval;

            // 카메라가 이 컴포넌트보다 늦게 생기거나 바뀌면 Awake에서 못 잡으므로 없을 때마다 다시 찾는다
            if (_camera == null)
                _camera = Camera.main;
            if (_camera == null)
                return;

            Vector3 player = Party.Player.Object.transform.position;
            IReadOnlyList<EnemyController> active = _pool.Active;
            // Despawn이 목록에서 빼므로 뒤에서부터 돈다
            for (int i = active.Count - 1; i >= 0; i--)
            {
                EnemyController enemy = active[i];
                // 사망 연출 중인 적은 DeadState가 돌려보낸다
                if (!enemy.Health.IsAlive || !IsFarAndOffscreen(enemy.transform.position, player, table))
                {
                    enemy.OffscreenSeconds = 0f;
                    continue;
                }

                enemy.OffscreenSeconds += OffscreenCheckInterval;
                if (enemy.OffscreenSeconds >= table.OffscreenDespawnSeconds)
                    TryRelocate(enemy, table);
            }
        }

        // 쫓는 중인 적만 옮긴다 (공격·돌진·덮치기·붙잡기·심지 등 하던 일은 끝난 뒤에). 체력·상태는 그대로
        private void TryRelocate(EnemyController enemy, SpawnTableData table)
        {
            IEnemyState state = enemy.CurrentState;
            if (state != enemy.ChaseState && state != enemy.Behaviour.SlotWaitState)
                return;

            Transform player = Party.Player.Object.transform;
            if (!_finder.TryFind(player.position, player.forward, _camera, out Vector3 point))
                return;

            var facePlayer = Quaternion.LookRotation(Vector3.ProjectOnPlane(player.position - point, Vector3.up));
            enemy.Relocate(point, facePlayer);
            enemy.BeginApproach(table.ApproachSpeedMultiplier, table.ApproachMaxSeconds);
        }

        private bool IsFarAndOffscreen(Vector3 position, Vector3 player, SpawnTableData table)
        {
            Vector3 offset = position - player;
            offset.y = 0f;
            float distance = table.OffscreenDespawnDistance;
            if (offset.sqrMagnitude <= distance * distance)
                return false;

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
