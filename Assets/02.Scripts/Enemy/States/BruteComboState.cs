using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Brute 2단계 이후 기본 공격 2연타 (갑옷 단계 변화, 11/23): 내려찍기(첫 판정) → 잠깐 뒤 옆으로 휘두르기(둘째 판정) → 복귀 → Chase.
    /// 두 판정은 공격 하나씩(AttackId 따로)이라 같은 대상이 두 번 맞을 수 있다. 첫 휘두르기를 피하고 들어간 대상을 둘째가 노린다.
    /// 경직은 두 예비 동작 중에만 끊긴다 (AttackState와 같은 규칙). 둘째 예비 동작 동안에도 대상 쪽으로 돈다.
    /// 수치는 EnemyData (ComboGapSeconds·ComboSecondWindup).
    /// </summary>
    public sealed class BruteComboState : IEnemyState
    {
        private enum Phase { Windup1, Gap, Windup2, Recovery }

        private readonly EnemyController _controller;
        private readonly BruteBehaviour _behaviour;
        private readonly float _angle;
        private readonly LayerMask _targetMask;

        private Phase _phase;
        private float _elapsed;
        private float _recoveryNow;

        public BruteComboState(EnemyController controller, BruteBehaviour behaviour, float angle, LayerMask targetMask)
        {
            _controller = controller;
            _behaviour = behaviour;
            _angle = angle;
            _targetMask = targetMask;
        }

        public bool CanStagger => _phase == Phase.Windup1 || _phase == Phase.Windup2;
        public bool CanDisplace => true;

        private float Windup1 => Mathf.Max(0f, _controller.Data.AttackWindup);
        private float Gap => Mathf.Max(0f, _behaviour.ComboGapSeconds);
        private float Windup2 => Mathf.Max(0.01f, _behaviour.ComboSecondWindup);

        public void Enter()
        {
            _phase = Phase.Windup1;
            _elapsed = 0f;
            float attackSpeed = Mathf.Max(0.01f, _controller.Haste.AttackSpeedMultiplier * _behaviour.AttackSpeedMultiplier);
            _recoveryNow = Mathf.Max(0f, _controller.Data.AttackRecovery) / attackSpeed;
            _controller.Motor.Stop();
            // 첫 휘두르기의 뒷부분은 둘째로 넘어가며 섞여 끊긴다
            _controller.Anim.PlayAttack(Windup1, Gap + Windup2);
        }

        public void Tick(float deltaTime)
        {
            _elapsed += deltaTime;
            switch (_phase)
            {
                case Phase.Windup1:
                    FaceTarget();
                    if (_elapsed < Windup1)
                        return;

                    _elapsed -= Windup1;
                    _controller.Anim.PlayAttackFollowThrough();
                    Strike();
                    if (_controller.CurrentState != this)
                        return;

                    _phase = Phase.Gap;
                    goto case Phase.Gap;

                case Phase.Gap:
                    if (_elapsed < Gap)
                        return;

                    _elapsed -= Gap;
                    _phase = Phase.Windup2;
                    _controller.Anim.PlayAttack2(Windup2, _recoveryNow);
                    goto case Phase.Windup2;

                case Phase.Windup2:
                    FaceTarget();
                    if (_elapsed < Windup2)
                        return;

                    _elapsed -= Windup2;
                    _controller.Anim.PlayAttack2FollowThrough();
                    Strike();
                    if (_controller.CurrentState != this)
                        return;

                    _phase = Phase.Recovery;
                    goto case Phase.Recovery;

                case Phase.Recovery:
                    if (_elapsed < _recoveryNow)
                        return;

                    _controller.ChangeState(_controller.ChaseState);
                    return;
            }
        }

        public void Exit()
        {
        }

        private void FaceTarget()
        {
            if (_controller.HasTarget)
                _controller.Motor.FaceTowards(_controller.Target.Object.transform.position, _controller.Data.AimTurnSpeed);
        }

        private void Strike()
        {
            Transform self = _controller.transform;
            EnemyData data = _controller.Data;
            EnemyHitbox.HitCone(_controller.gameObject, self.position, self.forward, data.AttackRange, _angle,
                                data.AttackDamage, DamageKind.Basic, _targetMask);
        }
    }
}
