using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

namespace BoneBreaker
{
    /// <summary>
    /// 경험치 뼛조각을 떨어뜨리고, 움직이고, 줍게 하는 곳 (씬에 하나, Run 프리팹). JH23-1.
    /// 적 쪽에서는 죽을 때 ExperienceDrops.Drop(적 종류, 위치) 한 줄만 부른다.
    /// 조각이 아주 많이 나오므로:
    ///  - 오브젝트 풀(UnityEngine.Pool.ObjectPool, EnemyPool과 같은 방식)에서 꺼내고 돌려받는다. 시작할 때 미리 만들어 둔다.
    ///  - 조각에는 Update·충돌체가 없다. 이 컴포넌트가 한 번의 루프로 모두 움직이고,
    ///    줍기는 물리 쿼리 없이 파티 목록(Party)과의 거리로 판정한다.
    ///  - 적 하나당 조각 수를 제한하고(경험치를 나눠 담음), 동시에 나와 있는 수가 상한을 넘으면 가까운 조각에 경험치를 더한다.
    ///  - 아무도 줍지 않은 조각은 일정 시간 뒤 플레이어에게 날아가서 쌓이지 않는다.
    /// 주운 뼈는 파티 공용이라 동료가 주워도 플레이어의 뼈 지갑(BoneWallet)에 들어간다 (11/23 경험치 → 뼈 재화).
    /// </summary>
    public sealed class ExperienceDrops : MonoBehaviour
    {
        private static ExperienceDrops _instance;

        [Tooltip("수치를 읽는다 (06.ScriptableObjects/Flow/ExperienceData)")]
        [SerializeField] private ExperienceData _data;
        [Tooltip("뼛조각 프리팹 (ExpShard)")]
        [SerializeField] private ExpShard _prefab;

        // 연출 값
        [Tooltip("바닥에서 떠 있는 높이 (m)")]
        [SerializeField] private float _hoverHeight = 0.15f;
        [Tooltip("흩어질 때 튀어 오르는 높이 (m)")]
        [SerializeField] private float _scatterArcHeight = 1.2f;
        [Tooltip("떠 있는 동안 위아래로 흔들리는 폭 (m)과 속도")]
        [SerializeField] private float _bobAmplitude = 0.04f;
        [SerializeField] private float _bobSpeed = 3f;
        [Tooltip("도는 속도 (도/초)")]
        [SerializeField] private float _spinSpeed = 180f;
        [Tooltip("빨려 갈 때 노리는 높이 (캐릭터 가슴, m)")]
        [SerializeField] private float _targetHeight = 1f;

        private readonly List<ExpShard> _active = new List<ExpShard>();
        private ObjectPool<ExpShard> _pool;
        private Transform _poolRoot;

        /// <summary>지금 나와 있는 조각 수 (디버그·확인용).</summary>
        public static int ActiveCount => _instance != null ? _instance._active.Count : 0;

        /// <summary>적이 죽을 때 부른다. 적 종류별 경험치(ExperienceData)만큼 조각을 떨어뜨린다.</summary>
        public static void Drop(EnemyType type, Vector3 position)
        {
            if (_instance != null && _instance._data != null)
            {
                _instance.DropExp(_instance._data.GetEnemyExp(type), position);
            }
        }

        /// <summary>경험치 양을 직접 정해 떨어뜨린다 (디버그·보상 상자 등).</summary>
        public static void DropAmount(int exp, Vector3 position)
        {
            if (_instance != null)
            {
                _instance.DropExp(exp, position);
            }
        }

        private void Awake()
        {
            if (_data == null || _prefab == null)
            {
                Debug.LogError($"[ExperienceDrops] {name}: ExperienceData와 뼛조각 프리팹이 연결되어야 합니다.", this);
                enabled = false;
                return;
            }

            _poolRoot = new GameObject("ExpShardPool").transform;
            _poolRoot.SetParent(transform, false);
            int prewarm = _data.PoolPrewarm;
            _pool = new ObjectPool<ExpShard>(CreateShard, shard => shard.gameObject.SetActive(true),
                shard => shard.gameObject.SetActive(false), shard => Destroy(shard.gameObject),
                collectionCheck: false, defaultCapacity: Mathf.Max(1, prewarm), maxSize: Mathf.Max(prewarm, _data.MaxActiveShards));

            // 처음 몰려 죽을 때 생성 비용이 몰리지 않게 미리 만들어 둔다
            var warm = new List<ExpShard>(prewarm);
            for (int i = 0; i < prewarm; i++)
            {
                warm.Add(_pool.Get());
            }

            foreach (ExpShard shard in warm)
            {
                _pool.Release(shard);
            }
        }

        private void OnEnable()
        {
            if (_instance != null && _instance != this)
            {
                Debug.LogWarning($"[ExperienceDrops] 씬에 둘 이상 있습니다. {name}은 쓰지 않습니다.", this);
                return;
            }

            _instance = this;
        }

        private void OnDisable()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        private ExpShard CreateShard()
        {
            ExpShard shard = Instantiate(_prefab, _poolRoot);
            shard.gameObject.SetActive(false);
            return shard;
        }

        // 경험치를 최대 MaxShardsPerDrop개로 나눠 담는다. 조각 하나에 MinExpPerShard보다 적게 담지 않는다
        private void DropExp(int exp, Vector3 position)
        {
            if (exp <= 0 || _pool == null)
            {
                return;
            }

            int count = Mathf.Clamp(exp / _data.MinExpPerShard, 1, _data.MaxShardsPerDrop);
            int each = exp / count;
            int remainder = exp - each * count;
            for (int i = 0; i < count; i++)
            {
                Spawn(each + (i == 0 ? remainder : 0), position);
            }
        }

        private void Spawn(int value, Vector3 position)
        {
            if (_active.Count >= _data.MaxActiveShards)
            {
                MergeIntoNearest(value, position);
                return;
            }

            ExpShard shard = _pool.Get();
            Vector2 scatter = Random.insideUnitCircle * _data.ScatterRadius;
            shard.Value = value;
            shard.Age = 0f;
            shard.Speed = 0f;
            shard.From = position + Vector3.up * _hoverHeight;
            shard.To = shard.From + new Vector3(scatter.x, 0f, scatter.y);
            shard.transform.position = shard.From;
            _active.Add(shard);
        }

        // 상한을 넘으면 새로 만들지 않고 가장 가까운 조각에 경험치를 더한다 (경험치는 잃지 않는다)
        private void MergeIntoNearest(int value, Vector3 position)
        {
            ExpShard nearest = null;
            float best = float.PositiveInfinity;
            foreach (ExpShard shard in _active)
            {
                float distance = (shard.transform.position - position).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    nearest = shard;
                }
            }

            if (nearest != null)
            {
                nearest.Value += value;
            }
        }

        private void Update()
        {
            if (_active.Count == 0)
            {
                return;
            }

            float deltaTime = Time.deltaTime;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                ExpShard shard = _active[i];
                if (!Tick(shard, deltaTime))
                {
                    continue;
                }

                // 순서는 상관없으므로 맨 뒤 조각을 이 자리로 옮겨 지운다
                _active[i] = _active[_active.Count - 1];
                _active.RemoveAt(_active.Count - 1);
                _pool.Release(shard);
            }
        }

        // 한 프레임 움직인다. 주웠으면 true
        private bool Tick(ExpShard shard, float deltaTime)
        {
            shard.Age += deltaTime;
            if (shard.Age < _data.ScatterSeconds)
            {
                shard.Visual.Rotate(0f, _spinSpeed * deltaTime, 0f, Space.World);
                float t = shard.Age / _data.ScatterSeconds;
                shard.transform.position = Vector3.Lerp(shard.From, shard.To, t) + Vector3.up * (_scatterArcHeight * 4f * t * (1f - t));
                return false;
            }

            // 떨어진 직후에는 끌려가지 않고 그 자리에 떠서 둥실거린다 (무엇이 떨어졌는지 보이게)
            if (shard.Age < _data.ScatterSeconds + _data.RestSeconds)
            {
                shard.Visual.Rotate(0f, _spinSpeed * deltaTime, 0f, Space.World);
                shard.transform.position = shard.To + Vector3.up * Bob(shard);
                return false;
            }

            shard.Visual.Rotate(0f, _spinSpeed * deltaTime, 0f, Space.World);

            Transform target = FindTarget(shard);
            if (target == null && shard.Speed <= 0f)
            {
                shard.transform.position = shard.To + Vector3.up * Bob(shard);
                return false;
            }

            if (target == null)
            {
                // 끌려가던 중 대상이 사라졌으면(쓰러짐 등) 그 자리에 다시 떠 있는다
                shard.Speed = 0f;
                shard.To = shard.transform.position;
                return false;
            }

            Vector3 goal = target.position + Vector3.up * _targetHeight;
            Vector3 toGoal = goal - shard.transform.position;
            float distance = toGoal.magnitude;
            if (distance <= _data.PickupRadius)
            {
                return Collect(shard);
            }

            shard.Speed = Mathf.Min(shard.Speed + _data.MagnetAcceleration * deltaTime, _data.MagnetMaxSpeed);
            float step = Mathf.Min(shard.Speed * deltaTime, distance);
            shard.transform.position += toGoal / distance * step;
            return false;
        }

        // 조각마다 빠르기를 조금씩 달리해 둥실거린다 (흩어짐이 끝난 순간 0에서 시작해 튀지 않는다)
        private float Bob(ExpShard shard)
        {
            float time = shard.Age - _data.ScatterSeconds;
            return Mathf.Sin(time * _bobSpeed * (1f + (shard.GetInstanceID() & 7) * 0.05f)) * _bobAmplitude;
        }

        // 가까운 살아 있는 파티원. 오래 남은 조각은 거리와 상관없이 플레이어에게 간다
        private Transform FindTarget(ExpShard shard)
        {
            Vector3 position = shard.transform.position;
            float best = _data.MagnetRadius * _data.MagnetRadius;
            Transform target = null;
            foreach (PartyMember member in Party.Members)
            {
                if (member.Object == null || (member.Health != null && !member.Health.IsAlive))
                {
                    continue;
                }

                float distance = (member.Object.transform.position - position).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    target = member.Object.transform;
                }
            }

            if (target == null && shard.Age >= _data.AutoCollectSeconds && Party.HasPlayer && Party.Player.Object != null &&
                (Party.Player.Health == null || Party.Player.Health.IsAlive))
            {
                target = Party.Player.Object.transform;
            }

            return target;
        }

        // 파티 공용 뼈: 누가 주워도 플레이어의 뼈 지갑(BoneWallet)에 넣는다 (11/23 성장 개편 전에는 경험치). 받을 곳이 없으면 줍지 않는다
        private static bool Collect(ExpShard shard)
        {
            if (!Party.HasPlayer || !(Party.Player.Leveling is BoneWallet wallet))
            {
                return false;
            }

            wallet.Add(shard.Value);
            SoundManager.Play(SoundId.UI_ExpPickup);
            return true;
        }
    }
}
