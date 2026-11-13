using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 테스트 씬 전용: 플레이를 시작하면 이 오브젝트 위치에 지정한 적을 풀에서 꺼내 둔다.
    /// 프리팹을 씬에 그냥 놓으면 풀이 OnSpawned를 부르지 않아 체력·상태가 시작되지 않으므로 이걸 쓴다.
    /// 죽어서 풀로 돌아가면 잠시 뒤 다시 꺼낸다. 눈으로 확인할 때 방해되지 않게 스폰 디렉터 끄기·플레이어 무적을 고를 수 있다.
    /// </summary>
    public sealed class DebugEnemySpawner : MonoBehaviour
    {
        [SerializeField] private EnemyType _type = EnemyType.Brute;
        [Tooltip("죽은 뒤 다시 꺼낼 때까지 기다리는 시간(초)")]
        [SerializeField, Min(0f)] private float _respawnDelay = 2f;
        [Tooltip("켜면 시작할 때 SpawnDirector를 꺼서 Minion 무리가 나오지 않게 한다")]
        [SerializeField] private bool _disableSpawnDirector = true;
        [Tooltip("켜면 플레이어가 죽지 않는다 (피해는 0으로 들어가 회피와 같은 판정이 된다)")]
        [SerializeField] private bool _playerInvulnerable;

        private EnemyPool _pool;
        private EnemyController _enemy;
        private float _respawnAt;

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

            Spawn();
        }

        private void Update()
        {
            if (_playerInvulnerable && Party.HasPlayer && Party.Player.Health is Health playerHealth)
                playerHealth.SetInvulnerable(1f);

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
            _enemy = _pool.Spawn(_type, transform.position, transform.rotation);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, 0.6f);
            Gizmos.DrawLine(transform.position, transform.position + transform.forward);
        }
    }
}
