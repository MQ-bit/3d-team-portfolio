using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Brute: 느리고 단단한 특수 몬스터. 공격 슬롯을 쓰지 않고 대상에게 곧장 간다 (EnemyData.UsesAttackSlot = false).
    /// 등장 1.2초, 공격 각도 100°는 프리팹(Brute Variant) 인스펙터 값이다.
    /// 돌진(HJ13): 대상이 최소 거리 ~ SpecialRange 안이고, 대기시간이 끝났고, 대상이 무력화(넘어짐·붙잡힘) 상태가 아니고,
    /// 대상까지 NavMesh 직선이 열려 있으면 ChargeState.
    /// 벽에 부딪히면 WallStunState.
    /// </summary>
    public sealed class BruteBehaviour : EnemyBehaviour
    {
        [Header("돌진 (HJ13)")]
        [Tooltip("TODO(SO): EnemyData에 없어 임시로 여기 둔다 (가안 0.6, 송재현에게 추가 요청). 경고(SpecialWarning) 시작 후 이 시간에 방향을 고정한다")]
        [SerializeField, Min(0f)] private float _chargeAimLockSeconds = 0.6f;

        [Tooltip("TODO(SO): EnemyData에 없어 임시로 여기 둔다 (가안 3, 송재현에게 추가 요청). 대상이 이보다 가까우면 돌진하지 않는다. 최대 거리는 SpecialRange")]
        [SerializeField, Min(0f)] private float _chargeMinRange = 3f;

        [Tooltip("TODO(SO): EnemyData에 없어 임시로 여기 둔다 (가안 0.8, 송재현에게 추가 요청). 돌진이 끝난 뒤 숨 고르기 시간(초)")]
        [SerializeField, Min(0f)] private float _chargeRecoverySeconds = 0.8f;

        [Tooltip("돌진이 찾는 레이어. 프리팹 레이어 배정 전에는 Everything으로 두고 팀으로 거른다. 배정 후 Player·Companion으로 좁힌다")]
        [SerializeField] private LayerMask _chargeTargetMask = ~0;

        private EnemyController _controller;
        private float _nextChargeTime;

        public ChargeState ChargeState { get; private set; }
        public WallStunState WallStunState { get; private set; }

        protected override void BuildSpecialStates(EnemyController controller)
        {
            _controller = controller;
            // 경고 표시는 없어도 돌진은 동작한다 (프리팹에 TelegraphView가 빠진 경우)
            TelegraphView telegraph = GetComponent<TelegraphView>();
            ChargeState = new ChargeState(controller, this, _chargeAimLockSeconds, _chargeRecoverySeconds, _chargeTargetMask,
                                          telegraph);
            WallStunState = new WallStunState(controller);
        }

        public override void ResetForReuse()
        {
            _nextChargeTime = 0f;
        }

        public override IEnemyState PickSpecialState()
        {
            if (_controller == null || !_controller.HasTarget || Time.time < _nextChargeTime)
                return null;

            // 이미 넘어졌거나 붙잡힌 대상에게는 쓰지 않는다 (기획 5.2·7.3). 수신기가 없는 대상(JU12 전)은 확인하지 않는다
            if (TargetSelector.IsIncapacitated(_controller.Target))
                return null;

            Vector3 from = _controller.transform.position;
            Vector3 to = _controller.Target.Object.transform.position;
            Vector3 offset = to - from;
            offset.y = 0f;
            float sqrDistance = offset.sqrMagnitude;
            float maxRange = _controller.Data.SpecialRange;
            if (sqrDistance < _chargeMinRange * _chargeMinRange || sqrDistance > maxRange * maxRange)
                return null;

            // 대상까지 벽·장애물 없이 곧게 갈 수 있을 때만 (벽 너머 대상에게 돌진해 바로 기절하지 않게)
            if (EnemyMotor.RaycastWall(from, to, NavMesh.AllAreas, out _))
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

            return base.PickAttackState();
        }

        /// <summary>ChargeState가 끝날 때(어떻게 끝났든) 부른다. 이때부터 SpecialCooldown을 센다.</summary>
        public void StartChargeCooldown()
        {
            _nextChargeTime = Time.time + Mathf.Max(0f, _controller.Data.SpecialCooldown);
        }

        private void OnDrawGizmosSelected()
        {
            if (_controller == null || _controller.CurrentState != ChargeState)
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
