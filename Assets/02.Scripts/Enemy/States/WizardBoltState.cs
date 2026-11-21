using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 마법사 평타: 예비 동작(AttackWindup) 동안 대상 쪽으로 돌며 지팡이를 내민다 → 마법탄 발사 → 회복(AttackRecovery) → 기본 상태.
    /// 바닥 경고는 없다 (11/18 사용자 결정: 평타라 경고 없이, 대신 마법탄 자체를 크고 밝게 보이게 함).
    /// 예비 동작 중에만 경직으로 끊긴다(쏘기 전에 때리면 막을 수 있다).
    /// 가속 버프는 회복 시간만 줄인다 (마법사는 버프를 받지 않지만 규칙은 다른 공격과 같게).
    /// </summary>
    public sealed class WizardBoltState : IEnemyState
    {
        private enum Phase { Windup, Recovery }

        private readonly EnemyController _controller;
        private readonly WizardBehaviour _wizard;
        private Phase _phase;
        private float _elapsed;
        private float _recoveryNow;

        public WizardBoltState(EnemyController controller, WizardBehaviour wizard)
        {
            _controller = controller;
            _wizard = wizard;
        }

        public bool CanStagger => _phase == Phase.Windup;
        public bool CanDisplace => true;

        public void Enter()
        {
            EnemyData data = _controller.Data;
            _phase = Phase.Windup;
            _elapsed = 0f;
            _recoveryNow = Mathf.Max(0f, data.AttackRecovery) / Mathf.Max(0.01f, _controller.Haste.AttackSpeedMultiplier);
            _wizard.StartBoltCooldown();
            _controller.Motor.Stop();
            _controller.Anim.PlayAttack(Mathf.Max(0f, data.AttackWindup), _recoveryNow);
        }

        public void Tick(float deltaTime)
        {
            _elapsed += deltaTime;
            EnemyData data = _controller.Data;

            if (_phase == Phase.Windup)
            {
                if (_controller.HasTarget)
                    _controller.Motor.FaceTowards(_controller.Target.Object.transform.position, data.AimTurnSpeed);

                float windup = Mathf.Max(0f, data.AttackWindup);
                if (_elapsed < windup)
                    return;

                _elapsed -= windup;
                _phase = Phase.Recovery;
                _controller.Anim.PlayAttackFollowThrough();
                _wizard.FireBolt(_controller.transform.forward);
            }

            if (_elapsed >= _recoveryNow)
                _controller.ChangeState(_controller.ChaseState);
        }

        public void Exit()
        {
        }
    }
}
