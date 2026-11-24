using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Brute: 느리고 단단한 특수 몬스터. 공격 슬롯을 쓰지 않고 대상에게 곧장 간다 (EnemyData.UsesAttackSlot = false).
    /// 등장 1.2초, 공격 각도 100°는 프리팹(Brute Variant) 인스펙터 값이다.
    /// 돌진(HJ13): 대상이 최소 거리 ~ SpecialRange 안이고, 대기시간이 끝났고, 대상이 무력화(넘어짐·붙잡힘) 상태가 아니고,
    /// 대상까지 NavMesh 직선이 열려 있으면 ChargeState.
    /// 벽에 부딪히면 WallStunState. 상태 이상 면역 대상(광폭화 광전사 등)에 부딪혀도 뒤로 튕겨 나며 WallStunState.
    /// </summary>
    public sealed class BruteBehaviour : EnemyBehaviour
    {
        [Header("돌진 (HJ13)")]
        [Tooltip("돌진이 찾는 레이어 (Player·Companion + 부수고 지나갈 통·상자 Breakable). 레이어로 후보를 줄이고 팀으로 한 번 더 거른다")]
        [SerializeField] private LayerMask _chargeTargetMask;

        [Header("갑옷 단계 변화 (11/23, 가안)")]
        // TODO(SO): 아래 갑옷 단계 수치도 EnemyData 추가 요청 대상이다
        [Tooltip("TODO(SO) 체력 비율이 이 값 이하가 되면 2단계(망토 찢김)")]
        [SerializeField, Range(0f, 1f)] private float _stage2HpRatio = 0.6f;
        [Tooltip("TODO(SO) 체력 비율이 이 값 이하가 되면 3단계(격노: 붉은 눈·커짐)")]
        [SerializeField, Range(0f, 1f)] private float _stage3HpRatio = 0.3f;
        [Tooltip("TODO(SO) 갑옷이 깨질 때 비틀거리고 포효하는 시간(초). 이 동안 멈춰 있어 반격 타이밍이 된다")]
        [SerializeField, Min(0f)] private float _armorBreakSeconds = 2f;
        [Tooltip("TODO(SO) 2단계 이동 속도 배율")]
        [SerializeField, Min(0f)] private float _stage2MoveMultiplier = 1.3f;
        [Tooltip("TODO(SO) 2단계 공격 속도 배율 (판정 뒤 시간을 줄인다. 예비 동작은 그대로라 피할 수 있다)")]
        [SerializeField, Min(0.01f)] private float _stage2AttackSpeedMultiplier = 1.4f;
        [Tooltip("TODO(SO) 3단계 이동 속도 배율")]
        [SerializeField, Min(0f)] private float _stage3MoveMultiplier = 1.6f;
        [Tooltip("TODO(SO) 3단계 공격 속도 배율")]
        [SerializeField, Min(0.01f)] private float _stage3AttackSpeedMultiplier = 1.8f;
        [Tooltip("TODO(SO) 3단계에서 돌진을 연달아 쓰는 횟수 (1이면 연달아 쓰지 않음)")]
        [SerializeField, Min(1)] private int _stage3ChargeChain = 2;
        [Tooltip("TODO(SO) 연달아 돌진할 때 앞 돌진이 끝나고 다음 돌진을 시작할 수 있기까지(초)")]
        [SerializeField, Min(0f)] private float _chargeChainDelay = 0.3f;
        [Tooltip("TODO(SO) 이어지는 돌진의 최소 거리(m). 빗나간 돌진은 끝까지 달려 대상 바로 앞에서 멈추므로 첫 돌진(ChargeMinRange)보다 짧게 둔다")]
        [SerializeField, Min(0f)] private float _chainChargeMinRange = 1f;
        [Tooltip("TODO(SO) 3단계 돌진 대기시간 배율 (0.5 = 절반)")]
        [SerializeField, Min(0f)] private float _stage3ChargeCooldownMultiplier = 0.5f;
        [Tooltip("TODO(SO) 2단계부터 2연타: 첫 판정 뒤 둘째 예비 동작을 시작하기까지(초)")]
        [SerializeField, Min(0f)] private float _comboGapSeconds = 0.2f;
        [Tooltip("TODO(SO) 2연타 둘째 휘두르기의 예비 동작 시간(초). 첫 휘두르기(AttackWindup)보다 짧다")]
        [SerializeField, Min(0.01f)] private float _comboSecondWindup = 0.35f;

        // 연달아 돌진할 기회가 열려 있는 시간(초). 지나면 보통 대기시간으로 돌아간다. 기술 여유값
        private const float ChainWindowSeconds = 1f;

        private EnemyController _controller;
        private BruteArmorView _armorView;
        private float _nextChargeTime;
        private int _stage = 1;
        private int _chainedCharges;
        private float _chainExpireTime;
        private float _chainFallbackChargeTime;
        private Vector3 _lastHitDirection;

        public ChargeState ChargeState { get; private set; }
        public WallStunState WallStunState { get; private set; }
        public ArmorBreakState ArmorBreakState { get; private set; }
        public BruteComboState ComboState { get; private set; }
        public float ComboGapSeconds => _comboGapSeconds;
        public float ComboSecondWindup => _comboSecondWindup;

        /// <summary>갑옷 단계 (1 중무장, 2 망토 찢김, 3 격노).</summary>
        public int Stage => _stage;
        public float ArmorBreakSeconds => _armorBreakSeconds;

        // 3단계에서는 돌진을 더 자주 쓴다
        private float ChargeCooldown =>
            Mathf.Max(0f, _controller.Data.SpecialCooldown) * (_stage >= 3 ? _stage3ChargeCooldownMultiplier : 1f);

        // 단계에 따라 빨라진다. ChaseState가 매 Tick 이동 속도에 곱한다
        public override float ChaseSpeedMultiplier =>
            _stage >= 3 ? _stage3MoveMultiplier : _stage == 2 ? _stage2MoveMultiplier : 1f;

        public override float AttackSpeedMultiplier =>
            _stage >= 3 ? _stage3AttackSpeedMultiplier : _stage == 2 ? _stage2AttackSpeedMultiplier : 1f;

        protected override void BuildSpecialStates(EnemyController controller)
        {
            _controller = controller;
            // 경고 표시는 없어도 돌진은 동작한다 (프리팹에 TelegraphView가 빠진 경우)
            TelegraphView telegraph = GetComponent<TelegraphView>();
            ChargeState = new ChargeState(controller, this, _chargeTargetMask, telegraph);
            WallStunState = new WallStunState(controller);
            ArmorBreakState = new ArmorBreakState(controller, this);
            ComboState = new BruteComboState(controller, this, controller.Data.AttackAngle, AttackTargetMask);
            // 없으면 부품이 떨어지는 연출 없이 단계만 바뀐다
            _armorView = GetComponent<BruteArmorView>();
        }

        protected override void Reset()
        {
            base.Reset();
            _chargeTargetMask = GameLayers.PartyMask | (1 << GameLayers.Breakable);
        }

        public override void ResetForReuse()
        {
            _nextChargeTime = 0f;
            _stage = 1;
            _chainedCharges = 0;
            _lastHitDirection = Vector3.zero;
            if (_armorView != null)
                _armorView.ResetForReuse();
        }

        // 죽으면 단계 연출(뼈 가루·불씨)을 멈춘다
        public override void OnDying()
        {
            if (_armorView != null)
                _armorView.StopAuras();
        }

        private void OnEnable()
        {
            if (TryGetComponent(out Health health))
                health.Damaged += OnDamaged;
        }

        private void OnDisable()
        {
            if (TryGetComponent(out Health health))
                health.Damaged -= OnDamaged;
        }

        // 체력이 단계 기준 아래로 내려가면 갑옷이 깨진다. 한 번에 두 단계를 넘으면 마지막 단계로 한 번만 깨진다.
        // 죽는 피해면 깨지지 않는다 (Damaged가 Died보다 먼저 온다)
        private void OnDamaged(DamageInfo info, DamageResult result)
        {
            if (_controller == null || !result.Accepted || result.FinalAmount <= 0f || !_controller.Health.IsAlive)
                return;

            Vector3 from = info.Attacker != null ? info.Attacker.transform.position : info.HitPoint;
            _lastHitDirection = transform.position - from;

            float ratio = _controller.Health.Max > 0f ? _controller.Health.Current / _controller.Health.Max : 1f;
            int stage = ratio <= _stage3HpRatio ? 3 : ratio <= _stage2HpRatio ? 2 : 1;
            if (stage <= _stage)
                return;

            _stage = stage;
            _chainedCharges = 0;
            if (_armorView != null)
                _armorView.Shed(stage, _lastHitDirection);

            // 등장 중이면 상태는 그대로 두고 단계만 바꾼다
            if (_controller.CurrentState != _controller.SpawnState)
                _controller.ChangeState(ArmorBreakState);
        }

        public override IEnemyState PickSpecialState()
        {
            // 연달아 돌진할 기회를 놓쳤으면 보통 대기시간으로 돌아간다
            if (_chainedCharges > 0 && Time.time > _chainExpireTime)
            {
                _chainedCharges = 0;
                _nextChargeTime = _chainFallbackChargeTime;
            }

            if (_controller == null || !_controller.HasTarget)
                return null;

            // 이미 넘어졌거나 붙잡힌 대상에게는 쓰지 않는다 (기획 5.2·7.3). 수신기가 없는 대상(JU12 전)은 확인하지 않는다
            if (TargetSelector.IsIncapacitated(_controller.Target))
                return null;

            Vector3 from = _controller.transform.position;
            Vector3 to = _controller.Target.Object.transform.position;
            Vector3 offset = to - from;
            offset.y = 0f;
            float sqrDistance = offset.sqrMagnitude;

            if (Time.time < _nextChargeTime)
                return null;

            // 이어지는 돌진은 대상 바로 앞에서 다시 출발하므로 최소 거리를 따로 쓴다
            float minRange = _chainedCharges > 0 ? _chainChargeMinRange : _controller.Data.ChargeMinRange;
            float maxRange = _controller.Data.SpecialRange;
            if (sqrDistance < minRange * minRange || sqrDistance > maxRange * maxRange)
                return null;

            // 대상까지 벽 없이 곧게 갈 수 있을 때만 (벽 너머 대상에게 돌진해 바로 기절하지 않게).
            // 사이의 통·상자는 부수고 지나가므로 막힘으로 보지 않는다
            if (ChargeState.RaycastWall(from, to, out _))
                return null;

            return ChargeState;
        }

        // 넘어뜨린 대상을 계속 때리지 않고 다른 대상을 고른다 (기획 7.4). 대상 고르기는 TargetSelector가 한다
        public override bool AvoidsIncapacitatedTargets => true;

        /// <summary>
        /// 다른 대상이 없어 무력화된 대상을 노리는 중이면 때리지 않고 곁에서 기다린다 (null이면 ChaseState가 계속 쫓는다).
        /// 대상이 일어나면 바로 다시 공격한다.
        /// </summary>
        public override IEnemyState PickAttackState()
        {
            if (_controller != null && _controller.HasTarget && TargetSelector.IsIncapacitated(_controller.Target))
                return null;

            // 이어지는 돌진을 기다리는 동안은 휘두르지 않는다 (돌진이 끝나면 대상이 공격 거리 안이라 바로 2연타가 시작돼 기회를 놓쳤다)
            if (_chainedCharges > 0 && Time.time <= _chainExpireTime)
                return null;

            // 2단계부터는 2연타
            return _stage >= 2 ? ComboState : base.PickAttackState();
        }

        /// <summary>ChargeState가 끝날 때(어떻게 끝났든) 부른다. 이때부터 SpecialCooldown을 센다.</summary>
        public void StartChargeCooldown()
        {
            // 3단계: 정해진 횟수만큼 곧바로 다시 돌진한다 (대상이 돌진 거리 안에 있을 때만 실제로 나간다)
            int chain = _stage >= 3 ? _stage3ChargeChain : 1;
            _chainedCharges++;
            if (_chainedCharges < chain)
            {
                _nextChargeTime = Time.time + _chargeChainDelay;
                // 이 안에 이어서 돌진하지 못하면(대상이 거리 밖) 보통 대기시간으로 돌아간다
                _chainExpireTime = _nextChargeTime + ChainWindowSeconds;
                _chainFallbackChargeTime = Time.time + ChargeCooldown;
                return;
            }

            _chainedCharges = 0;
            _nextChargeTime = Time.time + ChargeCooldown;
        }

        private void OnDrawGizmosSelected()
        {
            if (_controller == null)
                return;

            if (_controller.CurrentState != ChargeState)
                return;

            // 돌진 경로: 조준 중 노랑, 고정 뒤 빨강
            Vector3 origin = transform.position + Vector3.up * 0.1f;
            Vector3 end = origin + ChargeState.Direction * ChargeState.RemainingDistance;
            Gizmos.color = ChargeState.IsDirectionLocked ? Color.red : Color.yellow;
            Gizmos.DrawLine(origin, end);
            Gizmos.DrawWireSphere(end, _controller.Data.ChargeWidth * 0.5f);
        }
    }
}
