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
    /// 주운 경험치는 파티 공용이라 동료가 주워도 플레이어(PlayerLeveling)에게 들어간다.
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
        [SerializeField] private float _hoverHeight = 0.5f;
        [Tooltip("흩어질 때 튀어 오르는 높이 (m)")]
        [SerializeField] private float _scatterArcHeight = 1.2f;
        [Tooltip("떠 있는 동안 위아래로 흔들리는 폭 (m)과 속도")]
        [SerializeField] private float _bobAmplitude = 0.08f;
        [SerializeField] private float _bobSpeed = 3f;
        [Tooltip("빨려 갈 때 노리는 높이 (캐릭터 가슴, m)")]
        [SerializeField] private float _targetHeight = 1f;

        [Header("빨려 드는 연출 (11/26, 연출 값)")]
        [Tooltip("빨려 올 때 옆으로 휘는 정도 (m). 멀리서는 크게 휘고 가까워질수록 곧게 들어온다")]
        [SerializeField] private float _swirl = 1.2f;
        [Tooltip("주울 때 가슴에서 퍼지는 빛 (비우면 없음)")]
        [SerializeField] private Sprite _pickupFlash;
        [Tooltip("빛이 퍼지는 시간 (초)")]
        [SerializeField] private float _flashSeconds = 0.25f;
        [Tooltip("빛 크기 (처음, 끝, m)")]
        [SerializeField] private Vector2 _flashSize = new Vector2(0.3f, 1.1f);

        private sealed class Flash
        {
            public SpriteRenderer Renderer;
            public Transform Follow;
            public float Age;
        }

        private static readonly Color FlashColor = new Color(0.8f, 1f, 0.35f, 1f);
        private readonly List<Flash> _flashes = new List<Flash>();
        private readonly Stack<SpriteRenderer> _flashPool = new Stack<SpriteRenderer>();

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
                _instance.DropExp(_instance._data.GetEnemyExp(type), position, _instance._data.GetEnemyOrbs(type));
            }
        }

        /// <summary>구슬 orbs개를 하나에 expEach씩 담아 떨어뜨린다 (통·상자 등, 11/26).</summary>
        public static void DropOrbs(int orbs, int expEach, Vector3 position)
        {
            if (_instance != null && orbs > 0 && expEach > 0)
            {
                _instance.DropExp(orbs * expEach, position, orbs);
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
        // orbs가 0보다 크면 그 수만큼 구슬로 나눈다 (11/26: 적 종류별 구슬 수)
        private void DropExp(int exp, Vector3 position, int orbs = 0)
        {
            if (exp <= 0 || _pool == null)
            {
                return;
            }

            int count = orbs > 0
                ? Mathf.Min(orbs, exp)
                : Mathf.Clamp(exp / _data.MinExpPerShard, 1, _data.MaxShardsPerDrop);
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
            shard.Visual.localScale = Vector3.one;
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
            float deltaTime = Time.deltaTime;
            UpdateFlashes(deltaTime);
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
                float t = shard.Age / _data.ScatterSeconds;
                shard.transform.position = Vector3.Lerp(shard.From, shard.To, t) + Vector3.up * (_scatterArcHeight * 4f * t * (1f - t));
                return false;
            }

            Transform target = FindTarget(shard);
            if (target == null && shard.Speed <= 0f)
            {
                float bob = Mathf.Sin((shard.Age + shard.GetInstanceID() * 0.37f) * _bobSpeed) * _bobAmplitude;
                shard.transform.position = shard.To + Vector3.up * bob;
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
                if (!Collect(shard))
                {
                    return false;
                }

                SpawnFlash(target);
                return true;
            }

            shard.Speed = Mathf.Min(shard.Speed + _data.MagnetAcceleration * deltaTime, _data.MagnetMaxSpeed);
            float step = Mathf.Min(shard.Speed * deltaTime, distance);
            // 곧장 오지 않고 구슬마다 왼쪽·오른쪽으로 휘며 들어온다 (멀수록 크게, 가까우면 곧게)
            Vector3 direction = toGoal / distance;
            var side = Vector3.Cross(Vector3.up, direction);
            float sign = (shard.GetInstanceID() & 1) == 0 ? 1f : -1f;
            float curve = _swirl * Mathf.Clamp01(distance / 4f) * sign;
            Vector3 heading = (direction * 2f + side * curve).normalized;
            shard.transform.position += heading * step;
            // 다 와 갈수록 작아지며 쏙 들어간다
            shard.Visual.localScale = Vector3.one * Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(distance / 1.5f));
            return false;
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

        // 주운 캐릭터 가슴에서 노란·초록 빛이 퍼졌다 사라진다
        private void SpawnFlash(Transform follow)
        {
            if (_pickupFlash == null || follow == null)
            {
                return;
            }

            SpriteRenderer renderer;
            if (_flashPool.Count > 0)
            {
                renderer = _flashPool.Pop();
                renderer.gameObject.SetActive(true);
            }
            else
            {
                renderer = new GameObject("ExpPickupFlash").AddComponent<SpriteRenderer>();
                renderer.transform.SetParent(_poolRoot, false);
                renderer.sprite = _pickupFlash;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.sortingOrder = 2;
            }

            _flashes.Add(new Flash { Renderer = renderer, Follow = follow, Age = 0f });
        }

        private void UpdateFlashes(float deltaTime)
        {
            Camera view = Camera.main;
            for (int i = _flashes.Count - 1; i >= 0; i--)
            {
                Flash flash = _flashes[i];
                flash.Age += deltaTime;
                float t = _flashSeconds > 0f ? flash.Age / _flashSeconds : 1f;
                if (t >= 1f || flash.Follow == null)
                {
                    flash.Renderer.gameObject.SetActive(false);
                    _flashPool.Push(flash.Renderer);
                    _flashes.RemoveAt(i);
                    continue;
                }

                Transform tr = flash.Renderer.transform;
                tr.position = flash.Follow.position + Vector3.up * _targetHeight;
                if (view != null)
                {
                    tr.rotation = view.transform.rotation;
                }

                tr.localScale = Vector3.one * Mathf.Lerp(_flashSize.x, _flashSize.y, 1f - (1f - t) * (1f - t));
                flash.Renderer.color = new Color(FlashColor.r, FlashColor.g, FlashColor.b, 1f - t);
            }
        }

        // 파티 공용 경험치: 누가 주워도 플레이어의 PlayerLeveling에 넣는다. 받을 곳이 없으면 줍지 않는다
        private static bool Collect(ExpShard shard)
        {
            if (!Party.HasPlayer || !(Party.Player.Leveling is PlayerLeveling leveling))
            {
                return false;
            }

            leveling.AddExp(shard.Value);
            SoundManager.Play(SoundId.UI_ExpPickup);
            return true;
        }
    }
}
