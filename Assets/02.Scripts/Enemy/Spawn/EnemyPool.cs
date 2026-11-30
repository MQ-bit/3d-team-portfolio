using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 종류별 적을 미리 만들어 두고 꺼내고 돌려받는다 (씬에 하나).
    /// 대기 중인 적은 비활성 부모 아래에 두어, 위치를 먼저 옮긴 뒤 활성 부모로 옮기는 순간 켜지게 한다.
    /// 그래야 NavMeshAgent가 엉뚱한 위치(풀 오브젝트 위치)에서 켜지지 않는다.
    /// 변형 (11/26): 한 종류 칸에 변형 프리팹(Variant)을 두면 미리 만들 때 VariantShare 비율만큼 그 프리팹으로 만든다
    /// (예: Minion 칸에 창병 Minion_Spear 1/3). 종류(EnemyType)·최대 수·집계는 같은 칸으로 센다.
    /// 꺼낼 때는 풀에 남은 것 중 하나라서 매번 정확한 비율은 아니지만, 미리 만든 비율대로 섞여 나온다.
    /// </summary>
    public class EnemyPool : MonoBehaviour
    {
        [Serializable]
        private struct PoolEntry
        {
            public EnemyType Type;
            public EnemyController Prefab;
            [Min(0)] public int Size;
            [Tooltip("같은 종류의 변형 프리팹 (예: Minion 칸의 창병). 비우면 Prefab만 쓴다")]
            public EnemyController Variant;
            [Tooltip("가안 (11/26). 미리 만드는 수 중 변형 프리팹으로 만들 비율 (0~1)")]
            [Range(0f, 1f)] public float VariantShare;

            public PoolEntry(EnemyType type, int size)
            {
                Type = type;
                Prefab = null;
                Size = size;
                Variant = null;
                VariantShare = 0f;
            }
        }

        [Tooltip("종류별 프리팹과 최대 동시 수. 최대 수만큼 미리 만든다. 사망 연출(1.9초) 중인 적도 자리를 차지하므로 Minion은 목표 수(최대 25) + 동시에 타는 수를 넉넉히 둔다 (11/13: 30 → 45, 설계서 원안 30)")]
        [SerializeField]
        private PoolEntry[] _entries =
        {
            new PoolEntry(EnemyType.Minion, 45),
            new PoolEntry(EnemyType.Brute, 3),
            new PoolEntry(EnemyType.Rogue, 3),
        };

        private readonly Dictionary<EnemyType, ObjectPool<EnemyController>> _pools = new Dictionary<EnemyType, ObjectPool<EnemyController>>();
        private readonly Dictionary<EnemyType, int> _limits = new Dictionary<EnemyType, int>();
        // 인스턴스가 어느 풀에서 나왔는지. 프리팹의 EnemyData 종류가 아니라 이것으로 반환·집계한다
        private readonly Dictionary<EnemyController, EnemyType> _origin = new Dictionary<EnemyController, EnemyType>();
        private readonly List<EnemyController> _active = new List<EnemyController>();
        private Transform _inactiveRoot;

        /// <summary>지금 씬에 나와 있는 적 전부. 다른 코드는 읽기만 한다.</summary>
        public IReadOnlyList<EnemyController> Active => _active;

        private void Awake()
        {
            var root = new GameObject("Inactive");
            root.SetActive(false);
            _inactiveRoot = root.transform;
            _inactiveRoot.SetParent(transform, false);

            foreach (PoolEntry entry in _entries)
            {
                if (entry.Prefab == null || entry.Size <= 0)
                    continue;

                if (_pools.ContainsKey(entry.Type))
                {
                    Debug.LogWarning($"[EnemyPool] {entry.Type} 항목이 중복되어 첫 번째만 씁니다.", this);
                    continue;
                }

                EnemyController prefab = entry.Prefab;
                EnemyController variant = entry.Variant;
                float share = variant != null ? entry.VariantShare : 0f;
                EnemyType type = entry.Type;
                int made = 0;
                if (prefab.Data != null && prefab.Data.EnemyType != type)
                    Debug.LogWarning($"[EnemyPool] {type} 칸의 프리팹 '{prefab.name}'은 EnemyData가 {prefab.Data.EnemyType}입니다. 설정을 확인하세요.", this);

                var pool = new ObjectPool<EnemyController>(
                    createFunc: () => Create(PickPrefab(prefab, variant, share, made++), type),
                    actionOnRelease: enemy => enemy.transform.SetParent(_inactiveRoot, false),
                    actionOnDestroy: enemy =>
                    {
                        _origin.Remove(enemy);
                        // 도메인 리로드를 끈 설정에서는 플레이를 끌 때 Unity가 모든 풀을 비운다(PoolManager.Reset).
                        // 그때는 씬이 내려가 적이 이미 파괴돼 있으므로 건너뛴다
                        if (enemy != null)
                            Destroy(enemy.gameObject);
                    },
                    collectionCheck: true,
                    defaultCapacity: entry.Size,
                    maxSize: entry.Size);

                _pools.Add(entry.Type, pool);
                _limits.Add(entry.Type, entry.Size);
                Prewarm(pool, entry.Size);
            }
        }

        /// <summary>이 종류의 풀 칸이 있는지 (씬·Run 프리팹의 EnemyPool에 프리팹을 넣었는지).</summary>
        public bool HasPool(EnemyType type)
        {
            return _pools.ContainsKey(type);
        }

        /// <summary>꺼낼 수 없으면(프리팹 없음, 최대 수 도달) null.</summary>
        public EnemyController Spawn(EnemyType type, Vector3 position, Quaternion rotation, float hpScale = 1f)
        {
            if (!_pools.TryGetValue(type, out ObjectPool<EnemyController> pool))
                return null;
            if (ActiveCount(type) >= _limits[type])
                return null;

            EnemyController enemy = pool.Get();
            enemy.transform.SetPositionAndRotation(position, rotation);
            enemy.transform.SetParent(transform, true);    // 이 순간 활성화된다 (Awake/OnEnable)
            _active.Add(enemy);
            enemy.OnSpawned(position, hpScale);
            return enemy;
        }

        public void Despawn(EnemyController enemy)
        {
            if (enemy == null || !_active.Remove(enemy))
                return;

            enemy.OnDespawned();
            _pools[_origin[enemy]].Release(enemy);
        }

        [ContextMenu("Despawn All")]
        public void DespawnAll()
        {
            // 반환 도중 이벤트가 목록을 더 줄여도 안전하도록 복사본으로 돈다 (드문 호출이라 할당은 괜찮다)
            EnemyController[] snapshot = _active.ToArray();
            foreach (EnemyController enemy in snapshot)
            {
                Despawn(enemy);
            }
        }

        /// <summary>
        /// 살아 있는 수 (사망 연출 중인 적 제외). 목표 수를 채울 때는 이걸 쓴다: 사망 연출(1.9초) 동안 죽은 적을 세면 보충이 늦어진다.
        /// 풀에서 꺼낸 수(사망 연출 포함)는 ActiveCount.
        /// </summary>
        public int AliveCount(EnemyType type)
        {
            int count = 0;
            for (int i = 0; i < _active.Count; i++)
            {
                EnemyController enemy = _active[i];
                if (_origin[enemy] == type && enemy.Health.IsAlive)
                    count++;
            }

            return count;
        }

        public int ActiveCount(EnemyType type)
        {
            int count = 0;
            for (int i = 0; i < _active.Count; i++)
            {
                if (_origin[_active[i]] == type)
                    count++;
            }

            return count;
        }

        // 플레이 중 씬 뷰에 공격 슬롯(초록 빈 자리, 빨강 사용 중)과 대기 원(노랑)을 그린다.
        // 대기 원 반지름은 슬롯을 쓰는 종류(Minion)의 EnemyData에서 읽는다
        private void OnDrawGizmos()
        {
            if (!Application.isPlaying)
                return;

            Vector2 waitRadius = Vector2.zero;
            foreach (PoolEntry entry in _entries)
            {
                if (entry.Prefab != null && entry.Prefab.Data != null && entry.Prefab.Data.UsesAttackSlot)
                {
                    waitRadius = entry.Prefab.Data.SlotWaitRadiusRange;
                    break;
                }
            }

            AttackSlotManager.DrawGizmos(waitRadius.x, waitRadius.y);
        }

        // k번째로 만드는 것이 변형 차례인지: 지금까지 만든 수 × 비율의 정수 부분이 늘어나는 순간마다 (고르게 섞인다)
        private static EnemyController PickPrefab(EnemyController prefab, EnemyController variant, float share, int index)
        {
            if (variant == null || share <= 0f)
                return prefab;

            return Mathf.FloorToInt((index + 1) * share) > Mathf.FloorToInt(index * share) ? variant : prefab;
        }

        private EnemyController Create(EnemyController prefab, EnemyType type)
        {
            EnemyController enemy = Instantiate(prefab, _inactiveRoot);
            enemy.Pool = this;
            enemy.ReturnRequested += Despawn;
            _origin.Add(enemy, type);
            // 사망 조각은 처음 죽을 때가 아니라 만들 때(미리 만들기 = 로딩 중) 준비한다 (HJ27)
            if (enemy.TryGetComponent(out BoneScatter scatter))
                scatter.Prewarm();
            return enemy;
        }

        // 초반 끊김을 막기 위해 미리 만든다. 비활성 부모 아래에 생기므로 Awake는 처음 꺼낼 때 돈다.
        private static void Prewarm(ObjectPool<EnemyController> pool, int count)
        {
            var created = new List<EnemyController>(count);
            for (int i = 0; i < count; i++)
            {
                created.Add(pool.Get());
            }

            foreach (EnemyController enemy in created)
            {
                pool.Release(enemy);
            }
        }
    }
}