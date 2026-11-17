using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 공격 슬롯이 다 찼을 때(Minion) 대상 둘레 원(EnemyData.SlotWaitRadiusRange) 위를 천천히 서성이며 기다린다 (HJ07).
    /// EnemyData.SlotRetryInterval마다 슬롯을 다시 요청하고, 받으면 Chase로 돌아가 슬롯 자리로 간다.
    /// 대상이 바뀌거나 멀리 가면 Chase로 돌아간다.
    /// </summary>
    public sealed class SlotWaitState : IEnemyState
    {
        // 대기 원 반지름·재요청 간격·걷는 속도 배율·떠나는 거리는 EnemyData에서 읽는다
        private float WaitRadiusMin => _controller.Data.SlotWaitRadiusRange.x;
        private float WaitRadiusMax => _controller.Data.SlotWaitRadiusRange.y;
        private float RetryInterval => _controller.Data.SlotRetryInterval;
        private float WalkSpeedMultiplier => _controller.Data.SlotWaitSpeedMultiplier;
        // 대기 지점에 서야 하므로 정지 거리를 작게 준다
        private const float WaitPointStoppingDistance = 0.2f;
        // 대상이 이만큼 멀어지면 기다리지 않고 다시 쫓는다
        private float LeaveDistance => WaitRadiusMax + _controller.Data.SlotWaitLeaveMargin;
        // 대기 지점은 지금 서 있는 쪽 ±60° 안에서 고른다 (대상을 가로질러 반대편으로 가지 않게)
        private const float SideSpreadDegrees = 60f;
        private const float RepickSecondsMin = 1.5f;
        private const float RepickSecondsMax = 3f;
        private const float TurnSpeed = 360f;
        // 대기 지점이 바닥 밖(벽·모서리)이면 다른 각도를 몇 번 더 고른다. 안 그러면 가장자리로 당겨져 한 덩어리로 뭉친다
        private const int PickAttempts = 4;
        private const float NavMeshCheckRadius = 0.3f;

        private readonly EnemyController _controller;
        private GameObject _target;
        private Vector3 _offset;
        private float _retryTimer;
        private float _repickTimer;

        public SlotWaitState(EnemyController controller)
        {
            _controller = controller;
        }

        public bool CanStagger => true;
        public bool CanDisplace => true;

        public void Enter()
        {
            _target = _controller.HasTarget ? _controller.Target.Object : null;
            // 첫 재시도는 0.5~1초 뒤로 흩뜨린다. 여러 마리가 같은 프레임에 몰리지 않고,
            // 막혀서 슬롯을 내놓고 온 적이 바로 같은 슬롯을 되찾지 않게 이미 기다리던 적에게 먼저 기회를 준다
            _retryTimer = Random.Range(RetryInterval, RetryInterval * 2f);
            _controller.Motor.StateSpeedMultiplier = WalkSpeedMultiplier;
            _controller.Motor.Resume();
            if (_target != null)
                PickWaitOffset();
        }

        public void Tick(float deltaTime)
        {
            if (!_controller.HasTarget || _controller.Target.Object != _target)
            {
                _controller.ChangeState(_controller.ChaseState);
                return;
            }

            _retryTimer -= deltaTime;
            if (_retryTimer <= 0f)
            {
                _retryTimer = RetryInterval;
                if (_controller.TryAcquireSlot())
                {
                    _controller.ChangeState(_controller.ChaseState);
                    return;
                }
            }

            Vector3 targetPosition = _target.transform.position;
            Vector3 toTarget = targetPosition - _controller.transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > LeaveDistance * LeaveDistance)
            {
                _controller.ChangeState(_controller.ChaseState);
                return;
            }

            EnemyMotor motor = _controller.Motor;
            motor.MoveTo(targetPosition + _offset, WaitPointStoppingDistance);
            if (motor.IsAtDestination)
            {
                // 서 있는 동안 대상을 바라보고, 가끔 자리를 옮겨 살아 있는 느낌을 준다
                motor.FaceTowards(targetPosition, TurnSpeed);
                _repickTimer -= deltaTime;
                if (_repickTimer <= 0f)
                    PickWaitOffset();
            }

            _controller.Anim.SetMoveSpeed(motor.CurrentSpeed);
        }

        public void Exit()
        {
            _controller.Motor.StateSpeedMultiplier = 1f;
            _controller.Motor.Stop();
            _target = null;
        }

        // 대상 기준 상대 위치로 저장해 대상이 움직이면 같이 따라간다
        private void PickWaitOffset()
        {
            Vector3 fromTarget = _controller.transform.position - _target.transform.position;
            fromTarget.y = 0f;
            float baseAngle = fromTarget.sqrMagnitude > 0.0001f
                ? Mathf.Atan2(fromTarget.z, fromTarget.x) * Mathf.Rad2Deg
                : Random.Range(0f, 360f);
            Vector3 center = _target.transform.position;
            for (int attempt = 0; attempt < PickAttempts; attempt++)
            {
                // 처음엔 지금 서 있는 쪽에서, 그래도 바닥 밖이면 원 전체에서 고른다
                float spread = attempt < PickAttempts / 2 ? SideSpreadDegrees : 180f;
                float angle = (baseAngle + Random.Range(-spread, spread)) * Mathf.Deg2Rad;
                float radius = Random.Range(WaitRadiusMin, WaitRadiusMax);
                _offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                if (NavMesh.SamplePosition(center + _offset, out _, NavMeshCheckRadius, NavMesh.AllAreas))
                    break;
            }

            _repickTimer = Random.Range(RepickSecondsMin, RepickSecondsMax);
        }
    }
}
