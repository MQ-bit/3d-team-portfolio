using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 대상에게 걸어가다가 공격 거리(EnemyData.AttackRange) 안에 들어오면 AttackState로 넘어간다.
    /// 대상이 없으면 제자리에서 기다린다. HJ07에서 슬롯이 없으면 SlotWaitState로 넘어간다.
    /// </summary>
    public sealed class ChaseState : IEnemyState
    {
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
                if (distance <= _controller.Data.AttackRange)
                {
                    // 방향은 AttackState의 예비 동작 동안 맞춘다. 어떤 공격 상태로 갈지는 종류별 Behaviour가 정한다
                    // null이면 상태 머신이 비어 멈춰 버리므로, 그때는 전환하지 않고 계속 쫓는다
                    IEnemyState attack = _controller.Behaviour.PickAttackState();
                    if (attack != null)
                    {
                        _controller.ChangeState(attack);
                        return;
                    }
                }

                _isHolding = false;
                motor.MoveTo(targetPosition);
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