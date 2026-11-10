using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 대상에게 걸어간다. 공격 거리(EnemyData.AttackRange) 안에 들어오면 멈춰서 대상을 바라본다.
    /// 거리 경계에서 멈춤·걷기를 반복하지 않도록, 다시 쫓는 거리는 공격 거리보다 조금 멀게 둔다.
    /// HJ06에서 멈춘 자리 대신 AttackState로 넘어가고, HJ07에서 슬롯이 없으면 SlotWaitState로 넘어간다.
    /// </summary>
    public sealed class ChaseState : IEnemyState
    {
        private const float ResumeMargin = 0.5f;
        private const float TurnSpeed = 540f;

        private readonly EnemyController _controller;
        private bool _isHolding;

        public ChaseState(EnemyController controller)
        {
            _controller = controller;
        }

        public bool CanStagger => true;
        public bool CanDisplace => true;

        public void Enter()
        {
            _isHolding = false;
            _controller.Motor.StateSpeedMultiplier = 1f;
            _controller.Motor.Resume();
        }

        public void Tick(float deltaTime)
        {
            // 종류별 특수 상태(돌진·덮치기) 조건이 맞으면 넘어간다. Minion은 항상 null
            IEnemyState special = _controller.Behaviour.PickSpecialState();
            if (special != null)
            {
                _controller.ChangeState(special);
                return;
            }

            EnemyMotor motor = _controller.Motor;
            if (!_controller.HasTarget)
            {
                // 노릴 대상이 없으면(플레이어 사망·등록 전) 제자리에서 기다린다
                Hold(motor);
            }
            else
            {
                Vector3 targetPosition = _controller.Target.Object.transform.position;
                float distance = HorizontalDistance(targetPosition, _controller.transform.position);
                float range = _controller.Data.AttackRange;

                if (distance <= range || (_isHolding && distance <= range + ResumeMargin))
                {
                    // TODO(HJ06): 여기서 AttackState로 넘어간다
                    Hold(motor);
                    motor.FaceTowards(targetPosition, TurnSpeed);
                }
                else
                {
                    _isHolding = false;
                    motor.MoveTo(targetPosition);
                }
            }

            _controller.Anim.SetMoveSpeed(motor.CurrentSpeed);
        }

        public void Exit()
        {
            // 다음 상태가 이동을 직접 정한다. 남은 경로로 미끄러지지 않게 세운다
            _controller.Motor.Stop();
        }

        private void Hold(EnemyMotor motor)
        {
            if (_isHolding)
                return;

            _isHolding = true;
            motor.Stop();
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            Vector3 offset = a - b;
            offset.y = 0f;
            return offset.magnitude;
        }
    }
}