using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 임시 특수 몬스터 스폰 (11/23, PM 임시 구현). 특수 몬스터 등장 규칙(HJ19)이 들어오기 전까지 김호준 파트의 적 4종을 실제 게임에서 볼 수 있게 한다.
    /// - 판이 시작되고 SpecialMinGapSeconds가 지나면 Brute → Rogue → Bomber → Wizard 순서로 하나씩 돌아가며 내보낸다.
    /// - 다음 특수 몬스터까지 SpecialMinGapSeconds를 기다리고, 특수 몬스터(4종 합계)가 MaxSpecialAtOnce만큼 살아 있으면 쉰다.
    /// - 자리는 Minion과 같은 규칙(SpawnPointFinder: 플레이어에게서 일정 거리, 화면 밖)으로 고른다.
    /// - 난이도(진행률): 이번 판에 모은 뼈(BoneWallet.TotalCollected) ÷ BoneEconomyData.FullDifficultyBones (11/23 성장 개편, 예전엔 레벨·구출 수).
    ///   이 값을 GameEvents.ProgressChanged로 알려 SpawnDirector가 SpawnTable 구간대로 Minion 목표 수(10 → 20)와 체력 배율을 올리고,
    ///   특수 몬스터 동시 최대도 1 → MaxSpecialAtOnce로 늘리며 체력 배율을 같이 받는다.
    /// 수치는 모두 SpawnTableData·BoneEconomyData에서 읽는다. HJ19·HJ21이 들어오면 이 컴포넌트를 Run 프리팹에서 빼고 지운다.
    /// 11/24: 정식 스폰(SpawnDirector의 특수 몬스터·폭탄병 규칙, 진행률 알림)으로 대체됐다. Run 프리팹(재현님)은 건드리지 않고
    /// 시작할 때 스스로 꺼진다. Run 프리팹에서 컴포넌트를 빼면 이 파일도 지운다.
    /// </summary>
    public class TempSpecialSpawner : MonoBehaviour
    {
        // 정식 스폰과 겹쳐 특수 몬스터가 두 배로 나오지 않게 항상 끈다
        private static readonly bool Replaced = true;

        private static readonly EnemyType[] Order = { EnemyType.Brute, EnemyType.Rogue, EnemyType.Bomber, EnemyType.Wizard };

        [SerializeField] private GameConfig _config;
        [SerializeField] private EnemyPool _pool;

        private SpawnPointFinder _finder;
        private Camera _camera;
        private float _timer;
        private int _next;
        private float _progress = -1f;
        private float _lastLogged;

        /// <summary>임시 진행률 0~1 (레벨·구출 동료 수 평균).</summary>
        public float Progress => Mathf.Max(0f, _progress);

        /// <summary>지금 진행률에서 특수 몬스터 동시 최대 (1 ~ MaxSpecialAtOnce).</summary>
        public int SpecialCap => Mathf.Clamp(Mathf.CeilToInt(_config.SpawnTable.MaxSpecialAtOnce * Progress), 1, Mathf.Max(1, _config.SpawnTable.MaxSpecialAtOnce));

        private void Awake()
        {
            if (Replaced)
            {
                enabled = false;
                return;
            }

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
                SpawnTableData table = _config.SpawnTable;
                float hpScale = table.GetHpMultiplier(table.GetSegmentIndex(Progress));
                if (_pool.Spawn(type, position, facePlayer, hpScale) != null)
                {
                    Debug.Log($"[TempSpecialSpawner] {type} 등장", this);
                    return true;
                }
            }

            return false;
        }

        // 모은 뼈가 바뀔 때만 진행률을 다시 알린다
        private void UpdateProgress()
        {
            BoneWallet wallet = BoneWallet.Current;
            float progress = wallet != null ? wallet.Difficulty : 0f;
            if (Mathf.Approximately(progress, _progress))
            {
                return;
            }

            bool firstReport = _progress < 0f;
            _progress = progress;
            GameEvents.RaiseProgressChanged(progress);
            if (firstReport || Mathf.FloorToInt(progress * 10f) != Mathf.FloorToInt(_lastLogged * 10f))
            {
                _lastLogged = progress;
                Debug.Log($"[TempSpecialSpawner] 진행률 {progress:F2} (모은 뼈 {wallet?.TotalCollected ?? 0}) → 특수 동시 최대 {SpecialCap}", this);
            }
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
