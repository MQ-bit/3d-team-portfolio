using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 진행률 구간의 Minion 목표 수를 유지하도록 묶음 단위로 스폰한다 (씬에 하나).
    /// HJ02 최소판: 목표 수 유지만. 리듬(HJ23)·특수 몬스터(HJ21)·습격(HJ25)은 나중에 얹는다.
    /// HJ07: 플레이어에게서 멀고 화면 밖에 오래 있는 적은 풀로 돌려보낸다 (처치로 세지 않는다). 빈 만큼 보충이 앞에 다시 뽑는다.
    /// </summary>
    public class SpawnDirector : MonoBehaviour
    {
        private const float GroupScatterRadius = 1.5f;
        private const float GroupSampleRadius = 1f;
        private const int GroupScatterAttempts = 4;
        private const float OffscreenCheckInterval = 0.5f;

        [SerializeField] private GameConfig _config;
        [SerializeField] private EnemyPool _pool;
        [SerializeField] private SpawnPointSettings _pointSettings = SpawnPointSettings.Default;

        [Header("묶음 스폰 (SpawnTableData에 없어 임시로 여기 둔다)")]
        [Tooltip("한 번에 나오는 수 (최소, 최대)")]
        [SerializeField] private Vector2Int _groupSize = new Vector2Int(3, 5);
        [Tooltip("목표 수보다 적을 때 묶음을 보충하는 간격(초)")]
        [SerializeField, Min(0.05f)] private float _refillInterval = 0.5f;

        [Header("화면 밖 정리 (SpawnTableData에 없어 임시로 여기 둔다)")]
        [Tooltip("플레이어에게서 이 거리(m)보다 멀고")]
        [SerializeField, Min(0f)] private float _offscreenDespawnDistance = 30f;
        [Tooltip("화면 밖에 이 시간(초) 넘게 있으면 풀로 돌려보낸다")]
        [SerializeField, Min(0f)] private float _offscreenDespawnSeconds = 5f;
        [Tooltip("화면 가장자리 여유 (뷰포트 비율). 이만큼 바깥까지는 보이는 것으로 친다")]
        [SerializeField, Range(0f, 0.5f)] private float _offscreenViewportMargin = 0.1f;

        [Header("디버그")]
        [Tooltip("켜면 GameEvents.ProgressChanged 대신 아래 진행률을 쓴다")]
        [SerializeField] private bool _useDebugProgress;
        [SerializeField, Range(0f, 1f)] private float _debugProgress;

        private SpawnPointFinder _finder;
        private Camera _camera;
        private float _progress;
        private float _refillTimer;
        private float _offscreenTimer;

        private float Progress => _useDebugProgress ? _debugProgress : _progress;

        private void Awake()
        {
            _finder = new SpawnPointFinder(_pointSettings);
            _camera = Camera.main;

            if (_pool == null)
                Debug.LogError($"[SpawnDirector] {name}: EnemyPool이 비어 있습니다.", this);
            if (_config == null || _config.SpawnTable == null)
                Debug.LogError($"[SpawnDirector] {name}: GameConfig 또는 SpawnTable이 비어 있습니다.", this);
            else
                AttackSlotManager.SetSlotsPerTarget(_config.SpawnTable.AttackSlotsPerTarget);
        }

        private void OnEnable()
        {
            GameEvents.ProgressChanged += OnProgressChanged;
        }

        private void OnDisable()
        {
            GameEvents.ProgressChanged -= OnProgressChanged;
        }

        private void OnValidate()
        {
            // Play 중 인스펙터에서 바꾼 값을 바로 반영한다
            _finder?.SetSettings(_pointSettings);
        }

        private void Update()
        {
            if (_pool == null || _config == null || _config.SpawnTable == null || !Party.HasPlayer)
                return;

            TickOffscreenCleanup(Time.deltaTime);

            _refillTimer -= Time.deltaTime;
            if (_refillTimer > 0f)
                return;
            _refillTimer = _refillInterval;

            int missing = GetMinionTarget() - _pool.ActiveCount(EnemyType.Minion);
            if (missing > 0)
                SpawnMinionGroup(Mathf.Min(missing, Random.Range(_groupSize.x, _groupSize.y + 1)));
        }

        [ContextMenu("Spawn Minion Group Now")]
        private void SpawnMinionGroupNow()
        {
            SpawnMinionGroup(Random.Range(_groupSize.x, _groupSize.y + 1));
        }

        private int GetMinionTarget()
        {
            SpawnTableData table = _config.SpawnTable;
            return table.GetSegment(table.GetSegmentIndex(Progress)).MinionCount;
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
                if (_pool.Spawn(EnemyType.Minion, position, facePlayer, hpScale) == null)
                    return;    // 풀 최대 수 도달
            }
        }

        // 묶음 기준점 주변에 흩뿌리되, 흩뿌린 결과가 스폰 거리 범위를 벗어나면 버린다.
        // 기준점은 SpawnPointFinder가 범위 안을 보장하므로, 마땅한 자리가 없으면 기준점을 쓴다.
        private Vector3 PickGroupMemberPosition(Vector3 anchor, Vector3 playerPosition)
        {
            for (int attempt = 0; attempt < GroupScatterAttempts; attempt++)
            {
                Vector2 scatter = Random.insideUnitCircle * GroupScatterRadius;
                Vector3 candidate = anchor + new Vector3(scatter.x, 0f, scatter.y);
                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, GroupSampleRadius, NavMesh.AllAreas))
                    continue;

                if (_finder.IsInDistanceRange(hit.position, playerPosition))
                    return hit.position;
            }

            return anchor;
        }

        // 0.5초마다 활성 적을 훑는다. 멀고 화면 밖이면 시간을 쌓고, 가깝거나 보이면 0으로 돌린다
        private void TickOffscreenCleanup(float deltaTime)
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
                if (!enemy.Health.IsAlive || !IsFarAndOffscreen(enemy.transform.position, player))
                {
                    enemy.OffscreenSeconds = 0f;
                    continue;
                }

                enemy.OffscreenSeconds += OffscreenCheckInterval;
                if (enemy.OffscreenSeconds >= _offscreenDespawnSeconds)
                    _pool.Despawn(enemy);
            }
        }

        private bool IsFarAndOffscreen(Vector3 position, Vector3 player)
        {
            Vector3 offset = position - player;
            offset.y = 0f;
            if (offset.sqrMagnitude <= _offscreenDespawnDistance * _offscreenDespawnDistance)
                return false;

            // Renderer.isVisible은 씬 뷰 카메라에도 true가 되므로 게임 카메라 뷰포트로 검사한다
            Vector3 viewport = _camera.WorldToViewportPoint(position);
            float min = -_offscreenViewportMargin;
            float max = 1f + _offscreenViewportMargin;
            bool isVisible = viewport.z > 0f
                && viewport.x >= min && viewport.x <= max
                && viewport.y >= min && viewport.y <= max;
            return !isVisible;
        }

        private void OnProgressChanged(float progress)
        {
            _progress = progress;
        }
    }
}
