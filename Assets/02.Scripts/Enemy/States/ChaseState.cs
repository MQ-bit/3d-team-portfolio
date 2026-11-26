using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 대상에게 걸어가다가 공격 거리(EnemyData.AttackRange) 안에 들어오면 공격 상태로 넘어간다.
    /// 공격 슬롯을 쓰는 종류(Minion)는 대상 가까이(EngageDistance) 오면 슬롯을 받아 그 자리로 가서 공격하고 (슬롯이 돌아가 있으면 그 거리부터 둘레를 돌며 퍼진다),
    /// 슬롯이 다 찼으면 SlotWaitState로 넘어간다. 대상이 없으면 제자리에서 기다린다.
    /// 슬롯은 서는 자리일 뿐이고, 때리는 것은 공격 토큰이 정한다: 슬롯이 없어도 공격 거리 안이면 토큰을 받아 때린다 (11/25).
    /// 달려들기 (11/26): 달려드는 거리(EnemyData.AttackLungeDistance)가 있으면 공격 거리 + 그 거리 안에서 바로 공격을 시작한다.
    /// 슬롯 자리에 닿지 않아도 된다 (움직이는 대상은 슬롯도 같이 움직여 끝내 닿지 못하고, 그러면 공격을 시작하지 못했다).
    /// 예비 동작 중 따라붙고 판정 때 달려드는 것은 AttackState가 한다.
    /// </summary>
    public sealed class ChaseState : IEnemyState
    {
        // 대상에게 이만큼 다가오면 슬롯을 요청한다 (대기 원 바깥쪽보다 조금 더). 값은 EnemyData
        private float EngageDistance => _controller.Data.SlotWaitRadiusRange.y + _controller.Data.SlotEngageMargin;
        // 슬롯 자리에 서야 하므로 정지 거리를 작게 준다
        private const float SlotStoppingDistance = 0.1f;
        // 슬롯 자리에서 이 거리 안이면 도착으로 본다 (막힘 판정·다시 고르기 기준)
        private const float SlotArriveDistance = 0.25f;
        // 공격 거리·둘레 도는 각도·최소 거리·좁히는 거리는 EnemyData(SlotAttackDistance·SlotOrbitStepDegrees·SlotOrbitMargin·SlotSpiralInStep).
        // 슬롯 원 바깥에서 다가오므로 대상에게 붙지 않는다
        // 슬롯을 가진 채 대상과 이만큼 멀어지면(대상이 달아남·순간이동) 슬롯을 돌려준다. 가까이 있는 다른 적이 쓰게. 값은 EnemyData
        private float SlotReleaseDistance => EngageDistance + _controller.Data.SlotReleaseMargin;
        // 이 거리 안이면 슬롯 자리와 상관없이 공격을 시작한다 (달려들기가 없으면 공격 거리 그대로)
        private float AttackStartRange => _controller.Data.AttackRange + _controller.Data.AttackLungeDistance;
        // 예비 동작 중 따라붙거나 달려드는 적은 슬롯 자리에 닿지 않아도 공격 거리 안이면 시작한다
        private bool FollowsIntoAttack => _controller.Data.AttackLungeDistance > 0f || _controller.Data.AttackWindupChaseSpeed > 0f;
        private const float NavMeshCheckRadius = 0.3f;
        // 비튼 지점 근처에서 NavMesh를 찾는 반경. 벽 속이면 비틀지 않고 대상으로 곧장 간다
        private const float ApproachSampleRadius = 1f;
        // 슬롯까지 거리가 이 시간 동안 ProgressStep만큼도 줄지 않으면(무리에 막혀 비집는 중) 막힌 것으로 본다.
        // 속도로 보면 무리 사이를 아주 천천히 비집는 경우를 못 잡는다
        private float BlockedSeconds => _controller.Data.SlotBlockedSeconds;
        private const float ProgressStep = 0.3f;
        // 공격 거리 밖에서 이만큼 막혀 있으면 슬롯을 내놓고 기다린다 (다른 적이 그 자리를 받는다). 값은 EnemyData
        private float GiveUpSlotSeconds => _controller.Data.SlotGiveUpSeconds;

        private readonly EnemyController _controller;
        private bool _isHolding;
        private float _blockedTime;
        private float _bestSlotDistance;
        // 슬롯이 가장자리라 닿을 수 없을 때, 이번 추격 동안은 대상 쪽으로 곧장 간다
        private bool _approachDirectly;

        public ChaseState(EnemyController controller)
        {
            _controller = controller;
        }

        public bool CanStagger => true;
        public bool CanDisplace => true;

        public void Enter()
        {
            _isHolding = false;
            ResetProgress();
            _approachDirectly = false;
            _controller.Motor.StateSpeedMultiplier = 1f;
            _controller.Motor.Resume();
        }

        public void Tick(float deltaTime)
        {
            // 끌려가는 중에는 공격·특수 행동을 시작하지 않고 끝날 때까지 기다린다 (막힘 판정도 처음부터 다시)
            if (_controller.Motor.IsDisplaced)
            {
                ResetProgress();
                _controller.Anim.SetMoveSpeed(0f);
                return;
            }

            // 종류별 추격 속도 (폭탄병은 대상이 가까우면 달린다). 다른 상태가 바꿔 둔 배율도 여기서 덮어쓴다
            _controller.Motor.StateSpeedMultiplier = _controller.Behaviour.ChaseSpeedMultiplier;

            // 종류별 특수 상태(돌진·덮치기) 조건이 맞으면 넘어간다. Minion은 항상 null
            IEnemyState special = _controller.Behaviour.PickSpecialState();
            if (special != null)
            {
                _controller.ChangeState(special);
                return;
            }

            EnemyMotor motor = _controller.Motor;
            if (!_controller.HasTarget)
            {
                // 노릴 대상이 없으면(플레이어 사망·등록 전) 제자리에서 기다린다
                Hold(motor);
            }
            else if (_controller.UsesAttackSlot)
            {
                if (TickWithSlot(motor, deltaTime))
                    return;
            }
            else
            {
                if (TickDirect(motor))
                    return;
            }

            _controller.Anim.SetMoveSpeed(motor.CurrentSpeed);
        }

        public void Exit()
        {
            // 다음 상태가 이동을 직접 정한다. 남은 경로로 미끄러지지 않게 세운다
            _controller.Motor.Stop();
        }

        // 슬롯 없이 대상에게 곧장 간다 (Brute·Rogue 등). 상태가 바뀌었으면 true
        private bool TickDirect(EnemyMotor motor)
        {
            Vector3 targetPosition = _controller.Target.Object.transform.position;
            float distance = HorizontalDistance(targetPosition, _controller.transform.position);
            if (distance <= AttackStartRange && TryEnterAttack())
                return true;

            _isHolding = false;
            motor.MoveTo(GetApproachPoint(targetPosition));
            return false;
        }

        // 가까워지면 슬롯을 받아 그 자리로 간다. 상태가 바뀌었으면 true
        private bool TickWithSlot(EnemyMotor motor, float deltaTime)
        {
            Vector3 targetPosition = _controller.Target.Object.transform.position;
            Vector3 self = _controller.transform.position;
            float distance = HorizontalDistance(targetPosition, self);

            // 슬롯이 없어도 공격 거리 안이고 토큰이 남았으면 바로 때린다 (자리와 공격 권한은 따로, 11/25)
            if ((!_controller.HasSlot || FollowsIntoAttack) && distance <= AttackStartRange && TryEnterAttack())
                return true;

            if (!_controller.HasSlot && distance <= EngageDistance && !_controller.TryAcquireSlot())
            {
                _controller.ChangeState(_controller.Behaviour.SlotWaitState);
                return true;
            }

            _isHolding = false;
            if (_controller.HasSlot && distance > SlotReleaseDistance)
                _controller.ReleaseSlot();

            if (!_controller.HasSlot)
            {
                // 아직 멀다. 대상 쪽으로 가되 적마다 옆으로 조금 비틀어 줄지어 오지 않게 한다
                motor.MoveTo(GetApproachPoint(targetPosition));
                return false;
            }

            Vector3 slotPosition = _controller.SlotPosition;
            float slotDistance = HorizontalDistance(slotPosition, self);
            bool nearSlot = slotDistance <= SlotArriveDistance;
            bool closeToSlot = slotDistance <= _controller.Data.SlotAttackDistance;
            bool inRange = distance <= _controller.Data.AttackRange;
            TrackProgress(slotDistance, nearSlot, deltaTime);

            Vector3 nextPoint = GetPathToSlot(targetPosition, self, slotPosition, EngageDistance);
            // 둘레를 도는 중간 지점이 아니라 슬롯 자체로 가던 중에 끝까지 갔는지
            bool reachedSlotPathEnd = motor.IsAtDestination && motor.Destination.HasValue
                && HorizontalDistance(motor.Destination.Value, slotPosition) < 0.5f;

            // 슬롯 자리에 닿았거나, 갈 수 있는 끝까지 갔거나, 무리에 막혀 못 가더라도 공격 거리 안이면 그 자리에서 때린다
            if (inRange && (closeToSlot || reachedSlotPathEnd || _blockedTime >= BlockedSeconds) && TryEnterAttack())
                return true;

            // 대상 근처에서 기다리는 무리에 막혀 슬롯까지 못 간다. 붙들고 있으면 그 자리가 계속 비므로 내놓는다.
            // (대상이 달아나 거리가 안 줄어드는 경우는 막힌 게 아니므로 EngageDistance 안에서만 본다)
            if (!inRange && distance <= EngageDistance && _blockedTime >= GiveUpSlotSeconds)
            {
                _controller.ReleaseSlot();
                _controller.ChangeState(_controller.Behaviour.SlotWaitState);
                return true;
            }

            if (_approachDirectly)
            {
                motor.MoveTo(targetPosition);
                return false;
            }

            // 갈 수 있는 끝까지 갔는데 공격 거리 밖이면 슬롯이 걸어갈 수 없는 곳으로 밀려난 것이다 (대상이 벽에 붙음 등).
            // 돌려주고 다른 슬롯을 받는다. 없으면 기다린다
            if (!nearSlot && reachedSlotPathEnd)
            {
                _controller.ReleaseSlot();
                if (!_controller.TryAcquireSlot())
                {
                    _controller.ChangeState(_controller.Behaviour.SlotWaitState);
                    return true;
                }

                ResetProgress();
                Vector3 previous = slotPosition;
                slotPosition = _controller.SlotPosition;
                nextPoint = GetPathToSlot(targetPosition, self, slotPosition, EngageDistance);
                // 같은 자리를 다시 받았으면(가장자리라 NavMesh 검사는 통과) 대상 쪽으로 곧장 다가가 거리를 맞춘다
                if (HorizontalDistance(previous, slotPosition) < 0.01f)
                {
                    _approachDirectly = true;
                    motor.MoveTo(targetPosition);
                    return false;
                }
            }

            motor.MoveTo(nextPoint, SlotStoppingDistance);
            return false;
        }

        // 대상은 NavMesh 장애물이 아니라서 반대편 슬롯으로 곧장 가면 대상을 밀며 지나간다.
        // 슬롯이 45°보다 많이 돌아가 있으면 대상 둘레를 45°씩 돌아가는 중간 지점을 준다.
        // 11/25: 슬롯을 받은 거리(orbitStartDistance)부터 돌기 시작하고, 한 걸음마다 EnemyData.SlotSpiralInStep씩 좁힌다
        private Vector3 GetPathToSlot(Vector3 target, Vector3 self, Vector3 slot, float orbitStartDistance)
        {
            EnemyData data = _controller.Data;
            Vector3 fromTarget = self - target;
            fromTarget.y = 0f;
            Vector3 slotFromTarget = slot - target;
            slotFromTarget.y = 0f;
            float selfDistance = fromTarget.magnitude;
            if (selfDistance < 0.01f || selfDistance > orbitStartDistance)
                return slot;

            float selfAngle = Mathf.Atan2(fromTarget.z, fromTarget.x) * Mathf.Rad2Deg;
            float slotAngle = Mathf.Atan2(slotFromTarget.z, slotFromTarget.x) * Mathf.Rad2Deg;
            float delta = Mathf.DeltaAngle(selfAngle, slotAngle);
            if (Mathf.Abs(delta) <= data.SlotOrbitStepDegrees)
                return slot;

            float stepAngle = (selfAngle + Mathf.Sign(delta) * data.SlotOrbitStepDegrees) * Mathf.Deg2Rad;
            float radius = Mathf.Max(selfDistance - data.SlotSpiralInStep, AttackSlotManager.SlotRadius + data.SlotOrbitMargin);
            var waypoint = new Vector3(target.x + Mathf.Cos(stepAngle) * radius, slot.y, target.z + Mathf.Sin(stepAngle) * radius);
            // 돌아갈 지점이 벽·바닥 밖이면 돌지 않고 슬롯으로 곧장 간다 (막히면 막힘 처리가 슬롯을 내놓는다)
            return NavMesh.SamplePosition(waypoint, out _, NavMeshCheckRadius, NavMesh.AllAreas) ? waypoint : slot;
        }

        // 멀리서는 지금 방향에서 대상 둘레로 (적마다 정한 쪽으로 최대 ApproachSpreadAngle°) 돌린 쪽, 거리 ×0.6 지점을 노린다 (11/25).
        // 매번 다시 계산하므로 나선을 그리며 다가오고, 같은 곳에서 나온 적들이 부채꼴로 퍼진다. 가까워질수록 각도를 줄여(FadeRange) 대상으로 모인다.
        // 노린 지점이 벽 속이면 대상으로 곧장 (좁은 복도에서는 그대로 줄지어 온다)
        private Vector3 GetApproachPoint(Vector3 target)
        {
            EnemyData data = _controller.Data;
            if (data.ApproachSpreadAngle <= 0f)
                return target;

            Vector3 fromTarget = _controller.transform.position - target;
            fromTarget.y = 0f;
            float distance = fromTarget.magnitude;
            Vector2 fade = data.ApproachSpreadFadeRange;
            float amount = Mathf.InverseLerp(fade.x, fade.y, distance);
            if (amount <= 0f || distance < 0.01f)
                return target;

            float angle = _controller.ApproachSide * data.ApproachSpreadAngle * amount;
            Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * (fromTarget / distance);
            Vector3 point = target + direction * (distance * data.ApproachLeadRatio);
            return NavMesh.SamplePosition(point, out NavMeshHit hit, ApproachSampleRadius, NavMesh.AllAreas) ? hit.position : target;
        }

        // 슬롯까지 거리가 ProgressStep 넘게 줄 때마다 막힘 시간을 0으로 돌린다
        private void TrackProgress(float slotDistance, bool nearSlot, float deltaTime)
        {
            if (nearSlot || slotDistance < _bestSlotDistance - ProgressStep)
            {
                _bestSlotDistance = slotDistance;
                _blockedTime = 0f;
                return;
            }

            _blockedTime += deltaTime;
        }

        private void ResetProgress()
        {
            _blockedTime = 0f;
            _bestSlotDistance = float.MaxValue;
        }

        // 방향은 AttackState의 예비 동작 동안 맞춘다. 공격 상태가 없거나 공격 토큰이 없으면 false (계속 쫓는다)
        private bool TryEnterAttack()
        {
            return _controller.TryStartAttack();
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
