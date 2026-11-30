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
        // 조준으로 다 못 돌아도 봐주는 각도(도). 판정 여유값
        private const float ChargeAimSlackDegrees = 10f;

        [Header("돌진 (HJ13)")]
        [Tooltip("돌진이 찾는 레이어 (Player·Companion + 부수고 지나갈 통·상자 Breakable). 레이어로 후보를 줄이고 팀으로 한 번 더 거른다")]
        [SerializeField] private LayerMask _chargeTargetMask;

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
        // 갑옷 단계 수치는 EnemyData (ArmorStage*·Stage*·Combo*·ChargeChain*, 11/24)
        public float ComboGapSeconds => _controller.Data.ComboGapSeconds;
        public float ComboSecondWindup => _controller.Data.ComboSecondWindup;

        /// <summary>갑옷 단계 (1 중무장, 2 망토 찢김, 3 격노).</summary>
        public int Stage => _stage;
        public float ArmorBreakSeconds => _controller.Data.ArmorBreakSeconds;

        // 3단계에서는 돌진을 더 자주 쓴다
        private float ChargeCooldown =>
            Mathf.Max(0f, _controller.Data.SpecialCooldown) * (_stage >= 3 ? _controller.Data.Stage3ChargeCooldownMultiplier : 1f);

        // 단계에 따라 빨라진다. ChaseState가 매 Tick 이동 속도에 곱한다
        public override float ChaseSpeedMultiplier =>
            _stage >= 3 ? _controller.Data.Stage3MoveMultiplier : _stage == 2 ? _controller.Data.Stage2MoveMultiplier : 1f;

        public override float AttackSpeedMultiplier =>
            _stage >= 3 ? _controller.Data.Stage3AttackSpeedMultiplier : _stage == 2 ? _controller.Data.Stage2AttackSpeedMultiplier : 1f;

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
            int stage = ratio <= _controller.Data.ArmorStage3HpRatio ? 3 : ratio <= _controller.Data.ArmorStage2HpRatio ? 2 : 1;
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
            float minRange = _chainedCharges > 0 ? _controller.Data.ChainChargeMinRange : _controller.Data.ChargeMinRange;
            float maxRange = _controller.Data.SpecialRange;
            if (sqrDistance < minRange * minRange || sqrDistance > maxRange * maxRange)
                return null;

            // 조준 시간 안에 대상 쪽으로 다 돌 수 있을 때만 (11/27). 조준 회전에 한계가 있어(ChargeTurnSpeed) 등 뒤 대상에게 시작하면
            // 최대 90° 어긋난 방향으로 달린다. 못 돌면 추격(걸으며 대상 쪽으로 돎)을 이어 가다 다음 프레임에 다시 본다
            EnemyData data = _controller.Data;
            float turnSpeed = data.ChargeTurnSpeed > 0f ? data.ChargeTurnSpeed : data.AimTurnSpeed;
            if (turnSpeed > 0f && sqrDistance > 0.0001f
                && Vector3.Angle(_controller.transform.forward, offset) > turnSpeed * data.ChargeAimLockSeconds + ChargeAimSlackDegrees)
            {
                return null;
            }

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
            int chain = _stage >= 3 ? _controller.Data.Stage3ChargeChain : 1;
            _chainedCharges++;
            if (_chainedCharges < chain)
            {
                _nextChargeTime = Time.time + _controller.Data.ChargeChainDelay;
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
