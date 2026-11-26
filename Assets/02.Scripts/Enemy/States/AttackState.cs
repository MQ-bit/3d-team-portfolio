using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 기본 공격 한 번: 예비 동작(대상 쪽으로 회전) → 판정 정확히 한 번 → 판정 유지 → 복귀 → Chase.
    /// 타이밍은 타이머가 정하고 애니메이션은 총 시간에 맞춰 속도만 바꾼다 (애니메이션 이벤트 안 씀).
    /// 경직은 예비 동작 중에만 끊긴다. 판정이 나간 뒤에는 끝까지 간다.
    /// 가속 버프(마법사)를 받으면 판정 뒤·회복 시간만 줄어든다 (예비 동작은 그대로라 피할 시간은 같다).
    /// 달려들기 (11/26, EnemyData.AttackWindupChaseSpeed·AttackLungeDistance, 0이면 예전대로 제자리):
    /// 예비 동작 중에도 대상 쪽으로 따라붙고, 판정 순간 바라보는 방향으로 짧게 달려들어 그 자리에서 판정한다.
    /// 걷기만 해서 범위 밖으로 빠지던 플레이어를 놓치지 않게 한 것이다. 예비 동작 시간은 그대로라 옆으로 피하거나 회피하면 피할 수 있다.
    /// 대상에게 이미 붙어 있으면(공격 거리의 LungeStopRatio 안) 더 다가가지 않는다 (밀어붙이지 않게).
    /// </summary>
    public sealed class AttackState : IEnemyState
    {
        // 예비 동작 중 대상 쪽으로 도는 속도(도/초). 값은 EnemyData
        private float TurnSpeed => _controller.Data.AimTurnSpeed;

        private enum Phase { Windup, Active, Recovery }

        // 대상에게 공격 거리의 이 비율까지만 다가간다 (판정 여유값. 몸을 밀어붙이지 않게)
        private const float LungeStopRatio = 0.85f;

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
                    {
                        _controller.Motor.FaceTowards(_controller.Target.Object.transform.position, TurnSpeed);
                        FollowDuringWindup(deltaTime);
                    }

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
            Vector3 origin = self.position + Lunge(self.forward, data);
            int hitCount = EnemyHitbox.HitCone(_controller.gameObject, origin, self.forward, data.AttackRange, _angle,
                                               damage, DamageKind.Basic, _targetMask);
            _controller.Behaviour.OnAttackStruck(hitCount);
        }

        // 예비 동작 중 대상 쪽으로 걸어 붙는다 (경로 없이 곧장, 벽·NavMesh 끝에서 멈춤)
        private void FollowDuringWindup(float deltaTime)
        {
            EnemyData data = _controller.Data;
            if (data.AttackWindupChaseSpeed <= 0f || _controller.Motor.IsDisplaced)
                return;

            Vector3 toTarget = _controller.Target.Object.transform.position - _controller.transform.position;
            toTarget.y = 0f;
            float room = toTarget.magnitude - data.AttackRange * LungeStopRatio;
            if (room <= 0f)
                return;

            float step = Mathf.Min(room, _controller.Motor.MaxSpeedNow * data.AttackWindupChaseSpeed * deltaTime);
            _controller.Motor.DashStep(toTarget, step, out _);
        }

        // 판정 순간 바라보는 쪽으로 달려든다. 판정 자리가 될 이동량을 돌려주고, 몸은 판정 시간 동안 그만큼 미끄러진다
        private Vector3 Lunge(Vector3 forward, EnemyData data)
        {
            forward.y = 0f;
            if (data.AttackLungeDistance <= 0f || !_controller.HasTarget || forward.sqrMagnitude < 0.0001f)
                return Vector3.zero;

            forward.Normalize();
            Vector3 toTarget = _controller.Target.Object.transform.position - _controller.transform.position;
            toTarget.y = 0f;
            // 바라보는 방향으로 잰 대상까지 거리에서 붙을 거리만큼 뺀 만큼만 (뒤나 옆에 있으면 달려들지 않는다)
            float ahead = Vector3.Dot(toTarget, forward) - data.AttackRange * LungeStopRatio;
            float distance = Mathf.Clamp(ahead, 0f, data.AttackLungeDistance);
            if (distance <= 0f)
                return Vector3.zero;

            Vector3 from = _controller.transform.position;
            Vector3 to = from + forward * distance;
            if (EnemyMotor.RaycastWall(from, to, UnityEngine.AI.NavMesh.AllAreas, out UnityEngine.AI.NavMeshHit hit))
                to = hit.position;

            Vector3 offset = to - from;
            offset.y = 0f;
            _controller.Motor.Displace(forward, offset.magnitude, Mathf.Max(LungeMinSeconds, _activeNow));
            return offset;
        }

        // 달려드는 동작이 너무 순간이동처럼 보이지 않게 하는 최소 시간 (연출 값)
        private const float LungeMinSeconds = 0.12f;
    }
}