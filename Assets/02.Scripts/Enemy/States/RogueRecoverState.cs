using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Rogue가 덮치기 뒤에 틈을 보이는 상태 (HJ15). 들어오기 전에 Prepare 둘 중 하나를 부른다.
    /// 빗나감(PrepareStumble): 제자리에서 비틀거린 뒤 추격.
    /// 붙잡기 풀림(PrepareReleased): 대상 반대쪽으로 튕겨 나가 기절 → 물러남 → 추격.
    /// 비틀거림·기절 중에는 경직·밀림으로 끊기지 않는다 (끊기면 바로 추격으로 돌아가 틈이 짧아진다). 물러나는 중에는 끊긴다.
    /// </summary>
    public sealed class RogueRecoverState : IEnemyState
    {
        // 튕겨 나가는 데 걸리는 시간(초). 연출 값
        private const float KnockbackSeconds = 0.2f;
        // 물러날 지점에 서야 하므로 정지 거리를 작게 준다
        private const float RetreatStoppingDistance = 0.1f;
        private const float NavMeshSampleRadius = 1f;
        // 무리에 막혀 물러날 지점에 못 닿을 때를 대비해, 걸어서 걸리는 시간에 이만큼 더 기다리고 끝낸다
        private const float RetreatTimeoutMargin = 1f;

        private enum Phase { Stun, Retreat }

        private readonly EnemyController _controller;
        private float _stunSeconds;
        private float _knockback;
        private float _retreatDistance;
        private Vector3 _awayFrom;

        private Phase _phase;
        private float _elapsed;
        private float _retreatTimeout;
        private Vector3 _retreatPoint;

        public RogueRecoverState(EnemyController controller)
        {
            _controller = controller;
        }

        public bool CanStagger => _phase == Phase.Retreat;
        public bool CanDisplace => _phase == Phase.Retreat;

        /// <summary>덮치기가 빗나갔다: 제자리에서 비틀거린다 (EnemyData.PounceMissStumbleSeconds).</summary>
        public void PrepareStumble()
        {
            _stunSeconds = Mathf.Max(0f, _controller.Data.PounceMissStumbleSeconds);
            _knockback = 0f;
            _retreatDistance = 0f;
        }

        /// <summary>붙잡기가 풀렸다: victimPosition 반대쪽으로 튕겨 나가 기절한 뒤 물러난다.</summary>
        public void PrepareReleased(Vector3 victimPosition)
        {
            EnemyData data = _controller.Data;
            _stunSeconds = Mathf.Max(0f, data.GrabReleaseStunSeconds);
            _knockback = Mathf.Max(0f, data.GrabReleaseKnockback);
            _retreatDistance = Mathf.Max(0f, data.GrabRetreatDistance);
            _awayFrom = victimPosition;
        }

        public void Enter()
        {
            _phase = Phase.Stun;
            _elapsed = 0f;
            _controller.Motor.Stop();
            if (_knockback > 0f)
                _controller.Motor.Displace(AwayDirection(_awayFrom), _knockback, KnockbackSeconds);
            // 빗나갔으면 착지 모션, 튕겨 나갔으면(또는 착지 상태가 없으면) 피격 모션을 그 시간 동안 잠가 둔다
            if (_knockback > 0f || !_controller.Anim.PlayLand(_stunSeconds))
                _controller.Anim.PlayHit(_stunSeconds);
        }

        public void Tick(float deltaTime)
        {
            _elapsed += deltaTime;

            if (_phase == Phase.Stun)
            {
                if (_elapsed < _stunSeconds)
                    return;

                if (!TryBeginRetreat())
                    _controller.ChangeState(_controller.ChaseState);
                return;
            }

            EnemyMotor motor = _controller.Motor;
            motor.MoveTo(_retreatPoint, RetreatStoppingDistance);
            _controller.Anim.SetMoveSpeed(motor.CurrentSpeed);
            if (motor.IsAtDestination || _elapsed >= _retreatTimeout)
                _controller.ChangeState(_controller.ChaseState);
        }

        public void Exit()
        {
            _controller.Motor.Stop();
            _controller.Anim.SetMoveSpeed(0f);
        }

        // 지금 대상(없으면 붙잡았던 자리) 반대쪽으로 물러날 지점을 정한다. 물러날 필요가 없거나 자리가 없으면 false
        private bool TryBeginRetreat()
        {
            if (_retreatDistance <= 0f)
                return false;

            Vector3 self = _controller.transform.position;
            Vector3 from = _controller.HasTarget ? _controller.Target.Object.transform.position : _awayFrom;
            Vector3 point = self + AwayDirection(from) * _retreatDistance;
            // 벽이 있으면 벽 앞까지만 물러난다
            if (EnemyMotor.RaycastWall(self, point, NavMesh.AllAreas, out NavMeshHit wall))
                point = wall.position;
            else if (NavMesh.SamplePosition(point, out NavMeshHit ground, NavMeshSampleRadius, NavMesh.AllAreas))
                point = ground.position;
            else
                return false;

            _retreatPoint = point;
            _phase = Phase.Retreat;
            _elapsed = 0f;
            _retreatTimeout = _retreatDistance / Mathf.Max(0.1f, _controller.Data.MoveSpeed) + RetreatTimeoutMargin;
            _controller.Motor.Resume();
            return true;
        }

        // from → 나 방향 (수평 단위 벡터). 겹쳐 있으면 뒤쪽
        private Vector3 AwayDirection(Vector3 from)
        {
            Vector3 direction = _controller.transform.position - from;
            direction.y = 0f;
            return direction.sqrMagnitude > 0.0001f ? direction.normalized : -_controller.transform.forward;
        }
    }
}
