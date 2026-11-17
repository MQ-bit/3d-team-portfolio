using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 경직: 제자리에 멈춰 피격 모션을 보인다. 시간이 끝나면 항상 Chase로 간다 (이전 상태로 돌아가지 않는다).
    /// 경직 중 다시 맞으면 남은 시간과 새 시간 중 긴 쪽으로 늘리고 피격 모션을 다시 재생한다.
    /// 들어가는 입구는 EnemyController.Stagger 하나다.
    /// </summary>
    public sealed class StaggerState : IEnemyState
    {
        // 이보다 긴 경직이면 공격 슬롯을 내놓는다 (짧은 경직은 자리를 지킨다). 값은 EnemyData
        private float LongStaggerSeconds => _controller.Data.LongStaggerSeconds;

        private readonly EnemyController _controller;
        private float _remaining;

        public StaggerState(EnemyController controller)
        {
            _controller = controller;
        }

        public bool CanStagger => true;
        public bool CanDisplace => true;

        /// <summary>들어가기 직전에 EnemyController가 부른다.</summary>
        public void Prepare(float seconds)
        {
            _remaining = seconds;
        }

        /// <summary>경직 중 다시 맞았을 때. 긴 쪽으로 늘리고 피격 모션을 다시 보인다.</summary>
        public void Extend(float seconds)
        {
            _remaining = Mathf.Max(_remaining, seconds);
            OnStaggered();
        }

        public void Enter()
        {
            _controller.Motor.Stop();
            OnStaggered();
        }

        public void Tick(float deltaTime)
        {
            _remaining -= deltaTime;
            if (_remaining <= 0f)
                _controller.ChangeState(_controller.ChaseState);
        }

        public void Exit()
        {
            _remaining = 0f;
        }

        private void OnStaggered()
        {
            _controller.Anim.PlayHit(_remaining);
            if (_remaining >= LongStaggerSeconds)
                _controller.ReleaseSlot();
        }
    }
}
