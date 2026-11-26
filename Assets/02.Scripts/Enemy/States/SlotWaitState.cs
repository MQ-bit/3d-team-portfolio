using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 공격 슬롯이 다 찼을 때(Minion) 대상 둘레 원(EnemyData.SlotWaitRadiusRange) 위를 천천히 서성이며 기다린다 (HJ07).
    /// EnemyData.SlotRetryInterval마다 슬롯을 다시 요청하고, 받으면 Chase로 돌아가 슬롯 자리로 간다.
    /// 대상이 바뀌거나 멀리 가면 Chase로 돌아간다. 대상이 공격 거리 안으로 들어오면 공격 토큰을 받아 때리고 다시 물러난다 (11/25).
    /// 대기 자리 나누기(11/25): 같은 대상을 기다리는 적끼리 서로의 자리를 알고, 새 자리를 고를 때 후보 중
    /// 다른 대기자와 각도가 가장 많이 벌어진 곳을 고른다 (다가온 쪽에 2~3마리씩 뭉치지 않게).
    /// 멀리 건너가며 대상을 가로지르지 않게 이동 각도에 벌점을 주고, 대상과 사이에 벽이 있는 자리는 뺀다.
    /// </summary>
    public sealed class SlotWaitState : IEnemyState
    {
        // 대기 원 반지름·재요청 간격·걷는 속도 배율·떠나는 거리는 EnemyData에서 읽는다
        private float WaitRadiusMin => _controller.Data.SlotWaitRadiusRange.x;
        private float WaitRadiusMax => _controller.Data.SlotWaitRadiusRange.y;
        private float RetryInterval => _controller.Data.SlotRetryInterval;
        private float WalkSpeedMultiplier => _controller.Data.SlotWaitSpeedMultiplier;
        // 대기 지점에 서야 하므로 정지 거리를 작게 준다
        private const float WaitPointStoppingDistance = 0.2f;
        // 대상이 이만큼 멀어지면 기다리지 않고 다시 쫓는다
        private float LeaveDistance => WaitRadiusMax + _controller.Data.SlotWaitLeaveMargin;
        private const float TurnSpeed = 360f;
        private const float NavMeshCheckRadius = 0.3f;

        // 대상 → 그 대상을 기다리는 적들. 자리를 고를 때 서로 벌어지게 본다
        private static readonly Dictionary<GameObject, List<SlotWaitState>> Waiters = new Dictionary<GameObject, List<SlotWaitState>>();

        private readonly EnemyController _controller;
        private GameObject _target;
        private Vector3 _offset;
        private float _retryTimer;
        private float _repickTimer;

        public SlotWaitState(EnemyController controller)
        {
            _controller = controller;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Waiters.Clear();
        }

        public bool CanStagger => true;
        public bool CanDisplace => true;

        public void Enter()
        {
            _target = _controller.HasTarget ? _controller.Target.Object : null;
            // 첫 재시도는 0.5~1초 뒤로 흩뜨린다. 여러 마리가 같은 프레임에 몰리지 않고,
            // 막혀서 슬롯을 내놓고 온 적이 바로 같은 슬롯을 되찾지 않게 이미 기다리던 적에게 먼저 기회를 준다
            _retryTimer = Random.Range(RetryInterval, RetryInterval * 2f);
            _controller.Motor.StateSpeedMultiplier = WalkSpeedMultiplier;
            _controller.Motor.Resume();
            if (_target != null)
            {
                Register();
                PickWaitOffset();
            }
        }

        public void Tick(float deltaTime)
        {
            if (!_controller.HasTarget || _controller.Target.Object != _target)
            {
                _controller.ChangeState(_controller.ChaseState);
                return;
            }

            _retryTimer -= deltaTime;
            if (_retryTimer <= 0f)
            {
                _retryTimer = RetryInterval;
                if (_controller.TryAcquireSlot())
                {
                    _controller.ChangeState(_controller.ChaseState);
                    return;
                }
            }

            Vector3 targetPosition = _target.transform.position;
            Vector3 toTarget = targetPosition - _controller.transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > LeaveDistance * LeaveDistance)
            {
                _controller.ChangeState(_controller.ChaseState);
                return;
            }

            // 대상이 공격 거리 안으로 들어오면(포위를 뚫고 옆을 지나가는 등) 토큰이 남은 한 슬롯 없이도 때린다.
            // 다 때리면 쫓기 → 대기로 돌아와 대기 자리로 물러난다 (치고 빠지기, 11/25)
            // 달려드는 적(11/26)은 공격 거리 + 달려드는 거리 안이면 시작한다
            float attackRange = _controller.Data.AttackRange + _controller.Data.AttackLungeDistance;
            if (toTarget.sqrMagnitude <= attackRange * attackRange && _controller.TryStartAttack())
                return;

            EnemyMotor motor = _controller.Motor;
            motor.MoveTo(targetPosition + _offset, WaitPointStoppingDistance);
            if (motor.IsAtDestination)
            {
                // 서 있는 동안 대상을 바라보고, 가끔 자리를 옮겨 살아 있는 느낌을 준다
                motor.FaceTowards(targetPosition, TurnSpeed);
                _repickTimer -= deltaTime;
                if (_repickTimer <= 0f)
                    PickWaitOffset();
            }

            _controller.Anim.SetMoveSpeed(motor.CurrentSpeed);
        }

        public void Exit()
        {
            _controller.Motor.StateSpeedMultiplier = 1f;
            _controller.Motor.Stop();
            Unregister();
            _target = null;
        }

        private void Register()
        {
            if (!Waiters.TryGetValue(_target, out List<SlotWaitState> list))
            {
                list = new List<SlotWaitState>();
                Waiters.Add(_target, list);
            }

            if (!list.Contains(this))
                list.Add(this);
        }

        private void Unregister()
        {
            if (_target == null || !Waiters.TryGetValue(_target, out List<SlotWaitState> list))
                return;

            list.Remove(this);
            if (list.Count == 0)
                Waiters.Remove(_target);
        }

        // 대상 기준 상대 위치로 저장해 대상이 움직이면 같이 따라간다.
        // 후보 각도 중 (다른 대기자와 가장 가까운 각도 차) − (옮기는 각도 × 벌점)이 가장 큰 곳. 바닥 밖·벽 너머 후보는 뺀다
        private void PickWaitOffset()
        {
            Vector3 center = _target.transform.position;
            Vector3 fromTarget = _controller.transform.position - center;
            fromTarget.y = 0f;
            float baseAngle = fromTarget.sqrMagnitude > 0.0001f
                ? Mathf.Atan2(fromTarget.z, fromTarget.x) * Mathf.Rad2Deg
                : Random.Range(0f, 360f);

            float bestScore = float.NegativeInfinity;
            Vector3 bestOffset = _offset;
            bool found = false;
            EnemyData data = _controller.Data;
            int candidates = Mathf.Max(1, data.WaitSpotCandidates);
            for (int i = 0; i < candidates; i++)
            {
                // 절반은 지금 서 있는 쪽에서, 나머지는 원 전체에서 (서 있는 쪽이 벽이면 다른 쪽을 쓰게)
                float spread = i < candidates / 2 ? data.WaitSpotSpreadDegrees : 180f;
                float delta = Random.Range(-spread, spread);
                float angle = baseAngle + delta;
                float radius = Random.Range(WaitRadiusMin, WaitRadiusMax);
                float rad = angle * Mathf.Deg2Rad;
                Vector3 offset = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)) * radius;
                if (!NavMesh.SamplePosition(center + offset, out NavMeshHit hit, NavMeshCheckRadius, NavMesh.AllAreas))
                    continue;
                // 대상과 사이에 벽이 있으면(벽 너머 바닥) 기다려도 대상에게 못 온다
                if (NavMesh.Raycast(center, hit.position, out _, NavMesh.AllAreas))
                    continue;

                float score = NearestOtherWaiterGap(angle) - Mathf.Abs(delta) * data.WaitSpotMovePenalty;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestOffset = offset;
                    found = true;
                }
            }

            // 마땅한 후보가 없으면 지금 서 있는 쪽 원 위로
            if (!found)
                bestOffset = new Vector3(Mathf.Cos(baseAngle * Mathf.Deg2Rad), 0f, Mathf.Sin(baseAngle * Mathf.Deg2Rad)) * WaitRadiusMin;

            _offset = bestOffset;
            _repickTimer = Random.Range(data.WaitSpotRepickSeconds.x, data.WaitSpotRepickSeconds.y);
        }

        // 같은 대상을 기다리는 다른 적의 대기 자리와 가장 가까운 각도 차(0~180°). 혼자면 180
        private float NearestOtherWaiterGap(float angle)
        {
            float nearest = 180f;
            if (!Waiters.TryGetValue(_target, out List<SlotWaitState> list))
                return nearest;

            for (int i = 0; i < list.Count; i++)
            {
                SlotWaitState other = list[i];
                if (other == this || other._offset.sqrMagnitude < 0.0001f || !other._controller.isActiveAndEnabled)
                    continue;

                float otherAngle = Mathf.Atan2(other._offset.z, other._offset.x) * Mathf.Rad2Deg;
                nearest = Mathf.Min(nearest, Mathf.Abs(Mathf.DeltaAngle(angle, otherAngle)));
            }

            return nearest;
        }
    }
}
