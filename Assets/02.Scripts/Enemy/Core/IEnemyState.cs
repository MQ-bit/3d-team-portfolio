namespace BoneBreaker.Enemy
{
    /// <summary>적 AI 상태 하나. 인스턴스는 EnemyController가 Awake에서 한 번만 만들고 재사용한다.</summary>
    public interface IEnemyState
    {
        /// <summary>지금 경직에 끊길 수 있는지 (단계마다 바뀔 수 있다).</summary>
        bool CanStagger { get; }
        /// <summary>끌어당김·밀어내기를 받는지.</summary>
        bool CanDisplace { get; }
        void Enter();
        void Tick(float deltaTime);
        /// <summary>중간에 끊겨도 여기서 정리가 끝나야 한다 (수정자 해제, 에이전트 재개 등).</summary>
        void Exit();
    }
}
