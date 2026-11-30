using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>
    /// AI 모드 캐릭터의 길찾기. NavMesh에서 경로를 구해 다음 코너로 가는 방향만 돌려준다 (NavMeshAgent를 쓰지 않는다).
    /// 판단하는 쪽은 Steer(목적지, 멈출 거리)가 돌려주는 방향을 Intent.Move에 넣는다. 몸은 PlayerMovement가 움직인다.
    /// 몸이나 목적지 근처에 NavMesh가 없으면 직선 방향을 돌려준다.
    /// </summary>
    public class NavSteering : MonoBehaviour
    {
        // 목적지가 이만큼(m) 움직이면 경로를 다시 구한다
        private const float RepathDistance = 0.5f;

        // 목적지가 그대로여도 이 간격(초)마다 경로를 다시 구한다 (밀리거나 길이 바뀐 경우)
        private const float RepathSeconds = 1f;

        // 몸이나 목적지가 NavMesh에서 이만큼(m) 떨어져 있어도 가장 가까운 NavMesh 점으로 본다 (경사나 턱 위, 구워지지 않은 곳)
        private const float SnapDistance = 2f;

        // 코너에 이만큼(m) 가까워지면 다음 코너로 넘어간다
        private const float CornerReach = 0.4f;

        // NavMeshPath는 필드 초기화에서 만들면 안 된다 (컴포넌트를 불러오는 중에 만들어져 내부가 비어 있다). Awake에서 만든다.
        private NavMeshPath _path;
        private Vector3[] _corners = System.Array.Empty<Vector3>();
        private int _cornerIndex;
        private Vector3 _destination = Vector3.positiveInfinity;
        private float _nextRepath;

        private void Awake()
        {
            _path = new NavMeshPath();
        }

        /// <summary>목적지로 가는 경로가 있는가 (NavMesh가 없으면 false).</summary>
        public bool HasPath => _corners.Length > 0;

        /// <summary>
        /// destination으로 가는 수평 방향(길이 0~1)을 돌려준다. stopDistance 안이면 0.
        /// 장애물은 NavMesh 경로를 따라 돌아가고, NavMesh가 없으면 직선 방향이다.
        /// </summary>
        public Vector3 Steer(Vector3 destination, float stopDistance)
        {
            Vector3 position = transform.position;
            Vector3 straight = Flat(destination - position);
            if (straight.magnitude <= stopDistance)
            {
                Stop();
                return Vector3.zero;
            }

            bool moved = Vector3.Distance(_destination, destination) > RepathDistance;
            if (moved || Time.time >= _nextRepath)
            {
                Repath(position, destination);
                _nextRepath = Time.time + RepathSeconds;
            }

            // shortcut: NavMesh가 없으면 장애물을 모르는 직선으로 간다. 맵에 NavMesh가 구워지면 저절로 경로를 따른다.
            if (_corners.Length == 0)
                return straight.normalized;

            while (_cornerIndex < _corners.Length - 1 && Flat(_corners[_cornerIndex] - position).magnitude < CornerReach)
                _cornerIndex++;

            Vector3 toCorner = Flat(_corners[_cornerIndex] - position);
            return toCorner.sqrMagnitude > 0.0001f ? toCorner.normalized : Vector3.zero;
        }

        /// <summary>목적지를 버린다. 다음 Steer에서 경로를 새로 구한다.</summary>
        public void Stop()
        {
            _destination = Vector3.positiveInfinity;
            _corners = System.Array.Empty<Vector3>();
            _cornerIndex = 0;
        }

        private void Repath(Vector3 position, Vector3 destination)
        {
            _destination = destination;
            _corners = System.Array.Empty<Vector3>();
            _cornerIndex = 0;

            if (!NavMesh.SamplePosition(position, out NavMeshHit start, SnapDistance, NavMesh.AllAreas)
                || !NavMesh.SamplePosition(destination, out NavMeshHit end, SnapDistance, NavMesh.AllAreas))
            {
                return;
            }

            if (!NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, _path)
                || _path.status == NavMeshPathStatus.PathInvalid)
            {
                return;
            }

            // 첫 코너는 출발점이라 건너뛴다
            _corners = _path.corners;
            _cornerIndex = Mathf.Min(1, _corners.Length - 1);
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }
    }
}
