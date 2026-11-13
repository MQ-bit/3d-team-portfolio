namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 넘어짐: 쓰러지기 → 누워 있기 → 일어나기를 보인 뒤 Chase로 간다. 모션과 시간은 EnemyAnimator.PlayKnockdown이 정한다.
    /// 누워 있는 동안 맞아도 경직·끌림을 받지 않는다 (피해는 받고, 죽으면 그 자리에서 사망).
    /// 들어가는 입구는 EnemyController.Knockdown 하나다.
    /// </summary>
    public sealed class KnockdownState : IEnemyState
    {
        private readonly EnemyController _controller;
        private float _lieSeconds;
        private float _remaining;

        public KnockdownState(EnemyController controller)
        {
            _controller = controller;
        }

        public bool CanStagger => false;
        public bool CanDisplace => false;

        /// <summary>들어가기 직전에 EnemyController가 부른다.</summary>
        public void Prepare(float lieSeconds)
        {
            _lieSeconds = lieSeconds;
        }

        public void Enter()
        {
            _controller.Motor.Stop();
            _remaining = _controller.Anim.PlayKnockdown(_lieSeconds);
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
    }
}
