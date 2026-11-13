using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 사망 연출 뒤 풀 반환을 요청한다. BoneScatter가 있으면 뼈 조각으로 흩어지고, 없으면 사망 애니메이션을 재생한다.
    /// 디졸브 연출(DeathDissolveVfx)이 있으면 조각이 흩어진 뒤(dissolveDelay) 틀어, 흩어진 조각까지 검게 타들어 가며 사라진다.
    /// EnemyKilled는 여기서 올리지 않는다 (Health.Died 시점에 EnemyController가 한 번 올린다).
    /// </summary>
    public sealed class DeadState : IEnemyState
    {
        private readonly EnemyController _controller;
        private readonly float _duration;
        private readonly DeathDissolveVfx _dissolve;
        private readonly float _dissolveDelay;
        private bool _dissolveStarted;
        private float _elapsed;
        private bool _returned;

        public DeadState(EnemyController controller, float duration, DeathDissolveVfx dissolve, float dissolveDelay)
        {
            _controller = controller;
            _duration = duration;
            _dissolve = dissolve;
            _dissolveDelay = Mathf.Max(0f, dissolveDelay);
        }

        public bool CanStagger => false;
        public bool CanDisplace => false;

        public void Enter()
        {
            _elapsed = 0f;
            _returned = false;
            // 에이전트를 끈다: 켜 두면 연출 동안 회피 장애물로 남아 다른 적이 돌아간다. 스폰 Warp에서 다시 켠다
            _controller.Motor.Disable();
            // 시체가 공격 판정·밀치기에 걸리지 않게 한다. OnSpawned에서 다시 켠다
            _controller.SetCollidersEnabled(false);

            BoneScatter scatter = _controller.Scatter;
            if (scatter != null && scatter.enabled)
                scatter.Scatter(_controller.DeathPushDirection);
            else
                _controller.Anim.PlayDeath(_duration);

            // 디졸브는 조각이 흩어진 뒤 Tick에서 켠다
            _dissolveStarted = false;
        }

        public void Tick(float deltaTime)
        {
            if (_returned)
                return;

            _elapsed += deltaTime;
            StartDissolveWhenReady();
            BoneScatter scatter = _controller.Scatter;
            if (scatter != null)
                scatter.Tick(deltaTime, _duration);

            if (_elapsed < _duration)
                return;

            // 반환하면 이 상태의 Exit가 바로 불린다. 같은 프레임에 다시 요청하지 않게 먼저 표시한다
            _returned = true;
            _controller.ReturnToPool();
        }

        // 흩어진 뒤(_dissolveDelay) 디졸브를 켜고, 풀로 돌아가기(_duration) 0.1초 전에 다 타도록 남은 시간에 맞춘다.
        // 연출은 적이 꺼질 때 원래 재질을 돌려놓고 스스로 지워진다
        private void StartDissolveWhenReady()
        {
            if (_dissolveStarted || _dissolve == null || _elapsed < _dissolveDelay)
                return;

            _dissolveStarted = true;
            DeathDissolveVfx.Play(_dissolve, _controller.gameObject, Mathf.Max(0.05f, _duration - _elapsed - 0.1f));
        }

        public void Exit()
        {
        }
    }
}
