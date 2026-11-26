using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>통·상자 크기. 체력은 GimmickData에서 크기별로 읽는다.</summary>
    public enum PropSize
    {
        Small = 0,
        Large = 1
    }

    /// <summary>부서질 때 조각 모양. 통 = 둥근 널빤지·쇠테·뚜껑, 상자 = 옆판·윗판·모서리 쇠.</summary>
    public enum PropShape
    {
        Barrel = 0,
        Crate = 1
    }

    /// <summary>
    /// 공격하면 부서지는 통·상자 (HJ20).
    /// 편이 없는 소품이라 Team.Neutral이고 어느 편 공격이든 받는다 (플레이어·동료 공격, 폭탄병 폭발, 함정 등).
    /// 소품을 때려도 전투 보상(투지·증오·여세·흡혈·쿨 감소 등)이 오르지 않는다:
    /// CombatEvents.Deal은 Kind가 Prop이면 HitLanded를 올리지 않고(AnyHitLanded만 올려 소리는 난다),
    /// Deal 결과를 바로 쓰는 흡혈(소용돌이 등)을 막으려고 AppliedAmount는 0으로 돌려준다.
    /// 체력은 GimmickData(크기별 가안). 맞으면 맞은 반대쪽으로 흔들리며 나뭇조각이 튀고, 체력이 다 하면 PropDebris로 흩어진다.
    /// 부서지면 충돌체와 NavMeshObstacle을 바로 끄고 오브젝트를 지운다: 이동과 길찾기를 막지 않는다.
    /// NavMesh 굽기에서는 빠지고(NavMeshModifier) NavMeshObstacle(carve)로 길을 막는다. 구운 NavMesh에 구멍이 남지 않게 하려는 것이다.
    /// 둘 다 Awake에서 없으면 붙이므로 프리팹에는 충돌체와 이 컴포넌트, 모델 자식만 두면 된다.
    /// 부수면 경험치 구슬이 GimmickData.PropExpOrbs개(0~2 가안) 나온다 (11/26).
    /// 레이어는 Breakable이다 (충돌체가 붙은 오브젝트 기준, Awake에서 맞춘다).
    /// 벽 너머에서는 맞지 않는다 (11/26): 가까이 있는 공격자와 소품 사이에 벽·바닥 턱(TerrainMask)이 있으면 피해를 거절한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BreakableProp : MonoBehaviour, IDamageable
    {
        // ---- 연출 파라미터 (맞았을 때 흔들림)
        private const float WobbleSeconds = 0.4f;
        private const float WobbleAngle = 10f;
        private const float WobbleCycles = 2.5f;
        private const float WobbleSquash = 0.1f;
        private const int HitChipCount = 4;

        [Tooltip("체력을 읽는다 (06.ScriptableObjects/Dungeon/GimmickData)")]
        [SerializeField] private GimmickData _data;
        [SerializeField] private PropSize _size = PropSize.Small;
        [Tooltip("부서질 때 조각 모양")]
        [SerializeField] private PropShape _shape = PropShape.Barrel;
        [Tooltip("흔들고 감출 모델 (KayKit FBX 자식, 피벗이 바닥 가운데). 비우면 첫 번째 자식")]
        [SerializeField] private Transform _model;
        [Tooltip("부서질 때 먼지 연출 (스스로 지워지는 파티클). 비우면 없음")]
        [SerializeField] private GameObject _breakVfx;
        [Tooltip("먼지 연출 크기 배율 (벽 부서짐 연출을 소품 크기로 줄여 쓴다)")]
        [SerializeField, Min(0.01f)] private float _breakVfxScale = 0.35f;

        private Collider[] _colliders;
        private Renderer[] _renderers;
        private NavMeshObstacle _obstacle;
        private Quaternion _modelRotation;
        private Vector3 _modelScale;
        private Vector3 _wobbleAxis;
        private float _wobbleElapsed;
        private float _hp;
        private bool _broken;

        public Team Team => Team.Neutral;
        public TargetKind Kind => TargetKind.Prop;
        public bool IsAlive => !_broken;

        // 공격자와 소품 사이에 벽·바닥 턱이 있으면 맞지 않는다 (11/26: 광전사 평타 같은 범위 공격이 벽 너머 상자를 부수던 문제).
        // 가까이서 때리는 공격(근접·몸 주변 범위)만 본다. 멀리서 날아오거나 떨어진 자리에 터지는 공격은 공격자 위치가
        // 맞은 자리와 상관없어서 막지 않는다 (판정 여유값)
        private const float WallCheckRange = 8f;
        private const float AttackerChestHeight = 1f;

        private bool IsBehindWall(in DamageInfo info)
        {
            if (info.Attacker == null)
            {
                return false;
            }

            Vector3 from = info.Attacker.transform.position + Vector3.up * AttackerChestHeight;
            Vector3 to = Bounds.center;
            Vector3 flat = to - from;
            flat.y = 0f;
            if (flat.sqrMagnitude > WallCheckRange * WallCheckRange)
            {
                return false;
            }

            return Physics.Linecast(from, to, GameLayers.TerrainMask, QueryTriggerInteraction.Ignore);
        }

        private void Awake()
        {
            if (_data == null)
            {
                Debug.LogError($"[BreakableProp] {name}: GimmickData가 연결되지 않아 한 대에 부서집니다.", this);
            }

            _hp = _data != null ? _data.GetPropHp(_size) : 1f;
            if (_model == null && transform.childCount > 0)
            {
                _model = transform.GetChild(0);
            }

            if (_model != null)
            {
                _modelRotation = _model.localRotation;
                _modelScale = _model.localScale;
                _renderers = _model.GetComponentsInChildren<Renderer>();
            }
            else
            {
                _renderers = System.Array.Empty<Renderer>();
            }

            _colliders = GetComponentsInChildren<Collider>();
            foreach (Collider body in _colliders)
            {
                body.gameObject.layer = GameLayers.Breakable;
            }

            SetUpNavMesh();
            // 흔들 때만 Update를 돈다
            enabled = false;
        }

        public DamageResult TakeDamage(in DamageInfo info)
        {
            if (_broken)
            {
                return DamageResult.Rejected;
            }

            if (IsBehindWall(in info))
            {
                return DamageResult.Rejected;
            }

            // 음수가 회복이 되거나 NaN이 체력을 망가뜨리지 않게 한다
            float amount = info.Amount > 0f ? info.Amount : 0f;
            _hp -= amount;
            Vector3 direction = HitDirection(in info);

            // AppliedAmount는 흡혈·회복 계산에 쓰인다. 소품은 회복 대상이 아니라서 항상 0으로 돌려준다
            if (_hp <= 0f)
            {
                Break(direction);
                return new DamageResult(amount, 0f, 1, true);
            }

            StartWobble(direction);
            Material material = SharedMaterial;
            if (material != null)
            {
                Vector3 chipFrom = info.HitPoint != Vector3.zero ? info.HitPoint : Bounds.center;
                PropDebris.SpawnChips(material, chipFrom, transform.position.y, direction, HitChipCount, Bounds.size.y);
            }

            return new DamageResult(amount, 0f, 1, false);
        }

        private void Update()
        {
            _wobbleElapsed += Time.deltaTime;
            float t = _wobbleElapsed / WobbleSeconds;
            if (t >= 1f || _model == null)
            {
                ResetModel();
                enabled = false;
                return;
            }

            // 맞은 반대쪽으로 기울었다가 줄어들며 몇 번 흔들린다. 처음에는 위아래로 눌렸다가 돌아온다
            float fade = (1f - t) * (1f - t);
            float angle = WobbleAngle * fade * Mathf.Sin(t * WobbleCycles * Mathf.PI * 2f + Mathf.PI * 0.5f);
            float squash = WobbleSquash * fade * fade;
            _model.localRotation = Quaternion.AngleAxis(angle, _wobbleAxis) * _modelRotation;
            _model.localScale = Vector3.Scale(_modelScale, new Vector3(1f + squash * 0.5f, 1f - squash, 1f + squash * 0.5f));
        }

        private Material SharedMaterial => _renderers.Length > 0 && _renderers[0] != null ? _renderers[0].sharedMaterial : null;

        // 모델이 보이는 크기 (월드). 렌더러가 없으면 충돌체, 그것도 없으면 1m 상자
        private Bounds Bounds
        {
            get
            {
                bool found = false;
                var bounds = new Bounds(transform.position, Vector3.one);
                foreach (Renderer view in _renderers)
                {
                    if (view == null)
                    {
                        continue;
                    }

                    if (!found)
                    {
                        bounds = view.bounds;
                        found = true;
                    }
                    else
                    {
                        bounds.Encapsulate(view.bounds);
                    }
                }

                if (!found && _colliders.Length > 0)
                {
                    bounds = _colliders[0].bounds;
                }

                return bounds;
            }
        }

        // 맞은 곳에서 소품 가운데로 향하는 수평 방향 (조각이 날아가고 모델이 기우는 쪽). 알 수 없으면 무작위
        private Vector3 HitDirection(in DamageInfo info)
        {
            Vector3 center = Bounds.center;
            Vector3 direction = info.HitPoint != Vector3.zero ? center - info.HitPoint : Vector3.zero;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.01f && info.Attacker != null)
            {
                direction = center - info.Attacker.transform.position;
                direction.y = 0f;
            }

            if (direction.sqrMagnitude < 0.0001f)
            {
                Vector2 random = Random.insideUnitCircle.normalized;
                direction = new Vector3(random.x, 0f, random.y);
            }

            return direction.normalized;
        }

        private void StartWobble(Vector3 direction)
        {
            if (_model == null)
            {
                return;
            }

            // 윗부분이 direction 쪽으로 기울도록 도는 축 (모델 부모 기준)
            var worldAxis = Vector3.Cross(Vector3.up, direction);
            Transform parent = _model.parent != null ? _model.parent : transform;
            _wobbleAxis = parent.InverseTransformDirection(worldAxis).normalized;
            _wobbleElapsed = 0f;
            enabled = true;
        }

        private void ResetModel()
        {
            if (_model == null)
            {
                return;
            }

            _model.localRotation = _modelRotation;
            _model.localScale = _modelScale;
        }

        private void Break(Vector3 direction)
        {
            _broken = true;
            ResetModel();
            Bounds bounds = Bounds;
            // 11/26: 부수면 경험치 구슬이 0~2개 나온다 (GimmickData 가안)
            if (_data != null)
            {
                ExperienceDrops.DropOrbs(_data.RollPropExpOrbs(), _data.PropExpPerOrb, bounds.center);
            }

            Material material = SharedMaterial;

            // 이동·길찾기를 바로 열어 준다. 오브젝트는 이번 프레임 끝에 지워진다
            foreach (Collider body in _colliders)
            {
                body.enabled = false;
            }

            if (_obstacle != null)
            {
                _obstacle.enabled = false;
            }

            foreach (Renderer view in _renderers)
            {
                if (view != null)
                {
                    view.enabled = false;
                }
            }

            if (material != null)
            {
                PropDebris.SpawnBreak(_shape, material, bounds, transform.position.y, direction);
            }

            if (_breakVfx != null)
            {
                var dustAt = new Vector3(bounds.center.x, transform.position.y, bounds.center.z);
                GameObject dust = Instantiate(_breakVfx, dustAt, Quaternion.identity);
                dust.transform.localScale *= _breakVfxScale * Mathf.Max(0.5f, bounds.size.y);
            }

            SoundManager.Play(SoundId.World_Break, bounds.center);
            Destroy(gameObject);
        }

        // 구운 NavMesh에서는 빠지고, 서 있는 동안만 길을 막는다 (부서지면 Break에서 끈다)
        private void SetUpNavMesh()
        {
            if (!TryGetComponent(out NavMeshModifier modifier))
            {
                modifier = gameObject.AddComponent<NavMeshModifier>();
            }

            modifier.ignoreFromBuild = true;

            if (!TryGetComponent(out _obstacle))
            {
                _obstacle = gameObject.AddComponent<NavMeshObstacle>();
                Collider body = _colliders.Length > 0 ? _colliders[0] : null;
                if (body is CapsuleCollider capsule)
                {
                    _obstacle.shape = NavMeshObstacleShape.Capsule;
                    _obstacle.center = capsule.center;
                    _obstacle.radius = capsule.radius;
                    _obstacle.height = capsule.height;
                }
                else if (body is BoxCollider box)
                {
                    _obstacle.shape = NavMeshObstacleShape.Box;
                    _obstacle.center = box.center;
                    _obstacle.size = box.size;
                }
            }

            _obstacle.carving = true;
            // 소품은 움직이지 않는다. 다시 깎는 비용을 아낀다
            _obstacle.carveOnlyStationary = true;
        }
    }
}
