namespace BoneBreaker.Enemy
{
    /// <summary>제자리 대기. HJ04에서 ChaseState가 생기면 SpawnState 다음 상태를 Chase로 바꾼다.</summary>
    public sealed class IdleState : IEnemyState
    {
        private readonly EnemyController _controller;

        public IdleState(EnemyController controller)
        {
            _controller = controller;
        }

        public bool CanStagger => true;
        public bool CanDisplace => true;

        public void Enter()
        {
            _controller.Motor.Stop();
        }

        public void Tick(float deltaTime)
        {
            // 등장 연출 잠금이 풀리면 Locomotion(대기 자세)으로 돌아간다
            _controller.Anim.SetMoveSpeed(_controller.Motor.CurrentSpeed);
        }

        public void Exit()
        {
            _controller.Motor.Resume();
        }
    }
}
