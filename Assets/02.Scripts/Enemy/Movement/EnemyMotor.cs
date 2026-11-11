using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// NavMeshAgent를 만지는 유일한 창구. 어디로 갈지는 판단하지 않는다 (상태가 정한다).
    /// 속도 = 기본 속도(EnemyData.MoveSpeed) × 둔화(IStatusReceiver.MoveSpeedMultiplier) × 상태 배율.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class EnemyMotor : MonoBehaviour
    {
        // 25마리가 매 프레임 경로를 계산하지 않도록, 목적지가 충분히 바뀌고 시간이 지났을 때만 다시 계산한다
        private const float RepathDistance = 0.5f;
        private const float RepathInterval = 0.25f;

        private NavMeshAgent _agent;
        private IStatusReceiver _status;
        private float _baseSpeed;
        private Vector3 _lastDestination;
        private bool _hasDestination;
        private float _nextRepathTime;

        public float CurrentSpeed => _agent.velocity.magnitude;
        /// <summary>상태별 속도 배율 (추격 1, 대기 중 천천히 걷기 등). 상태가 Enter에서 정한다.</summary>
        public float StateSpeedMultiplier { get; set; } = 1f;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _status = GetComponent<IStatusReceiver>();     // JU12 전에는 없다
            _baseSpeed = _agent.speed;
        }

        private void Update()
        {
            float slow = _status != null ? _status.MoveSpeedMultiplier : 1f;
            _agent.speed = _baseSpeed * slow * StateSpeedMultiplier;
        }

        /// <summary>EnemyData.MoveSpeed를 넣는다. 넣지 않으면 NavMeshAgent 인스펙터 값을 쓴다.</summary>
        public void SetBaseSpeed(float speed)
        {
            _baseSpeed = Mathf.Max(0f, speed);
        }

        /// <summary>스폰·재사용 때 쓴다. transform.position을 직접 바꾸면 에이전트가 이전 위치로 되돌린다.</summary>
        public void Warp(Vector3 position)
        {
            // 이전 생의 상태가 남긴 속도 배율을 지운다
            StateSpeedMultiplier = 1f;
            _agent.Warp(position);
            ForgetDestination();
            if (!_agent.isOnNavMesh)
            {
                Debug.LogWarning($"[EnemyMotor] {name}: {position} 근처에 NavMesh가 없어 Warp에 실패했습니다. 스폰 위치를 확인하세요.", this);
                return;
            }

            _agent.ResetPath();
            _agent.isStopped = false;
        }

        /// <summary>
        /// 목적지로 걸어간다. 매 프레임 불러도 되며, 실제 경로 계산은
        /// 목적지가 0.5m 이상 바뀌었고 마지막 계산 후 0.25초가 지났을 때만 한다. 멈춰 있었다면 다시 걷는다.
        /// </summary>
        public void MoveTo(Vector3 destination)
        {
            if (!_agent.isOnNavMesh)
                return;

            _agent.isStopped = false;
            if (_hasDestination)
            {
                bool movedEnough = (destination - _lastDestination).sqrMagnitude >= RepathDistance * RepathDistance;
                if (!movedEnough || Time.time < _nextRepathTime)
                    return;
            }

            _agent.SetDestination(destination);
            _lastDestination = destination;
            _hasDestination = true;
            _nextRepathTime = Time.time + RepathInterval;
        }

        /// <summary>isStopped만 켜면 관성으로 미끄러지므로 속도도 0으로 만든다.</summary>
        public void Stop()
        {
            ForgetDestination();
            if (!_agent.isOnNavMesh)
                return;

            _agent.isStopped = true;
            _agent.velocity = Vector3.zero;
            _agent.ResetPath();
        }

        public void Resume()
        {
            if (_agent.isOnNavMesh)
                _agent.isStopped = false;
        }

        /// <summary>
        /// 제자리에서 point 쪽으로 수평 회전한다 (매 프레임 호출, 초당 turnSpeed도).
        /// 멈춰 있을 때 쓴다. 걷는 중에는 에이전트가 진행 방향으로 돌린다.
        /// </summary>
        public void FaceTowards(Vector3 point, float turnSpeed)
        {
            Vector3 direction = point - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
                return;

            var goal = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, goal, turnSpeed * Time.deltaTime);
        }

        private void ForgetDestination()
        {
            _hasDestination = false;
            _nextRepathTime = 0f;
        }
    }
}