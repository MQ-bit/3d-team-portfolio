using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 맵이 게임 흐름에 알려 주는 위치 정보 (게임 흐름 계획서 4.11).
    /// 절차적 맵은 생성기가 만들 때마다 채우고, 고정 맵은 인스펙터에서 직접 연결한다.
    /// 플레이어·동료·감옥·기믹을 놓는 쪽은 맵이 어떻게 만들어졌는지 몰라도 이것만 보면 된다.
    /// </summary>
    public class DungeonLayout : MonoBehaviour
    {
        [SerializeField] private Transform _startPoint;
        [Tooltip("감옥 자리. 입구에서 가까운 순서")]
        [SerializeField] private List<Transform> _jailPoints = new List<Transform>();
        [SerializeField] private Transform _escapePoint;
        [Tooltip("막힌 벽 기믹 자리 (JH27). +Z가 진행 방향")]
        [SerializeField] private List<Transform> _blockedWallPoints = new List<Transform>();

        public Transform StartPoint => _startPoint;
        public IReadOnlyList<Transform> JailPoints => _jailPoints;
        public Transform EscapePoint => _escapePoint;
        public IReadOnlyList<Transform> BlockedWallPoints => _blockedWallPoints;

        /// <summary>시작 위치가 있으면 쓸 수 있는 맵으로 본다.</summary>
        public bool IsReady => _startPoint != null;

        /// <summary>생성기가 새 맵을 만든 뒤 부른다.</summary>
        public void Set(Transform start, IEnumerable<Transform> jails, Transform escape, IEnumerable<Transform> blockedWalls)
        {
            _startPoint = start;
            _escapePoint = escape;
            _jailPoints.Clear();
            _jailPoints.AddRange(jails);
            _blockedWallPoints.Clear();
            _blockedWallPoints.AddRange(blockedWalls);
        }

        public void Clear() => Set(null, System.Array.Empty<Transform>(), null, System.Array.Empty<Transform>());

        private void OnDrawGizmos()
        {
            DrawPoint(_startPoint, Color.green);
            DrawPoint(_escapePoint, Color.red);
            foreach (Transform jail in _jailPoints)
            {
                DrawPoint(jail, new Color(0.3f, 0.5f, 1f));
            }
        }

        private static void DrawPoint(Transform point, Color color)
        {
            if (point == null)
            {
                return;
            }

            Gizmos.color = color;
            Gizmos.DrawWireSphere(point.position + Vector3.up * 0.5f, 0.8f);
            Gizmos.DrawLine(point.position, point.position + Vector3.up * 3f);
        }
    }
}
