namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 등장 연출 동안 제자리에 서 있고 피해를 받지 않는다.
    /// 무적은 콜라이더를 끄지 않고 이 상태 자신을 0배 피해 수정자로 Health에 등록해서 만든다.
    /// </summary>
    public sealed class SpawnState : IEnemyState, IDamageModifier
    {
        private readonly EnemyController _controller;
        private readonly float _duration;
        private float _elapsed;

        public SpawnState(EnemyController controller, float duration)
        {
            _controller = controller;
            _duration = duration;
        }

        public bool CanStagger => false;
        public bool CanDisplace => false;

        public void Enter()
        {
            _elapsed = 0f;
            _controller.Motor.Stop();
            _controller.Health.AddModifier(this);
            _controller.Anim.PlaySpawn(_duration);
            SoundManager.Play(IsSpecial(_controller.Type) ? SoundId.Enemy_SpecialSpawn : SoundId.Enemy_Spawn,
                              _controller.transform.position);
        }

        // 특수 몬스터는 나온 걸 알아채도록 묵직한 등장음 (폭탄병은 잡몹 취급)
        private static bool IsSpecial(EnemyType type)
        {
            return type == EnemyType.Brute || type == EnemyType.Rogue || type == EnemyType.Wizard;
        }

        public void Tick(float deltaTime)
        {
            _elapsed += deltaTime;
            if (_elapsed >= _duration)
                _controller.ChangeState(_controller.ChaseState);
        }

        public void Exit()
        {
            // 풀 반환·사망으로 끊겨도 무적이 남지 않게 여기서 해제한다
            _controller.Health.RemoveModifier(this);
            _controller.Motor.Resume();
        }

        public float Modify(in DamageInfo info, float amount)
        {
            return 0f;
        }
    }
}
