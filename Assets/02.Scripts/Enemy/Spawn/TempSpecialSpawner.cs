using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 임시 특수 몬스터 스폰 (11/23, PM 임시 구현). 특수 몬스터 등장 규칙(HJ19)이 들어오기 전까지 김호준 파트의 적 4종을 실제 게임에서 볼 수 있게 한다.
    /// - 판이 시작되고 SpecialMinGapSeconds가 지나면 Brute → Rogue → Bomber → Wizard 순서로 하나씩 돌아가며 내보낸다.
    /// - 다음 특수 몬스터까지 SpecialMinGapSeconds를 기다리고, 특수 몬스터(4종 합계)가 MaxSpecialAtOnce만큼 살아 있으면 쉰다.
    /// - 자리는 Minion과 같은 규칙(SpawnPointFinder: 플레이어에게서 일정 거리, 화면 밖)으로 고른다.
    /// - 난이도(임시 진행률): 플레이어 레벨(1 → LevelTable 최대)과 구출한 동료 수(0 → 감옥 수)를 각각 0~1로 보고 평균한다.
    ///   이 값을 GameEvents.ProgressChanged로 알려 SpawnDirector가 SpawnTable 구간대로 Minion 목표 수(10 → 20)를 늘리고,
    ///   특수 몬스터 동시 최대도 1 → MaxSpecialAtOnce로 늘린다. (예전 진행률 JH16을 경험치로 바꾼 뒤 아무도 진행률을 알리지 않아 Minion이 10마리에 머물렀다)
    /// 수치는 모두 SpawnTableData·LevelTableData에서 읽는다. HJ19·HJ21이 들어오면 이 컴포넌트를 Run 프리팹에서 빼고 지운다.
    /// </summary>
    public class TempSpecialSpawner : MonoBehaviour
    {
        private static readonly EnemyType[] Order = { EnemyType.Brute, EnemyType.Rogue, EnemyType.Bomber, EnemyType.Wizard };

        [SerializeField] private GameConfig _config;
        [SerializeField] private EnemyPool _pool;

        private SpawnPointFinder _finder;
        private Camera _camera;
        private DungeonLayout _layout;
        private float _timer;
        private int _next;
        private float _progress = -1f;

        /// <summary>임시 진행률 0~1 (레벨·구출 동료 수 평균).</summary>
        public float Progress => Mathf.Max(0f, _progress);

        /// <summary>지금 진행률에서 특수 몬스터 동시 최대 (1 ~ MaxSpecialAtOnce).</summary>
        public int SpecialCap => Mathf.Clamp(Mathf.CeilToInt(_config.SpawnTable.MaxSpecialAtOnce * Progress), 1, Mathf.Max(1, _config.SpawnTable.MaxSpecialAtOnce));

        private void Awake()
        {
            if (_pool == null || _config == null || _config.SpawnTable == null)
            {
                Debug.LogError($"[TempSpecialSpawner] {name}: EnemyPool 또는 GameConfig(SpawnTable)가 비어 있습니다.", this);
                enabled = false;
                return;
            }

            _finder = new SpawnPointFinder(SpawnPointSettings.FromTable(_config.SpawnTable));
            _timer = _config.SpawnTable.SpecialMinGapSeconds;
        }

        private void Update()
        {
            if (!Party.HasPlayer)
            {
                return;
            }

            UpdateProgress();

            _timer -= Time.deltaTime;
            if (_timer > 0f)
            {
                return;
            }

            SpawnTableData table = _config.SpawnTable;
            if (CountAliveSpecials() >= SpecialCap)
            {
                return;   // 자리가 날 때까지 매 프레임 다시 본다 (세는 비용은 종류 4번 순회)
            }

            if (TrySpawnNext())
            {
                _timer = table.SpecialMinGapSeconds;
            }
        }

        [ContextMenu("Spawn Next Special Now")]
        private void SpawnNow()
        {
            TrySpawnNext();
        }

        private bool TrySpawnNext()
        {
            if (_camera == null)
            {
                _camera = Camera.main;
            }

            Transform player = Party.Player.Object.transform;
            if (!_finder.TryFind(player.position, player.forward, _camera, out Vector3 position))
            {
                return false;
            }

            // 풀이 가득 찬 종류는 건너뛰고 다음 종류를 시도한다
            for (int i = 0; i < Order.Length; i++)
            {
                EnemyType type = Order[_next];
                _next = (_next + 1) % Order.Length;
                var facePlayer = Quaternion.LookRotation(Vector3.ProjectOnPlane(player.position - position, Vector3.up));
                if (_pool.Spawn(type, position, facePlayer) != null)
                {
                    Debug.Log($"[TempSpecialSpawner] {type} 등장", this);
                    return true;
                }
            }

            return false;
        }

        // 레벨과 구출 동료 수가 바뀔 때만 진행률을 다시 알린다 (정수 두 개 비교라 매 프레임 봐도 싸다)
        private void UpdateProgress()
        {
            if (_layout == null)
            {
                _layout = FindFirstObjectByType<DungeonLayout>();   // 판마다 한 번
            }

            int maxLevel = _config.LevelTable != null ? _config.LevelTable.MaxLevel : 1;
            ILeveling leveling = Party.Player.Leveling;
            float levelRatio = leveling != null && maxLevel > 1 ? Mathf.Clamp01((leveling.Level - 1f) / (maxLevel - 1f)) : 0f;

            int jails = _layout != null ? _layout.JailPoints.Count : 0;
            int companions = Party.Members.Count - 1;   // 파티 = 플레이어 + 구출한 동료
            float companionRatio = jails > 0 ? Mathf.Clamp01((float)companions / jails) : 0f;

            float progress = (levelRatio + companionRatio) * 0.5f;   // 두 값의 평균
            if (Mathf.Approximately(progress, _progress))
            {
                return;
            }

            _progress = progress;
            GameEvents.RaiseProgressChanged(progress);
            Debug.Log($"[TempSpecialSpawner] 진행률 {progress:F2} (레벨 {leveling?.Level}/{maxLevel}, 동료 {companions}/{jails}) → 특수 동시 최대 {SpecialCap}", this);
        }

        private int CountAliveSpecials()
        {
            int count = 0;
            foreach (EnemyType type in Order)
            {
                count += _pool.AliveCount(type);
            }

            return count;
        }
    }
}
