using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 기본 공격 한 번: 예비 동작(대상 쪽으로 회전) → 판정 정확히 한 번 → 판정 유지 → 복귀 → Chase.
    /// 타이밍은 타이머가 정하고 애니메이션은 총 시간에 맞춰 속도만 바꾼다 (애니메이션 이벤트 안 씀).
    /// 경직은 예비 동작 중에만 끊긴다. 판정이 나간 뒤에는 끝까지 간다.
    /// 가속 버프(마법사)를 받으면 판정 뒤·회복 시간만 줄어든다 (예비 동작은 그대로라 피할 시간은 같다).
    /// </summary>
    public sealed class AttackState : IEnemyState
    {
        // 예비 동작 중 대상 쪽으로 도는 속도(도/초). 값은 EnemyData
        private float TurnSpeed => _controller.Data.AimTurnSpeed;

        private enum Phase { Windup, Active, Recovery }

        private readonly EnemyController _controller;
        private readonly float _windup;
        private readonly float _active;
        private readonly float _recovery;
        private readonly float _angle;
        private readonly LayerMask _targetMask;

        private Phase _phase;
        private float _elapsed;
        // 이번 공격의 판정 뒤·회복 시간 (가속 버프면 줄어든다. 예비 동작은 그대로 → 피할 시간은 같다)
        private float _activeNow;
        private float _recoveryNow;

        public AttackState(EnemyController controller, float angle, LayerMask targetMask)
        {
            _controller = controller;
            _angle = angle;
            _targetMask = targetMask;

            EnemyData data = controller.Data;
            _windup = Mathf.Max(0f, data.AttackWindup);
            _recovery = Mathf.Max(0f, data.AttackRecovery);
            // EnemyData에 판정 시간이 없어 간격에서 계산한다 (Minion 1.0 − 0.4 − 0.5 = 0.1)
            _active = data.AttackInterval - _windup - _recovery;
            if (_active < 0f)
            {
                Debug.LogWarning($"[AttackState] {data.name}: AttackInterval({data.AttackInterval})이 Windup({_windup}) + Recovery({_recovery})보다 짧아 판정 시간을 0으로 둡니다.", data);
                _active = 0f;
            }
        }

        public bool CanStagger => _phase == Phase.Windup;
        public bool CanDisplace => true;

        public void Enter()
        {
            _phase = Phase.Windup;
            _elapsed = 0f;
            float attackSpeed = Mathf.Max(0.01f, _controller.Haste.AttackSpeedMultiplier * _controller.Behaviour.AttackSpeedMultiplier);
            _activeNow = _active / attackSpeed;
            _recoveryNow = _recovery / attackSpeed;
            _controller.Motor.Stop();
            // 클립의 타격 지점이 판정 순간(Windup 끝)과 겹치도록 앞뒤를 따로 맞춘다
            _controller.Anim.PlayAttack(_windup, _activeNow + _recoveryNow);
            _controller.Behaviour.OnAttackWindup();
        }

        public void Tick(float deltaTime)
        {
            _elapsed += deltaTime;

            switch (_phase)
            {
                case Phase.Windup:
                    // 예비 동작 동안만 대상을 따라 돈다. 판정 순간 방향이 고정돼 플레이어가 옆으로 피할 수 있다
                    if (_controller.HasTarget)
                        _controller.Motor.FaceTowards(_controller.Target.Object.transform.position, TurnSpeed);

                    if (_elapsed < _windup)
                        return;

                    _elapsed -= _windup;
                    _phase = Phase.Active;
                    Strike();
                    // 판정이 일으킨 이벤트 연쇄(대상 사망 등)로 이 적이 반환·경직됐다면 더 진행하지 않는다
                    if (_controller.CurrentState != this)
                        return;

                    goto case Phase.Active;

                case Phase.Active:
                    if (_elapsed < _activeNow)
                        return;

                    _elapsed -= _activeNow;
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
            // 끝나든 경직·넘어짐·사망·반환으로 끊기든 여기서 공격 토큰을 돌려준다 (11/25)
            _controller.ReturnAttackToken();
        }

        private void Strike()
        {
            // 판정이 대상을 죽이는 등 연쇄가 일어나기 전에 남은 모션 속도부터 바꾼다
            _controller.Anim.PlayAttackFollowThrough();

            Transform self = _controller.transform;
            EnemyData data = _controller.Data;
            float damage = data.AttackDamage * Mathf.Max(0f, _controller.Behaviour.AttackDamageMultiplier);
            int hitCount = EnemyHitbox.HitCone(_controller.gameObject, self.position, self.forward, data.AttackRange, _angle,
                                               damage, DamageKind.Basic, _targetMask);
            _controller.Behaviour.OnAttackStruck(hitCount);
        }
    }
}