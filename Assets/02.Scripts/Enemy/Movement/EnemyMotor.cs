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
        // 도착으로 볼 남은 거리 여유 (정지 거리 + 이만큼)
        private const float ArriveTolerance = 0.15f;

        private NavMeshAgent _agent;
        private IStatusReceiver _status;
        private float _baseSpeed;
        private float _defaultStoppingDistance;
        private Vector3 _lastDestination;
        private bool _hasDestination;
        private float _nextRepathTime;
        private Vector3 _displaceVelocity;
        private float _displaceRemaining;

        public float CurrentSpeed => _agent.velocity.magnitude;

        /// <summary>지금 걸을 수 있는 최고 속도 (둔화·상태·가속 배율을 모두 곱한 값, 경로 없이 직접 옮길 때 쓴다).</summary>
        public float MaxSpeedNow => _agent.speed;
        /// <summary>지금 이동 속도 벡터 (수평). 멈추기 전에 읽어 두면 미끄러지며 멈추는 연출에 쓸 수 있다.</summary>
        public Vector3 HorizontalVelocity
        {
            get
            {
                Vector3 velocity = _agent.velocity;
                velocity.y = 0f;
                return velocity;
            }
        }
        /// <summary>끌려가거나 밀려나는 중인지. 이 동안 MoveTo는 무시된다.</summary>
        public bool IsDisplaced => _displaceRemaining > 0f;
        /// <summary>상태별 속도 배율 (추격 1, 대기 중 천천히 걷기 등). 상태가 Enter에서 정한다.</summary>
        public float StateSpeedMultiplier { get; set; } = 1f;
        /// <summary>가속 버프 배율 (마법사 버프, EnemyHaste). EnemyController가 매 프레임 넣는다. 돌진(DashStep)에는 곱하지 않는다.</summary>
        public float HasteMultiplier { get; set; } = 1f;
        /// <summary>스폰 직후 아직 대상을 알아채기 전 걷는 속도 배율 (EnemyController.BeginApproach). 알아채면 1.</summary>
        public float ApproachMultiplier { get; set; } = 1f;

        /// <summary>마지막으로 경로를 계산한 목적지. 목적지가 없으면(Stop 뒤) null.</summary>
        public Vector3? Destination => _hasDestination ? _lastDestination : (Vector3?)null;

        /// <summary>
        /// 마지막 MoveTo 목적지에 (정지 거리 안까지) 도착했는지. Stop 뒤나 아직 목적지가 없으면 false.
        /// 목적지가 NavMesh 밖이면 갈 수 있는 가장 가까운 곳에 닿았을 때 true가 된다.
        /// </summary>
        public bool IsAtDestination =>
            _hasDestination && _agent.enabled && _agent.isOnNavMesh && !_agent.pathPending
            && _agent.remainingDistance <= _agent.stoppingDistance + ArriveTolerance;

        /// <summary>
        /// 지금 경로가 목적지까지 이어지지 않는지 (벽·닫힌 문 너머라 갈 수 있는 끝까지만 감). 경로가 없거나 계산 중이면 false.
        /// SpawnDirector가 갇힌 적을 다시 낼 때 본다 (11/25).
        /// </summary>
        public bool HasPartialPath =>
            _agent.enabled && _agent.isOnNavMesh && _agent.hasPath && !_agent.pathPending
            && _agent.pathStatus == NavMeshPathStatus.PathPartial;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _status = GetComponent<IStatusReceiver>();     // JU12 전에는 없다
            _baseSpeed = _agent.speed;
            _defaultStoppingDistance = _agent.stoppingDistance;
        }

        private void Update()
        {
            if (!_agent.enabled)
                return;

            float slow = _status != null ? _status.MoveSpeedMultiplier : 1f;
            _agent.speed = _baseSpeed * slow * StateSpeedMultiplier * HasteMultiplier * ApproachMultiplier;

            if (_displaceRemaining > 0f)
                StepDisplace(Time.deltaTime);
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
            HasteMultiplier = 1f;
            ApproachMultiplier = 1f;
            _displaceRemaining = 0f;
            // 사망 때 Disable로 꺼 둔 에이전트를 다시 켠다
            if (!_agent.enabled)
                _agent.enabled = true;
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
            MoveTo(destination, _defaultStoppingDistance);
        }

        /// <summary>
        /// 정지 거리를 정해 걸어간다. 대상 자체로 갈 때는 기본값(프리팹, 대상 앞에서 멈춤)을,
        /// 공격 슬롯처럼 그 지점에 서야 할 때는 작은 값을 준다.
        /// </summary>
        public void MoveTo(Vector3 destination, float stoppingDistance)
        {
            if (!_agent.isOnNavMesh || _displaceRemaining > 0f)
                return;

            _agent.stoppingDistance = stoppingDistance;

            _agent.isStopped = false;
            if (_hasDestination)
            {
                bool movedEnough = (destination - _lastDestination).sqrMagnitude >= RepathDistance * RepathDistance;
                // 도착해 멈춘 뒤 목적지가 조금씩(0.5m 미만) 밀려나도 다시 걷게 한다. 안 그러면 슬롯 근처에서 굳는다
                bool driftedAfterArrive = !_agent.hasPath && !_agent.pathPending
                    && HorizontalSqrDistance(destination, transform.position) > Square(stoppingDistance + ArriveTolerance);
                if ((!movedEnough && !driftedAfterArrive) || Time.time < _nextRepathTime)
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

            // ResetPath가 isStopped를 false로 되돌리므로 먼저 부른다
            _agent.ResetPath();
            _agent.isStopped = true;
            _agent.velocity = Vector3.zero;
        }

        /// <summary>
        /// 멈추고 에이전트를 끈다 (사망). 꺼진 동안은 다른 에이전트의 회피 대상이 아니다. 다음 Warp에서 다시 켜진다.
        /// </summary>
        public void Disable()
        {
            _displaceRemaining = 0f;
            Stop();
            _agent.enabled = false;
        }

        /// <summary>
        /// direction 쪽으로 distance만큼 duration 동안 옮긴다 (경로 추적은 멈춘다). NavMesh 가장자리·벽에 막히면 그 앞까지만.
        /// Rigidbody 없이 agent.Move로 옮긴다. 판단(면역 등)은 EnemyController가 한다.
        /// </summary>
        public void Displace(Vector3 direction, float distance, float duration)
        {
            if (!_agent.enabled || !_agent.isOnNavMesh || distance <= 0f)
                return;

            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
                return;

            Vector3 from = transform.position;
            Vector3 to = from + direction.normalized * distance;
            if (RaycastWall(from, to, _agent.areaMask, out NavMeshHit hit))
                to = hit.position;

            Vector3 offset = to - from;
            offset.y = 0f;
            ForgetDestination();
            _agent.ResetPath();
            _agent.isStopped = true;
            _agent.velocity = Vector3.zero;

            if (duration <= 0f)
            {
                _agent.Move(offset);
                return;
            }

            _displaceVelocity = offset / duration;
            _displaceRemaining = duration;
        }

        /// <summary>
        /// 돌진 한 프레임: 경로 추적 없이 direction으로 distance만큼 바로 옮긴다 (Stop 뒤에 부른다).
        /// 둔화·상태 배율을 곱하지 않는다 (설계서 5-3: Brute 돌진 속도는 Slow 무시).
        /// NavMesh 가장자리(벽·장애물)에 막히면 그 앞까지만 가고 false를 돌려준다. moved = 실제로 간 수평 거리.
        /// </summary>
        public bool DashStep(Vector3 direction, float distance, out float moved)
        {
            moved = 0f;
            if (!_agent.enabled || !_agent.isOnNavMesh || distance <= 0f)
                return true;

            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
                return true;

            Vector3 from = transform.position;
            Vector3 to = from + direction.normalized * distance;
            bool blocked = RaycastWall(from, to, _agent.areaMask, out NavMeshHit hit);
            if (blocked)
                to = hit.position;

            Vector3 offset = to - from;
            offset.y = 0f;
            _agent.Move(offset);
            moved = offset.magnitude;
            return !blocked;
        }

        /// <summary>
        /// NavMesh.Raycast에서 실제 가장자리(벽·장애물)에 막힌 경우만 true.
        /// 선이 NavMesh 꼭짓점을 정확히 지나면 벽이 아닌데도 hit(normal = 0)이 나오므로 그 경우는 막히지 않은 것으로 본다
        /// (11/13 확인: x = 0 직선이 원점 꼭짓점에서 normal (0,0,0)으로 막힘).
        /// </summary>
        public static bool RaycastWall(Vector3 from, Vector3 to, int areaMask, out NavMeshHit hit)
        {
            if (!NavMesh.Raycast(from, to, out hit, areaMask))
                return false;

            return hit.normal.sqrMagnitude > 0.25f;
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

        private void StepDisplace(float deltaTime)
        {
            float step = Mathf.Min(deltaTime, _displaceRemaining);
            _displaceRemaining -= step;
            if (_agent.isOnNavMesh)
                _agent.Move(_displaceVelocity * step);
        }

        private static float HorizontalSqrDistance(Vector3 a, Vector3 b)
        {
            Vector3 offset = a - b;
            offset.y = 0f;
            return offset.sqrMagnitude;
        }

        private static float Square(float value)
        {
            return value * value;
        }

        private void ForgetDestination()
        {
            _hasDestination = false;
            _nextRepathTime = 0f;
        }
    }
}