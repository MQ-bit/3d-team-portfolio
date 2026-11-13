using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 맵이 게임 흐름에 알려 주는 위치 정보 (시작 위치, 감옥, 탈출, 막힌 벽 자리). 하는 일은 알려 주기뿐이다.
    /// 고정 맵은 프리팹(Map_Fixed) 루트에 붙여 인스펙터로 연결하고, 절차적 맵은 생성기가 맵을 만들 때마다 Set으로 채운다.
    /// 플레이어·동료·감옥·기믹을 놓는 쪽은 맵이 어떻게 만들어졌는지 몰라도 이것만 보면 된다.
    /// </summary>
    public class DungeonLayout : MonoBehaviour
    {
        [Tooltip("플레이어가 시작하는 위치 (Map_Fixed의 Markers/Start)")]
        [SerializeField] private Transform _startPoint;
        [Tooltip("입구에서 가까운 순서. 고정 맵은 직접 연결하고, 절차적 맵은 Set이 감옥 자리 아래의 Jail을 찾아 채운다")]
        [SerializeField] private Jail[] _jails = System.Array.Empty<Jail>();
        [Tooltip("감옥 자리. 입구에서 가까운 순서 (절차적 맵)")]
        [SerializeField] private List<Transform> _jailPoints = new List<Transform>();
        [Tooltip("탈출 지점 자리. 탈출 판정은 EscapeZone이 스스로 한다")]
        [SerializeField] private Transform _escapePoint;
        [Tooltip("막힌 벽 기믹 자리 (JH27). +Z가 진행 방향")]
        [SerializeField] private List<Transform> _blockedWallPoints = new List<Transform>();

        public Transform StartPoint => _startPoint != null ? _startPoint : transform;
        public IReadOnlyList<Jail> Jails => _jails ?? System.Array.Empty<Jail>();
        public IReadOnlyList<Transform> JailPoints => _jailPoints;
        public Transform EscapePoint => _escapePoint;
        public IReadOnlyList<Transform> BlockedWallPoints => _blockedWallPoints;

        /// <summary>시작 위치가 연결돼 있으면 쓸 수 있는 맵으로 본다.</summary>
        public bool IsReady => _startPoint != null;

        /// <summary>생성기가 새 맵을 만든 뒤 부른다. 감옥 자리 아래에 놓인 Jail도 함께 찾아 Jails를 채운다.</summary>
        public void Set(Transform start, IEnumerable<Transform> jailPoints, Transform escape, IEnumerable<Transform> blockedWalls)
        {
            _startPoint = start;
            _escapePoint = escape;
            _jailPoints.Clear();
            _jailPoints.AddRange(jailPoints);
            _blockedWallPoints.Clear();
            _blockedWallPoints.AddRange(blockedWalls);

            var jails = new List<Jail>(_jailPoints.Count);
            foreach (Transform point in _jailPoints)
            {
                Jail jail = point != null ? point.GetComponentInChildren<Jail>() : null;
                if (jail != null)
                {
                    jails.Add(jail);
                }
            }

            _jails = jails.ToArray();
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
