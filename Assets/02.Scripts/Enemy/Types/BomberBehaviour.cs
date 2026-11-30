using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 폭탄병: 공격 슬롯 없이 대상에게 곧장 간다(EnemyData.UsesAttackSlot = false). 평소엔 MoveSpeed로 걷다가
    /// 대상이 DetectRange 안에 들어오면 ChargeSpeed로 달려간다(한 번 달리면 대상을 잃거나 죽을 때까지).
    /// 공격 거리(AttackRange) 안에 들어오면 기본 공격 대신 FuseState로 자폭한다: 심지 = AttackWindup, 반경 = SpecialRange, 피해 = SpecialDamage.
    /// 자폭하지 못하고 죽으면 머리 위 폭탄이 그 자리에 떨어져 SpecialWarning 뒤에 터진다(DroppedBomb).
    /// 어떻게 터지든 폭발은 파티원과 다른 적·통·상자를 모두 맞힌다(BomberBlast).
    /// </summary>
    public sealed class BomberBehaviour : EnemyBehaviour
    {
        [Header("자폭")]
        [Tooltip("폭발이 찾는 레이어. 파티원과 다른 적·통·상자까지 맞는다. 적 레이어 배정 전에는 Everything")]
        [SerializeField] private LayerMask _explosionTargetMask = ~0;

        [Tooltip("폭발 연출 프리팹. 터지는 자리(바닥)에 만들고 연출이 끝나면 스스로 지워져야 한다(파티클 Stop Action = Destroy). 비우면 연출 없음")]
        [SerializeField] private GameObject _explosionVfx;

        [Tooltip("죽으면 떨어뜨릴 폭탄 프리팹. 비우면 죽을 때 아무 일도 없다")]
        [SerializeField] private DroppedBomb _droppedBombPrefab;

        [Tooltip("달려오다 심지에 불이 붙을 때 미끄러지며 멈추는 시간(초). 0이면 바로 멈춤. 연출 값")]
        [SerializeField, Min(0f)] private float _brakeSeconds = 0.25f;

        [Tooltip("자폭할 때 뼈 조각이 사방·위로 퍼지는 세기 배율 (1 = 보통 사망). 연출 값")]
        [SerializeField, Min(1f)] private float _selfBlastScatterScale = 2.2f;

        private EnemyController _controller;
        private Health _health;
        private BomberFuseView _fuseView;
        private DroppedBomb _droppedBomb;
        private bool _detonated;
        private bool _sprinting;

        public FuseState FuseState { get; private set; }

        protected override void BuildSpecialStates(EnemyController controller)
        {
            _controller = controller;
            _fuseView = GetComponent<BomberFuseView>();
            // 경고 원·심지 연출은 없어도 자폭은 동작한다
            TelegraphView telegraph = GetComponent<TelegraphView>();
            FuseState = new FuseState(controller, this, telegraph, _fuseView, _brakeSeconds);
        }

        protected override void Reset()
        {
            base.Reset();
            _explosionTargetMask = ~0;
        }

        private void OnEnable()
        {
            _health = GetComponent<Health>();
            if (_health != null)
                _health.Died += OnDied;
        }

        private void OnDisable()
        {
            if (_health != null)
                _health.Died -= OnDied;
        }

        public override void ResetForReuse()
        {
            _detonated = false;
            _sprinting = false;
            if (_fuseView != null)
                _fuseView.ResetView();
        }

        /// <summary>대상이 DetectRange 안에 처음 들어오면 그때부터 ChargeSpeed로 달린다. 대상을 잃으면 다시 걷는다.</summary>
        public override float ChaseSpeedMultiplier
        {
            get
            {
                if (_controller == null || !_controller.HasTarget)
                {
                    _sprinting = false;
                    return 1f;
                }

                EnemyData data = _controller.Data;
                if (!_sprinting)
                {
                    Vector3 offset = _controller.Target.Object.transform.position - transform.position;
                    offset.y = 0f;
                    _sprinting = offset.sqrMagnitude <= data.DetectRange * data.DetectRange;
                }

                if (!_sprinting || data.MoveSpeed <= 0f)
                    return 1f;
                return Mathf.Max(1f, data.ChargeSpeed / data.MoveSpeed);
            }
        }

        public override IEnemyState PickAttackState()
        {
            // ChaseState가 전환하며 에이전트를 세우기 전에 달려오던 속도를 넘겨 둔다 (미끄러지며 멈추기)
            FuseState.SetEntryVelocity(_controller.Motor.HorizontalVelocity);
            return FuseState;
        }

        /// <summary>FuseState가 심지가 다 타면 부른다. 그 자리에서 터지고 스스로 죽는다(폭탄은 떨어뜨리지 않음).</summary>
        public void Detonate()
        {
            if (_detonated)
                return;

            _detonated = true;
            EnemyData data = _controller.Data;
            BomberBlast.Explode(gameObject, transform.position, data.SpecialRange, data.SpecialDamage, _explosionTargetMask, _explosionVfx);
            // 맞은 방향 대신 몸 가운데서 사방으로 터지게 한다 (DeadState가 Kill 직후 흩어짐을 시작한다)
            if (_controller.Scatter != null)
                _controller.Scatter.PrepareExplosion(_selfBlastScatterScale);
            _controller.Health.Kill();
        }

        // 자폭이 아닌 죽음(처치)이면 폭탄을 떨어뜨린다
        private void OnDied()
        {
            if (_detonated || _droppedBombPrefab == null || _controller == null)
                return;

            // 처음 한 번만 만들고 다시 쓴다. 풀로 돌아간 폭탄병과 따로 남아야 하므로 부모 없이 둔다
            if (_droppedBomb == null)
            {
                _droppedBomb = Instantiate(_droppedBombPrefab);
                _droppedBomb.name = $"{_droppedBombPrefab.name} ({name})";
            }

            Vector3 from = _fuseView != null && _fuseView.BombTransform != null ? _fuseView.BombTransform.position : transform.position + Vector3.up;
            EnemyData data = _controller.Data;
            _droppedBomb.Drop(gameObject, from, transform.position, data.SpecialWarning, data.SpecialRange, data.SpecialDamage,
                              _explosionTargetMask, _explosionVfx);
        }

        private void OnDestroy()
        {
            if (_droppedBomb != null)
                Destroy(_droppedBomb.gameObject);
        }
    }
}
