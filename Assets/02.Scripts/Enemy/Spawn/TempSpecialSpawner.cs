using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 임시 특수 몬스터 스폰 (11/23, PM 임시 구현). 특수 몬스터 등장 규칙(HJ19)이 들어오기 전까지 김호준 파트의 적 4종을 실제 게임에서 볼 수 있게 한다.
    /// - 판이 시작되고 SpecialMinGapSeconds가 지나면 Brute → Rogue → Bomber → Wizard 순서로 하나씩 돌아가며 내보낸다.
    /// - 다음 특수 몬스터까지 SpecialMinGapSeconds를 기다리고, 특수 몬스터(4종 합계)가 MaxSpecialAtOnce만큼 살아 있으면 쉰다.
    /// - 자리는 Minion과 같은 규칙(SpawnPointFinder: 플레이어에게서 일정 거리, 화면 밖)으로 고른다.
    /// 수치는 모두 SpawnTableData에서 읽는다. HJ19가 들어오면 이 컴포넌트를 Run 프리팹에서 빼고 지운다.
    /// </summary>
    public class TempSpecialSpawner : MonoBehaviour
    {
        private static readonly EnemyType[] Order = { EnemyType.Brute, EnemyType.Rogue, EnemyType.Bomber, EnemyType.Wizard };

        [SerializeField] private GameConfig _config;
        [SerializeField] private EnemyPool _pool;

        private SpawnPointFinder _finder;
        private Camera _camera;
        private float _timer;
        private int _next;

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

            _timer -= Time.deltaTime;
            if (_timer > 0f)
            {
                return;
            }

            SpawnTableData table = _config.SpawnTable;
            if (CountAliveSpecials() >= table.MaxSpecialAtOnce)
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
