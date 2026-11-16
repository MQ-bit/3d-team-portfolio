using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Rogue의 접근 상태 (HJ14). ChaseState 자리에 끼운다 (RogueBehaviour.CreateChaseState).
    /// 대상의 옆·뒤 지점(EnemyData.FlankAngleRange·FlankDistanceRange)으로 먼저 돌아간 뒤 대상에게 다가가 공격한다.
    /// 이미 가까이 있거나(FlankDistanceRange 최소값 안) 대상의 옆·뒤에 있으면 돌지 않고 바로 다가간다
    /// — 한 대 때릴 때마다 멀리 돌아 나가지 않게.
    /// 다가가는 단계는 ChaseState를 그대로 쓴다 (특수 상태·공격 전환·대상 없음 처리).
    /// </summary>
    public sealed class FlankState : IEnemyState
    {
        // 측면 지점에 서야 하므로 정지 거리를 작게 준다
        private const float FlankStoppingDistance = 0.1f;
        // 측면 지점에서 이 거리 안이면 도착으로 본다
        private const float FlankArriveDistance = 0.6f;
        // 측면 지점 근처에서 걸을 수 있는 자리를 찾는 반경
        private const float NavMeshSampleRadius = 1f;

        private readonly EnemyController _controller;
        private readonly ChaseState _approach;
        private bool _isFlanking;
        // 대상 → 측면 지점 방향(월드, 수평 단위 벡터). 들어올 때 한 번 정한다.
        // 대상이 몸을 돌릴 때마다 지점이 따라 돌면 끝없이 쫓게 된다
        private Vector3 _flankDirection;
        private float _flankDistance;

        public FlankState(EnemyController controller)
        {
            _controller = controller;
            _approach = new ChaseState(controller);
        }

        public bool CanStagger => true;
        public bool CanDisplace => true;

        /// <summary>측면 지점으로 돌아가는 중인지 (false면 대상에게 다가가는 중). 디버그 표시용.</summary>
        public bool IsFlanking => _isFlanking;
        /// <summary>지금 향하는 측면 지점. IsFlanking일 때만 쓴다.</summary>
        public Vector3 FlankPoint { get; private set; }

        public void Enter()
        {
            _approach.Enter();
            _isFlanking = _controller.HasTarget && TryPickFlank();
        }

        public void Tick(float deltaTime)
        {
            if (!_isFlanking)
            {
                _approach.Tick(deltaTime);
                return;
            }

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

            // 대상이 사라졌으면 측면 지점이 의미가 없다. 다가가는 단계가 처리한다 (제자리 대기)
            if (!_controller.HasTarget)
            {
                _isFlanking = false;
                return;
            }

            Vector3 self = _controller.transform.position;
            Vector3 targetPosition = _controller.Target.Object.transform.position;

            // 돌아가는 중에 대상이 공격 거리 안으로 들어오면 그 자리에서 때린다
            if (HorizontalDistance(targetPosition, self) <= _controller.Data.AttackRange)
            {
                IEnemyState attack = _controller.Behaviour.PickAttackState();
                if (attack != null)
                {
                    _controller.ChangeState(attack);
                    return;
                }
            }

            // 대상이 움직이면 지점도 따라간다. 벽 너머로 밀려났으면 돌기를 그만두고 다가간다
            if (!TryGetFlankPoint(targetPosition, _flankDirection, _flankDistance, out Vector3 point))
            {
                _isFlanking = false;
                return;
            }

            FlankPoint = point;
            EnemyMotor motor = _controller.Motor;
            motor.MoveTo(point, FlankStoppingDistance);
            _controller.Anim.SetMoveSpeed(motor.CurrentSpeed);

            // 지점에 닿았거나 갈 수 있는 끝까지 갔으면 이제 대상에게 다가간다
            if (HorizontalDistance(point, self) <= FlankArriveDistance || motor.IsAtDestination)
                _isFlanking = false;
        }

        public void Exit()
        {
            _isFlanking = false;
            _approach.Exit();
        }

        // 돌아갈 측면 지점을 정한다. 돌 필요가 없거나(가까움·이미 옆·뒤) 갈 수 있는 지점이 없으면 false
        private bool TryPickFlank()
        {
            EnemyData data = _controller.Data;
            Transform target = _controller.Target.Object.transform;
            Vector3 targetPosition = target.position;

            Vector3 forward = target.forward;
            forward.y = 0f;
            Vector3 toSelf = _controller.transform.position - targetPosition;
            toSelf.y = 0f;
            if (forward.sqrMagnitude < 0.0001f || toSelf.sqrMagnitude < 0.0001f)
                return false;

            // 이미 붙어 싸우는 거리면 돌지 않는다
            float minDistance = Mathf.Min(data.FlankDistanceRange.x, data.FlankDistanceRange.y);
            float maxDistance = Mathf.Max(data.FlankDistanceRange.x, data.FlankDistanceRange.y);
            if (toSelf.sqrMagnitude < minDistance * minDistance)
                return false;

            // 대상 정면 기준 내 위치 각도(-180~180). 이미 옆·뒤(최소 측면 각도 밖)에 있으면 돌지 않는다
            float minAngle = Mathf.Min(data.FlankAngleRange.x, data.FlankAngleRange.y);
            float maxAngle = Mathf.Max(data.FlankAngleRange.x, data.FlankAngleRange.y);
            float selfAngle = Vector3.SignedAngle(forward, toSelf, Vector3.up);
            if (Mathf.Abs(selfAngle) >= minAngle)
                return false;

            // 지금 있는 쪽 옆으로 돈다 (대상 앞을 가로지르지 않게). 그쪽이 벽이면 반대쪽
            float angle = Random.Range(minAngle, maxAngle);
            float distance = Random.Range(minDistance, maxDistance);
            float side = selfAngle >= 0f ? 1f : -1f;
            for (int i = 0; i < 2; i++)
            {
                Vector3 direction = Quaternion.AngleAxis(angle * side, Vector3.up) * forward.normalized;
                if (TryGetFlankPoint(targetPosition, direction, distance, out Vector3 point))
                {
                    _flankDirection = direction;
                    _flankDistance = distance;
                    FlankPoint = point;
                    return true;
                }

                side = -side;
            }

            return false;
        }

        // 대상에서 direction으로 distance 떨어진 지점. 걸을 수 있고 대상과 벽으로 갈리지 않았을 때만 true
        private static bool TryGetFlankPoint(Vector3 targetPosition, Vector3 direction, float distance, out Vector3 point)
        {
            point = targetPosition + direction * distance;
            if (!NavMesh.SamplePosition(point, out NavMeshHit hit, NavMeshSampleRadius, NavMesh.AllAreas))
                return false;

            point = hit.position;
            // 벽 너머 지점이면 돌아간 뒤 대상에게 다시 먼 길을 돌아와야 한다
            return !EnemyMotor.RaycastWall(targetPosition, point, NavMesh.AllAreas, out _);
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            Vector3 offset = a - b;
            offset.y = 0f;
            return offset.magnitude;
        }
    }
}
