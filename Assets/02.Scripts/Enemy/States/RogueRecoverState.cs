using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Rogue가 덮치기 뒤에 틈을 보이는 상태 (HJ15). 들어오기 전에 Prepare 둘 중 하나를 부른다.
    /// 빗나감(PrepareStumble): 제자리에서 비틀거린 뒤 추격.
    /// 붙잡기 풀림(PrepareReleased): 대상 반대쪽으로 튕겨 나가 기절 → 물러남 → 추격.
    /// 덮치기 준비(PrepareBackoff, 11/16): 대기시간이 끝났는데 너무 가까우면 기절 없이 걸어서 물러난 뒤 바로 덮친다.
    /// 물러날 자리는 RogueBehaviour가 찾아서 넘긴다 (11/25: 좁은 곳에서 일직선으로만 물러나면 벽에 막혀 덮치기가 취소됐다).
    /// 돌아서는 동작은 따로 없다. 덮치기 조준(경고) 동안 대상 쪽으로 돈다.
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
        // 물러난 뒤 추격 대신 덮치기를 시도하는지 (PrepareBackoff)
        private bool _pounceAfter;
        // 덮치기 준비: 물러날 지점과 그곳까지 걸을 길이 (RogueBehaviour가 찾은 자리)
        private Vector3 _backoffPoint;
        private float _backoffPathLength;
        // 걸어서 물러나는 중인지 (Exit에서 속도 배율을 되돌린다)
        private bool _isWalkingAway;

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
            _pounceAfter = false;
        }

        /// <summary>붙잡기가 풀렸다: victimPosition 반대쪽으로 튕겨 나가 기절한 뒤 물러난다.</summary>
        public void PrepareReleased(Vector3 victimPosition)
        {
            EnemyData data = _controller.Data;
            _stunSeconds = Mathf.Max(0f, data.GrabReleaseStunSeconds);
            _knockback = Mathf.Max(0f, data.GrabReleaseKnockback);
            _retreatDistance = Mathf.Max(0f, data.GrabRetreatDistance);
            _awayFrom = victimPosition;
            _pounceAfter = false;
        }

        /// <summary>덮치기 준비: point(덮칠 수 있는 자리)까지 걸어서 물러난 뒤, 조건이 맞으면 바로 덮친다. pathLength = 그곳까지 걸을 길이.</summary>
        public void PrepareBackoff(Vector3 point, float pathLength)
        {
            _stunSeconds = 0f;
            _knockback = 0f;
            _retreatDistance = 0f;
            _backoffPoint = point;
            _backoffPathLength = Mathf.Max(0f, pathLength);
            _pounceAfter = true;
        }

        public void Enter()
        {
            _phase = Phase.Stun;
            _elapsed = 0f;
            _controller.Motor.Stop();
            if (_knockback > 0f)
                _controller.Motor.Displace(AwayDirection(_awayFrom), _knockback, KnockbackSeconds);
            // 빗나갔으면 착지 모션, 튕겨 나갔으면(또는 착지 상태가 없으면) 피격 모션을 그 시간 동안 잠가 둔다.
            // 덮치기 준비(기절 없음)는 모션 없이 바로 물러난다
            if (_stunSeconds > 0f || _knockback > 0f)
            {
                if (_knockback > 0f || !_controller.Anim.PlayLand(_stunSeconds))
                    _controller.Anim.PlayHit(_stunSeconds);
            }
        }

        public void Tick(float deltaTime)
        {
            _elapsed += deltaTime;

            if (_phase == Phase.Stun)
            {
                if (_elapsed < _stunSeconds)
                    return;

                if (!TryBeginRetreat())
                    Finish();
                return;
            }

            // 덮치기 준비로 물러나는 중에 숨은 지 오래됐으면 지금 자리에서 뛸 수 있을 때 바로 덮친다 (11/27)
            if (_pounceAfter && _controller.Behaviour is RogueBehaviour backingOff)
            {
                IEnemyState early = backingOff.PickPounceDuringBackoff();
                if (early != null)
                {
                    _pounceAfter = false;
                    _controller.ChangeState(early);
                    return;
                }
            }

            EnemyMotor motor = _controller.Motor;
            motor.MoveTo(_retreatPoint, RetreatStoppingDistance);
            _controller.Anim.SetMoveSpeed(motor.CurrentSpeed);

            if (motor.IsAtDestination || _elapsed >= _retreatTimeout)
                Finish();
        }

        // 다음 상태로 넘어간다. 덮치기 준비였으면 바로 덮치고, 못 덮치면(벽·대상 무력화 등) 추격으로 돌아간다
        private void Finish()
        {
            if (_pounceAfter && _controller.Behaviour is RogueBehaviour rogue)
            {
                _pounceAfter = false;
                IEnemyState pounce = rogue.PickPounceAfterBackoff();
                if (pounce != null)
                {
                    _controller.ChangeState(pounce);
                    return;
                }
            }

            _controller.ChangeState(_controller.ChaseState);
        }

        public void Exit()
        {
            if (_isWalkingAway)
            {
                _isWalkingAway = false;
                _controller.Motor.StateSpeedMultiplier = 1f;
            }

            _controller.Motor.Stop();
            _controller.Anim.SetMoveSpeed(0f);
        }


        // 물러날 지점을 정한다. 덮치기 준비는 받은 자리, 붙잡기 풀림은 대상(없으면 붙잡았던 자리) 반대쪽 일직선.
        // 물러날 필요가 없거나 자리가 없으면 false
        private bool TryBeginRetreat()
        {
            float walkDistance;
            if (_pounceAfter)
            {
                _retreatPoint = _backoffPoint;
                walkDistance = _backoffPathLength;
            }
            else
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
                walkDistance = _retreatDistance;
            }

            _phase = Phase.Retreat;
            _elapsed = 0f;

            // 덮치기 준비는 등을 보이며 걸어서 물러난다 (풀린 뒤 후퇴는 평소 속도로 달린다)
            float speed = _controller.Data.MoveSpeed;
            float walkSpeed = _controller.Data.PounceBackoffSpeed;
            if (_pounceAfter && walkSpeed > 0f && speed > 0f)
            {
                _isWalkingAway = true;
                _controller.Motor.StateSpeedMultiplier = walkSpeed / speed;
                speed = walkSpeed;
                // 직전 공격 모션이 잠겨 있으면 그 자세로 미끄러지므로 바로 걷는 모션으로 넘긴다
                _controller.Anim.ReleaseLock();
            }

            _retreatTimeout = walkDistance / Mathf.Max(0.1f, speed) + RetreatTimeoutMargin;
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
