using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Brute가 돌진 중 벽(NavMesh 가장자리)에 부딪혀 기절한다 (EnemyData.WallStunSeconds).
    /// 상태 이상 면역 대상(광폭화 광전사 등)에 부딪혀도 벽처럼 여기로 온다: 그때는 뒤로 튕겨 나며 기절한다(PrepareRecoil).
    /// 경직·밀림으로 끊기지 않는다. 끝나면 Chase.
    /// </summary>
    public sealed class WallStunState : IEnemyState
    {
        private readonly EnemyController _controller;
        private readonly float _duration;
        private float _elapsed;
        // 다음 Enter에서 한 번 쓸 반동 (Enter의 Stop이 이동을 지우므로 들어간 뒤에 건다)
        private Vector3 _recoilDirection;
        private float _recoilDistance;
        private float _recoilSeconds;

        public WallStunState(EnemyController controller)
        {
            _controller = controller;
            _duration = Mathf.Max(0f, controller.Data.WallStunSeconds);
        }

        public bool CanStagger => false;
        public bool CanDisplace => false;

        public void Enter()
        {
            _elapsed = 0f;
            _controller.Motor.Stop();
            // 전용 클립이 없어 피격 모션을 기절 시간 동안 잠가 둔다
            _controller.Anim.PlayHit(_duration);

            if (_recoilDistance > 0f)
                _controller.Motor.Displace(_recoilDirection, _recoilDistance, _recoilSeconds);
            _recoilDistance = 0f;
        }

        /// <summary>다음 기절을 반동과 함께 시작한다. ChangeState 직전에 부른다. NavMesh 끝에서는 그 앞에서 멈춘다.</summary>
        public void PrepareRecoil(Vector3 direction, float distance, float seconds)
        {
            direction.y = 0f;
            _recoilDirection = direction;
            _recoilDistance = direction.sqrMagnitude > 0.0001f ? Mathf.Max(0f, distance) : 0f;
            _recoilSeconds = Mathf.Max(0.01f, seconds);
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
