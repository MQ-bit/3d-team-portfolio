using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Rogue 치고 빠지기 (11/24). 기본 공격을 몇 번 한 뒤 들어온다 (RogueBehaviour.PickAttackState).
    /// 물러나기: 대상에게서 바깥쪽(대상 등 쪽으로 조금 비스듬히)으로 반지름만큼 벗어난다.
    /// 돌기: 대상 둘레를 같은 반지름으로 돌아 대상의 등 쪽(뒤 공격 각도 밖)에 들어서면 Chase로 넘어가 파고든다.
    /// 대상이 계속 돌아서 등을 못 잡으면 시간 제한 뒤 그 자리에서 파고든다.
    /// 물러날 자리가 없으면(구석) Prepare가 false를 돌려주고, 그때는 제자리에서 계속 때린다.
    /// 도는 중에도 덮치기 조건이 맞으면 덮친다.
    /// </summary>
    public sealed class RogueSkirmishState : IEnemyState
    {
        // 물러날 자리에 서야 하므로 정지 거리를 작게 준다
        private const float StoppingDistance = 0.3f;
        private const float NavMeshSampleRadius = 1f;
        // 물러날 방향: 대상 → 나 방향에서 등 쪽으로 이만큼 비튼다(도). 안 되면 비틀지 않거나 반대로 비틀어 본다
        private const float RetreatTwistDegrees = 35f;
        // 둘레를 돌 때 한 번에 앞서 잡는 각도(도). 작으면 대상 쪽으로 파고들고, 크면 원을 가로지른다
        private const float OrbitStepDegrees = 50f;
        // 물러나기에서 이 거리(반지름 − 여유) 밖이면 돌기로 넘어간다
        private const float RetreatArriveMargin = 0.5f;

        private enum Phase { Retreat, Circle }

        private readonly EnemyController _controller;
        private readonly RogueBehaviour _rogue;
        private Phase _phase;
        private float _radius;
        private float _behindAngle;
        private float _timeout;
        private float _elapsed;
        // 도는 방향 (+1 = 대상 기준 시계 반대, -1 = 시계). 지금 있는 쪽 그대로 돌아 대상 앞을 가로지르지 않는다
        private float _side;
        // 대상 → 물러날 자리 방향 (월드, 수평 단위). 들어올 때 한 번 정한다
        private Vector3 _retreatDirection;

        public RogueSkirmishState(EnemyController controller, RogueBehaviour rogue)
        {
            _controller = controller;
            _rogue = rogue;
        }

        public bool CanStagger => true;
        public bool CanDisplace => true;

        /// <summary>디버그 표시용: 지금 향하는 지점.</summary>
        public Vector3 MovePoint { get; private set; }

        /// <summary>
        /// 들어가기 전에 부른다. radius = 대상에게서 벗어날 거리, behindAngle = 이 각도(대상 정면 기준) 밖에 들어서면 파고든다,
        /// timeout = 등을 못 잡아도 파고드는 시간. 물러날 자리가 없으면 false (구석: 제자리에서 계속 때린다).
        /// </summary>
        public bool Prepare(float radius, float behindAngle, float timeout)
        {
            if (!_controller.HasTarget)
                return false;

            _radius = Mathf.Max(0.5f, radius);
            _behindAngle = Mathf.Clamp(behindAngle, 0f, 179f);
            _timeout = Mathf.Max(0f, timeout);

            Transform target = _controller.Target.Object.transform;
            Vector3 targetPosition = target.position;
            Vector3 forward = Flat(target.forward);
            Vector3 toSelf = Flat(_controller.transform.position - targetPosition);
            if (toSelf.sqrMagnitude < 0.0001f)
                toSelf = -Flat(_controller.transform.forward);
            if (forward.sqrMagnitude < 0.0001f)
                forward = -toSelf;

            float selfAngle = Vector3.SignedAngle(forward, toSelf, Vector3.up);
            _side = selfAngle >= 0f ? 1f : -1f;

            // 등 쪽으로 비틀어 물러나는 게 먼저, 막히면 곧장 뒤로, 그것도 막히면 반대로 비틀어 본다
            for (int i = 0; i < 3; i++)
            {
                float twist = RetreatTwistDegrees * _side * (1 - i);
                Vector3 direction = Quaternion.AngleAxis(twist, Vector3.up) * toSelf.normalized;
                if (TryGetRingPoint(targetPosition, direction, out _))
                {
                    _retreatDirection = direction;
                    return true;
                }
            }

            return false;
        }

        public void Enter()
        {
            _phase = Phase.Retreat;
            _elapsed = 0f;
            _controller.Motor.StateSpeedMultiplier = 1f;
            _controller.Motor.Resume();
            // 직전 공격 모션이 잠겨 있으면 그 자세로 미끄러지므로 바로 달리는 모션으로 넘긴다
            _controller.Anim.ReleaseLock();
        }

        public void Tick(float deltaTime)
        {
            // 끌려가는 중에는 끝날 때까지 기다린다
            if (_controller.Motor.IsDisplaced)
            {
                _controller.Anim.SetMoveSpeed(0f);
                return;
            }

            IEnemyState special = _controller.Behaviour.PickSpecialState();
            if (special != null)
            {
                _controller.ChangeState(special);
                return;
            }

            _elapsed += deltaTime;
            if (!_controller.HasTarget || _elapsed >= _timeout)
            {
                DashIn();
                return;
            }

            Transform target = _controller.Target.Object.transform;
            Vector3 targetPosition = target.position;
            Vector3 toSelf = Flat(_controller.transform.position - targetPosition);
            EnemyMotor motor = _controller.Motor;

            if (_phase == Phase.Retreat)
            {
                // 대상이 움직이면 물러날 자리도 따라간다. 벽에 가로막혔으면 그 자리에서 돌기 시작한다
                if (toSelf.magnitude >= _radius - RetreatArriveMargin
                    || !TryGetRingPoint(targetPosition, _retreatDirection, out Vector3 retreatPoint))
                {
                    _phase = Phase.Circle;
                }
                else
                {
                    MovePoint = retreatPoint;
                    motor.MoveTo(retreatPoint, StoppingDistance);
                    if (motor.IsAtDestination)
                        _phase = Phase.Circle;
                }
            }

            if (_phase == Phase.Circle)
            {
                Vector3 forward = Flat(target.forward);
                float angle = forward.sqrMagnitude < 0.0001f || toSelf.sqrMagnitude < 0.0001f
                    ? 180f
                    : Vector3.SignedAngle(forward, toSelf, Vector3.up);

                // 등 쪽에 들어섰으면 파고든다 (잔상 연출)
                if (Mathf.Abs(angle) >= _behindAngle)
                {
                    _rogue.OnDashInFromBehind();
                    DashIn();
                    return;
                }

                // 도는 방향으로 조금 앞선 둘레 지점. 벽이면 더 돌 수 없으니 그 자리에서 파고든다
                Vector3 direction = Quaternion.AngleAxis(angle + OrbitStepDegrees * _side, Vector3.up) * forward.normalized;
                if (!TryGetRingPoint(targetPosition, direction, out Vector3 orbitPoint))
                {
                    DashIn();
                    return;
                }

                MovePoint = orbitPoint;
                motor.MoveTo(orbitPoint, StoppingDistance);
            }

            _controller.Anim.SetMoveSpeed(motor.CurrentSpeed);
        }

        public void Exit()
        {
            _controller.Motor.Stop();
            _controller.Anim.SetMoveSpeed(0f);
        }

        // 대상에게 다가가 때린다. 접근 상태(FlankState)는 이미 옆·뒤이거나 가까우면 돌지 않고 곧장 다가간다
        private void DashIn()
        {
            _controller.ChangeState(_controller.ChaseState);
        }

        // 대상에서 direction으로 반지름만큼 떨어진 지점. 걸을 수 있고 대상과 벽으로 갈리지 않았을 때만 true
        private bool TryGetRingPoint(Vector3 targetPosition, Vector3 direction, out Vector3 point)
        {
            point = targetPosition + direction * _radius;
            if (!NavMesh.SamplePosition(point, out NavMeshHit hit, NavMeshSampleRadius, NavMesh.AllAreas))
                return false;

            point = hit.position;
            return !EnemyMotor.RaycastWall(targetPosition, point, NavMesh.AllAreas, out _);
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }
    }
}
