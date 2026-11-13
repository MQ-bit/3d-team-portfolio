namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Brute가 돌진 중 벽(NavMesh 가장자리)에 부딪혀 기절한다 (EnemyData.WallStunSeconds).
    /// 경직·밀림으로 끊기지 않는다. 끝나면 Chase.
    /// </summary>
    public sealed class WallStunState : IEnemyState
    {
        private readonly EnemyController _controller;
        private readonly float _duration;
        private float _elapsed;

        public WallStunState(EnemyController controller)
        {
            _controller = controller;
            _duration = UnityEngine.Mathf.Max(0f, controller.Data.WallStunSeconds);
        }

        public bool CanStagger => false;
        public bool CanDisplace => false;

        public void Enter()
        {
            _elapsed = 0f;
            _controller.Motor.Stop();
            // 전용 클립이 없어 피격 모션을 기절 시간 동안 잠가 둔다
            _controller.Anim.PlayHit(_duration);
        }

        public void Tick(float deltaTime)
        {
            _elapsed += deltaTime;
            if (_elapsed >= _duration)
                _controller.ChangeState(_controller.ChaseState);
        }

        public void Exit()
        {
        }
    }
}
