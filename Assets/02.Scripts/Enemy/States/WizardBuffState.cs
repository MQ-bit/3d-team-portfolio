namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 마법사 버프 시전: 멈춰 지팡이를 들고(SpecialWarning초) →
    /// 시간이 다 되면 반경(SpecialRange) 안의 다른 적에게 가속 버프 → 지팡이를 내리고 기본 상태로.
    /// 바닥 범위 원은 그리지 않는다 (11/18 사용자 결정: 주황 원이 위험 지역으로 읽혀서). 오라·마법책으로 시전 중임을 보인다.
    /// 시전하는 동안 마법사 몸에 오라(MageAuraVfx)가 일렁인다. 시전 중 맞으면 경직으로 끊기고 버프는 나가지 않는다. 끝나든 끊기든 나갈 때 대기시간(SpecialCooldown)이 돈다.
    /// </summary>
    public sealed class WizardBuffState : IEnemyState
    {
        private readonly EnemyController _controller;
        private readonly WizardBehaviour _wizard;
        private float _elapsed;
        private float _castSeconds;
        private float _totalSeconds;
        private bool _released;

        public WizardBuffState(EnemyController controller, WizardBehaviour wizard)
        {
            _controller = controller;
            _wizard = wizard;
        }

        // 시전 중에도 끊긴다 (기획: 맞으면 끊김). 다 건 뒤 지팡이를 내리는 동안도 끊겨도 상관없다
        public bool CanStagger => true;
        public bool CanDisplace => true;

        public void Enter()
        {
            _elapsed = 0f;
            _released = false;
            _castSeconds = UnityEngine.Mathf.Max(0f, _controller.Data.SpecialWarning);
            _controller.Motor.Stop();
            _totalSeconds = _controller.Anim.PlayCast(_castSeconds);
            if (_wizard.CastAura != null)
                _wizard.CastAura.Show();
            if (_wizard.CastBook != null)
                _wizard.CastBook.Show();
            _wizard.SetCastVfx(true, 0f);
        }

        public void Tick(float deltaTime)
        {
            _elapsed += deltaTime;
            if (!_released)
            {
                if (_elapsed < _castSeconds)
                {
                    _wizard.SetCastVfx(true, _castSeconds > 0f ? _elapsed / _castSeconds : 1f);
                    return;
                }

                _wizard.SetCastVfx(false, 1f);

                _released = true;
                if (_wizard.CastAura != null)
                    _wizard.CastAura.Hide(false);
                if (_wizard.CastBook != null)
                    _wizard.CastBook.Hide(false);
                _wizard.CastHaste();
            }

            if (_elapsed >= _totalSeconds)
                _controller.ChangeState(_controller.ChaseState);
        }

        public void Exit()
        {
            _wizard.SetCastVfx(false, 0f);
            // 다 걸기 전에 끊기면 오라를 빨리 거둔다
            if (!_released && _wizard.CastAura != null)
                _wizard.CastAura.Hide(true);
            if (!_released && _wizard.CastBook != null)
                _wizard.CastBook.Hide(true);
            _wizard.StartBuffCooldown();
        }
    }
}
