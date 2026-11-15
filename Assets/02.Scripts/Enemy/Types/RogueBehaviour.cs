using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Rogue: 빠른 특수 몬스터. 공격 슬롯을 쓰지 않는다 (EnemyData.UsesAttackSlot = false).
    /// 공격 각도 90°는 프리팹(Rogue Variant) 인스펙터 값이다.
    /// 접근(HJ14): ChaseState 대신 FlankState. 대상의 옆·뒤 지점으로 먼저 돌아간 뒤 다가가 공격한다.
    /// 덮치기(HJ15): 대상이 SpecialRange 안이고, 대기시간이 끝났고, 대상이 무력화(넘어짐·붙잡힘) 상태가 아니고,
    /// 대상까지 NavMesh 직선이 열려 있으면 PounceState → 붙잡으면 GrabState, 빗나가거나 풀리면 RogueRecoverState.
    /// </summary>
    public sealed class RogueBehaviour : EnemyBehaviour
    {
        private EnemyController _controller;
        private FlankState _flankState;
        private float _nextPounceTime;

        public PounceState PounceState { get; private set; }
        public GrabState GrabState { get; private set; }
        public RogueRecoverState RecoverState { get; private set; }

        /// <summary>붙잡고 있는 대상. 없으면 null. 동료 AI 쪽(ICompanionThreat.GrabbedTarget)이 읽을 자리.</summary>
        public GameObject GrabbedTarget => GrabState != null ? GrabState.Victim : null;

        protected override IEnemyState CreateChaseState(EnemyController controller)
        {
            _controller = controller;
            _flankState = new FlankState(controller);
            return _flankState;
        }

        protected override void BuildSpecialStates(EnemyController controller)
        {
            _controller = controller;
            PounceState = new PounceState(controller, this);
            GrabState = new GrabState(controller, this);
            RecoverState = new RogueRecoverState(controller);
        }

        public override void ResetForReuse()
        {
            _nextPounceTime = 0f;
        }

        public override IEnemyState PickSpecialState()
        {
            if (_controller == null || !_controller.HasTarget || Time.time < _nextPounceTime)
                return null;

            // 이미 넘어졌거나 붙잡힌 대상에게는 쓰지 않는다. 수신기가 없는 대상(JU12 전)은 확인하지 않는다
            if (TargetSelector.IsIncapacitated(_controller.Target))
                return null;

            Vector3 from = _controller.transform.position;
            Vector3 to = _controller.Target.Object.transform.position;
            Vector3 offset = to - from;
            offset.y = 0f;
            float range = _controller.Data.SpecialRange;
            if (offset.sqrMagnitude > range * range)
                return null;

            // 벽 너머 대상에게는 뛰지 않는다
            if (EnemyMotor.RaycastWall(from, to, NavMesh.AllAreas, out _))
                return null;

            return PounceState;
        }

        /// <summary>덮치기가 끝날 때(빗나감·끊김)와 붙잡기가 풀릴 때 부른다. 이때부터 SpecialCooldown을 센다.</summary>
        public void StartPounceCooldown()
        {
            _nextPounceTime = Time.time + Mathf.Max(0f, _controller.Data.SpecialCooldown);
        }

        // 상태 전환 없이 꺼질 때(씬 정리 등)도 붙잡은 대상을 놓고 구독을 푼다. 풀 반환은 상태의 Exit가 먼저 처리한다
        private void OnDisable()
        {
            GrabState?.Abort();
        }

        private void OnDrawGizmosSelected()
        {
            if (_controller == null)
                return;

            if (_controller.CurrentState == PounceState)
            {
                // 덮치기 착지 원: 조준 중 노랑, 고정 뒤 빨강
                Gizmos.color = PounceState.IsLocked ? Color.red : Color.yellow;
                Gizmos.DrawWireSphere(PounceState.Center, PounceState.CatchRadius);
                return;
            }

            if (_controller.CurrentState != _flankState || !_flankState.IsFlanking)
                return;

            // 돌아가는 중인 측면 지점
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(transform.position + Vector3.up * 0.1f, _flankState.FlankPoint + Vector3.up * 0.1f);
            Gizmos.DrawWireSphere(_flankState.FlankPoint, 0.3f);
        }
    }
}
