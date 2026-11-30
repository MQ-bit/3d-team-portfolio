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
        private readonly TargetLead _lead = new TargetLead();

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
            _lead.Reset();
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
                {
                    _controller.Motor.FaceTowards(_controller.Target.Object.transform.position, data.AimTurnSpeed);
                    _lead.Sample(_controller.Target.Object.transform.position, deltaTime);
                }

                float windup = Mathf.Max(0f, data.AttackWindup);
                if (_elapsed < windup)
                    return;

                _elapsed -= windup;
                _phase = Phase.Recovery;
                _controller.Anim.PlayAttackFollowThrough();
                _wizard.FireBolt(AimDirection(data));
            }

            if (_elapsed >= _recoveryNow)
                _controller.ChangeState(_controller.ChaseState);
        }

        public void Exit()
        {
        }

        // 예측 조준 (11/26 송재현): 탄이 닿을 때 대상이 있을 자리 쪽으로 쏜다. 대상이 없으면 바라보는 쪽
        private Vector3 AimDirection(EnemyData data)
        {
            Vector3 forward = _controller.transform.forward;
            if (!_controller.HasTarget || data.ProjectileSpeed <= 0f)
                return forward;

            Vector3 self = _controller.transform.position;
            Vector3 now = _controller.Target.Object.transform.position;
            Vector3 gap = now - self;
            gap.y = 0f;
            Vector3 aim = _lead.Predict(now, gap.magnitude / data.ProjectileSpeed, data.AimLeadRatio);
            Vector3 direction = aim - self;
            direction.y = 0f;
            return direction.sqrMagnitude > 0.01f ? direction.normalized : forward;
        }
    }
}
