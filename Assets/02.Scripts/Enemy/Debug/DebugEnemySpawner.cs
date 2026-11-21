using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 테스트 씬 전용: 플레이를 시작하면 이 오브젝트 위치에 지정한 적을 풀에서 꺼내 둔다.
    /// 프리팹을 씬에 그냥 놓으면 풀이 OnSpawned를 부르지 않아 체력·상태가 시작되지 않으므로 이걸 쓴다.
    /// 죽어서 풀로 돌아가면 잠시 뒤 다시 꺼낸다. 눈으로 확인할 때 방해되지 않게 스폰 디렉터 끄기·플레이어 무적을 고를 수 있다.
    /// 던전처럼 실행할 때 맵이 만들어지는 씬은 '플레이어 근처'를 켜면, 플레이어와 NavMesh가 준비된 뒤 플레이어 기준 위치에 꺼낸다.
    /// </summary>
    public sealed class DebugEnemySpawner : MonoBehaviour
    {
        // 플레이어 기준 위치 근처에서 NavMesh 점을 찾는 반경(m)
        private const float NavMeshSearchRadius = 4f;

        [SerializeField] private EnemyType _type = EnemyType.Brute;
        [Tooltip("죽은 뒤 다시 꺼낼 때까지 기다리는 시간(초)")]
        [SerializeField, Min(0f)] private float _respawnDelay = 2f;
        [Tooltip("켜면 시작할 때 SpawnDirector를 꺼서 Minion 무리가 나오지 않게 한다")]
        [SerializeField] private bool _disableSpawnDirector = true;
        [Tooltip("켜면 플레이어가 죽지 않는다 (피해는 0으로 들어가 회피와 같은 판정이 된다)")]
        [SerializeField] private bool _playerInvulnerable;

        [Header("플레이어 근처에 꺼내기 (실행 중 만들어지는 맵용)")]
        [Tooltip("켜면 이 오브젝트 위치 대신 플레이어 위치 + 오프셋(플레이어가 보는 방향 기준)에 꺼낸다")]
        [SerializeField] private bool _spawnNearPlayer;
        [Tooltip("플레이어 기준 오프셋 (x 오른쪽, z 앞, m)")]
        [SerializeField] private Vector3 _playerOffset = new Vector3(0f, 0f, 7f);
        [Tooltip("플레이를 시작하고 처음 꺼내기까지 기다리는 시간(초). 맵 생성·NavMesh 굽기가 끝나도록")]
        [SerializeField, Min(0f)] private float _startDelay = 2f;

        private EnemyPool _pool;
        private EnemyController _enemy;
        private float _respawnAt;
        private bool _started;

        private void Start()
        {
            _pool = FindFirstObjectByType<EnemyPool>();
            if (_pool == null)
            {
                Debug.LogWarning($"[DebugEnemySpawner] {name}: 씬에 EnemyPool이 없습니다.", this);
                enabled = false;
                return;
            }

            if (_disableSpawnDirector)
            {
                SpawnDirector director = FindFirstObjectByType<SpawnDirector>();
                if (director != null)
                    director.enabled = false;
                // 디렉터가 먼저 Start에서 꺼낸 무리가 있으면 치운다
                _pool.DespawnAll();
            }

            if (!_spawnNearPlayer)
            {
                _started = true;
                Spawn();
            }
        }

        private void Update()
        {
            if (_playerInvulnerable && Party.HasPlayer && Party.Player.Health is Health playerHealth)
                playerHealth.SetInvulnerable(1f);

            // 플레이어 근처 모드: 시간이 지나고 플레이어 근처에 NavMesh가 생기면 처음 꺼낸다
            if (!_started)
            {
                if (Time.timeSinceLevelLoad >= _startDelay && TryGetSpawnPoint(out _))
                {
                    _started = true;
                    Spawn();
                }

                return;
            }

            // 풀로 돌아갔으면(비활성) 잠시 뒤 다시 꺼낸다
            if (_enemy != null && _enemy.gameObject.activeInHierarchy)
                return;

            if (_respawnAt <= 0f)
                _respawnAt = Time.time + _respawnDelay;
            else if (Time.time >= _respawnAt)
                Spawn();
        }

        private void Spawn()
        {
            _respawnAt = 0f;
            if (!_spawnNearPlayer)
            {
                _enemy = _pool.Spawn(_type, transform.position, transform.rotation);
                return;
            }

            if (!TryGetSpawnPoint(out Vector3 point))
                return;

            Vector3 toPlayer = Party.Player.Object.transform.position - point;
            toPlayer.y = 0f;
            Quaternion facing = toPlayer.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(toPlayer) : Quaternion.identity;
            _enemy = _pool.Spawn(_type, point, facing);
        }

        // 플레이어 위치 + 오프셋(플레이어가 보는 방향 기준) 근처의 NavMesh 점
        private bool TryGetSpawnPoint(out Vector3 point)
        {
            point = transform.position;
            if (!_spawnNearPlayer)
                return true;
            if (!Party.HasPlayer || Party.Player.Object == null)
                return false;

            Transform player = Party.Player.Object.transform;
            Vector3 forward = player.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.forward;
            var basis = Quaternion.LookRotation(forward.normalized);
            Vector3 wanted = player.position + basis * _playerOffset;
            if (!NavMesh.SamplePosition(wanted, out NavMeshHit hit, NavMeshSearchRadius, NavMesh.AllAreas))
                return false;

            point = hit.position;
            return true;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, 0.6f);
            Gizmos.DrawLine(transform.position, transform.position + transform.forward);
        }
    }
}
