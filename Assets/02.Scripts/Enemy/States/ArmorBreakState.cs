using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Brute 갑옷이 깨지는 순간 (갑옷 단계 변화, 11/23). 비틀거리다가(피격 모션) 포효하며 다음 단계로 넘어간다. 그동안 멈춰 있고
    /// 경직·밀림으로 끊기지 않는다 (플레이어에게는 반격 타이밍). 끝나면 Chase.
    /// 시간은 BruteBehaviour.ArmorBreakSeconds (TODO(SO)).
    /// </summary>
    public sealed class ArmorBreakState : IEnemyState
    {
        // 비틀거림(피격 모션)이 차지하는 앞부분 비율. 나머지는 포효. 연출 파라미터
        private const float StaggerPortion = 0.45f;

        private readonly EnemyController _controller;
        private readonly BruteBehaviour _behaviour;
        private float _elapsed;
        private bool _roared;

        public ArmorBreakState(EnemyController controller, BruteBehaviour behaviour)
        {
            _controller = controller;
            _behaviour = behaviour;
        }

        public bool CanStagger => false;
        public bool CanDisplace => false;

        public void Enter()
        {
            _elapsed = 0f;
            _roared = false;
            _controller.Motor.Stop();
            _controller.Anim.PlayHit(Duration * StaggerPortion);
        }

        public void Tick(float deltaTime)
        {
            _elapsed += deltaTime;
            float duration = Duration;
            if (!_roared && _elapsed >= duration * StaggerPortion)
            {
                _roared = true;
                _controller.Anim.PlayChargeRoar(duration * (1f - StaggerPortion));
            }

            if (_elapsed >= duration)
                _controller.ChangeState(_controller.ChaseState);
        }

        public void Exit()
        {
            _controller.Anim.SetMoveSpeed(0f);
        }

        private float Duration => Mathf.Max(0.1f, _behaviour.ArmorBreakSeconds);
    }
}
