using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 마법사 기본 상태(추격 대신): 대상과 RangedKeepDistance 거리를 두고 아군 무리 뒤쪽에 선다.
    /// 설 자리 = 대상에서 아군 무리 가운데 쪽으로 (최소+최대)/2 거리. 무리가 없거나 대상과 겹쳐 있으면 지금 방향 그대로 거리만 맞춘다.
    /// 최소 거리보다 가까우면 그 자리로 물러난다. 사거리(AttackRange) 안이고 벽이 없고 간격이 지났으면 마법탄을 쏜다.
    /// 물러나는 중에는 쏘지 않지만, 막혀서 못 물러나면 그 자리에서 쏜다. 버프 조건이 맞으면 버프를 먼저 건다.
    /// 대상이 벽·기둥에 가려 있으면 설 자리 대신 대상 쪽으로 걸어가 보이는 곳까지 다가간다(가만히 서 있지 않게).
    /// 단, 보이는 설 자리로 가는 길에 잠깐 가린 것이면 설 자리로 계속 가고, 최소 거리 안인데도 안 보이면 더 붙지 않고 기다린다.
    /// 설 자리도 대상이 보이는 곳만 고르고, 보이지 않으면 지금 자리(보이는 곳)에 머문다.
    /// </summary>
    public sealed class WizardKeepRangeState : IEnemyState
    {
        // 무리 가운데가 대상에서 이보다 가까우면(대상을 둘러쌈) 방향으로 쓰지 않는다
        private const float MinAllyOffset = 1f;
        // 설 자리가 NavMesh 밖이면 이 반경 안에서 가장 가까운 NavMesh 점을 쓴다
        private const float NavMeshSnapRadius = 2f;
        // 설 자리 방향이 막혔을 때 돌려 볼 각도(도). 원래 방향에 가까운 것부터 (AI 튜닝 값)
        private static readonly float[] SpotSearchAngles = { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 135f, -135f, 180f };

        private readonly EnemyController _controller;
        private readonly WizardBehaviour _wizard;
        private Vector3 _spot;
        private bool _hasSpot;
        private float _nextReposition;
        private float _stuckTime;
        private bool _isHolding;

        public WizardKeepRangeState(EnemyController controller, WizardBehaviour wizard)
        {
            _controller = controller;
            _wizard = wizard;
        }

        public bool CanStagger => true;
        public bool CanDisplace => true;

        /// <summary>설 자리를 정했는지. 디버그 표시용.</summary>
        public bool HasSpot => _hasSpot;
        /// <summary>거리를 두고 설 자리. HasSpot일 때만 쓴다.</summary>
        public Vector3 Spot => _spot;

        public void Enter()
        {
            _hasSpot = false;
            _nextReposition = 0f;
            _stuckTime = 0f;
            _isHolding = false;
            _controller.Motor.StateSpeedMultiplier = 1f;
            _controller.Motor.Resume();
        }

        public void Tick(float deltaTime)
        {
            EnemyMotor motor = _controller.Motor;
            if (motor.IsDisplaced)
            {
                _controller.Anim.SetMoveSpeed(0f);
                return;
            }

            IEnemyState special = _controller.Behaviour.PickSpecialState();
            if (special != null)
            {
                _controller.ChangeState(special);
                return;
            }

            if (!_controller.HasTarget)
            {
                Hold(motor);
                _controller.Anim.SetMoveSpeed(motor.CurrentSpeed);
                return;
            }

            EnemyData data = _controller.Data;
            Vector3 self = _controller.transform.position;
            Vector3 target = _controller.Target.Object.transform.position;
            float distance = HorizontalDistance(self, target);

            // 벽에 가려 있으면 보일 때까지 대상 쪽으로 간다. 길찾기가 벽을 돌아가므로 곧 시야가 열린다
            if (!_wizard.HasLineOfSight(target))
            {
                _stuckTime = 0f;
                if (_hasSpot && HorizontalDistance(self, _spot) > data.RangedArriveDistance && _wizard.HasLineOfSight(_spot, target))
                {
                    // 대상이 보이는 설 자리로 가는 길에 잠깐 가린 것이다. 다가가지 않고 설 자리로 계속 간다 (왔다 갔다 하지 않게)
                    _isHolding = false;
                    motor.MoveTo(_spot, data.RangedArriveDistance * 0.5f);
                }
                else if (distance <= data.RangedKeepDistance.x)
                {
                    // 최소 거리 안까지 왔는데도 안 보인다 (턱 위·닿을 수 없는 단상 등). 더 붙지 않고 그 자리에서 기다린다
                    _hasSpot = false;
                    Hold(motor);
                    motor.FaceTowards(target, data.AimTurnSpeed);
                }
                else
                {
                    _hasSpot = false;
                    _isHolding = false;
                    motor.MoveTo(target);
                }

                _controller.Anim.SetMoveSpeed(motor.CurrentSpeed);
                return;
            }

            if (!_hasSpot || Time.time >= _nextReposition)
            {
                _spot = PickSpot(self, target);
                _hasSpot = true;
                _nextReposition = Time.time + data.RangedRepositionInterval;
            }

            bool tooClose = distance < data.RangedKeepDistance.x;
            _stuckTime = tooClose && motor.CurrentSpeed < data.RangedStuckSpeed ? _stuckTime + deltaTime : 0f;
            bool canShoot = distance <= data.AttackRange && (!tooClose || _stuckTime >= data.RangedStuckSeconds);
            if (canShoot)
            {
                IEnemyState attack = _controller.Behaviour.PickAttackState();
                if (attack != null)
                {
                    _controller.ChangeState(attack);
                    return;
                }
            }

            float arrive = data.RangedArriveDistance;
            if (HorizontalDistance(self, _spot) > arrive)
            {
                _isHolding = false;
                motor.MoveTo(_spot, arrive * 0.5f);
            }
            else
            {
                Hold(motor);
                motor.FaceTowards(target, data.AimTurnSpeed);
            }

            _controller.Anim.SetMoveSpeed(motor.CurrentSpeed);
        }

        public void Exit()
        {
            _controller.Motor.Stop();
        }

        // 대상에서 아군 무리 쪽(없으면 지금 내 쪽)으로 선호 거리만큼 나간 자리.
        // 그 방향이 벽·기둥에 막혀 최소 거리도 못 나가거나 대상이 안 보이면 SpotSearchAngles 순서로 방향을 돌려 가며 찾는다.
        // 다 안 되면 지금 자리
        private Vector3 PickSpot(Vector3 self, Vector3 target)
        {
            Vector2 keep = _controller.Data.RangedKeepDistance;
            float preferred = (keep.x + keep.y) * 0.5f;

            Vector3 away = self - target;
            if (_wizard.TryGetAllyCenter(target, out Vector3 allies))
            {
                Vector3 toAllies = allies - target;
                toAllies.y = 0f;
                if (toAllies.sqrMagnitude >= MinAllyOffset * MinAllyOffset)
                    away = toAllies;
            }

            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f)
                away = -_controller.transform.forward;
            away.Normalize();

            // 벽에 붙은 대상은 발밑이 NavMesh 밖이라 거기서 그은 직선은 바로 걸린다. 가장 가까운 NavMesh 점을 기준으로 삼는다
            Vector3 origin = NavMesh.SamplePosition(target, out NavMeshHit onMesh, NavMeshSnapRadius, NavMesh.AllAreas)
                ? onMesh.position
                : target;

            foreach (float angle in SpotSearchAngles)
            {
                if (TrySpot(origin, target, Quaternion.Euler(0f, angle, 0f) * away, preferred, keep.x, out Vector3 spot))
                    return spot;
            }

            return self;
        }

        // origin에서 direction으로 preferred만큼 나간 자리. 벽에 막히면 벽 앞까지. 최소 거리 이상이고 대상이 보여야 쓴다
        private bool TrySpot(Vector3 origin, Vector3 target, Vector3 direction, float preferred, float minDistance, out Vector3 spot)
        {
            spot = origin + direction * preferred;
            if (EnemyMotor.RaycastWall(origin, spot, NavMesh.AllAreas, out NavMeshHit edge))
                spot = edge.position;
            else if (NavMesh.SamplePosition(spot, out NavMeshHit hit, NavMeshSnapRadius, NavMesh.AllAreas))
                spot = hit.position;
            else
                return false;

            return HorizontalDistance(spot, origin) >= minDistance && _wizard.HasLineOfSight(spot, target);
        }

        private void Hold(EnemyMotor motor)
        {
            if (_isHolding)
                return;

            _isHolding = true;
            motor.Stop();
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            Vector3 offset = a - b;
            offset.y = 0f;
            return offset.magnitude;
        }
    }
}
