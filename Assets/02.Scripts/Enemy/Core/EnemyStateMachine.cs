namespace BoneBreaker.Enemy
{
    public sealed class EnemyStateMachine
    {
        public IEnemyState Current { get; private set; }

        public void Change(IEnemyState next)
        {
            Current?.Exit();
            Current = next;
            Current?.Enter();
        }

        public void Tick(float deltaTime)
        {
            Current?.Tick(deltaTime);
        }

        /// <summary>풀 반환 때 현재 상태를 정리하고 비운다.</summary>
        public void Clear()
        {
            Current?.Exit();
            Current = null;
        }
    }
}
