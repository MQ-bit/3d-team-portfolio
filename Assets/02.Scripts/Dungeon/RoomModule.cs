using UnityEngine;

namespace BoneBreaker
{
    /// 던전 방 모듈의 루트. 모든 모듈은 같은 셀 크기(CellSize) 그리드를 공유한다.
    /// 피벗은 바닥 중앙(y = 0)이다. 에디터에서 옮기면 바닥 외곽이 그리드 선에 맞도록 위치를 스냅하고,
    /// Y 회전은 90도 단위로 스냅해서 이웃 모듈과 빈틈 없이 붙는다.
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class RoomModule : MonoBehaviour
    {
        /// 모든 방 모듈이 공유하는 셀 한 칸의 크기(m). 던전 팩의 바닥 타일·벽 한 칸 길이와 같다.
        public const float CellSize = 4f;

        [Tooltip("모듈이 차지하는 셀 수 (X, Z)")]
        [SerializeField] private Vector2Int _sizeInCells = Vector2Int.one;

        [SerializeField] private bool _snapInEditor = true;

        public Vector2Int SizeInCells => _sizeInCells;
        public Vector3 LocalSize => new Vector3(_sizeInCells.x * CellSize, 0f, _sizeInCells.y * CellSize);

        public ConnectionPoint[] ConnectionPoints => GetComponentsInChildren<ConnectionPoint>();

#if UNITY_EDITOR
        private void Update()
        {
            if (Application.isPlaying || !_snapInEditor || !transform.hasChanged)
            {
                return;
            }

            transform.hasChanged = false;
            SnapToGrid();
        }
#endif

        /// 회전을 90도 단위로, 위치를 바닥 외곽이 그리드 선에 오도록 맞춘다.
        public void SnapToGrid()
        {
            float yaw = Mathf.Round(transform.eulerAngles.y / 90f) * 90f;
            var rotation = Quaternion.Euler(0f, yaw, 0f);

            // 90/270도 회전이면 X·Z 크기가 뒤바뀐다
            bool swapped = Mathf.RoundToInt(yaw / 90f) % 2 != 0;
            float halfX = (swapped ? _sizeInCells.y : _sizeInCells.x) * CellSize * 0.5f;
            float halfZ = (swapped ? _sizeInCells.x : _sizeInCells.y) * CellSize * 0.5f;

            Vector3 position = transform.position;
            position.x = Mathf.Round((position.x - halfX) / CellSize) * CellSize + halfX;
            position.z = Mathf.Round((position.z - halfZ) / CellSize) * CellSize + halfZ;

            if (transform.position != position)
            {
                transform.position = position;
            }

            if (transform.rotation != rotation)
            {
                transform.rotation = rotation;
            }
        }

        private void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.8f);
            Gizmos.DrawWireCube(new Vector3(0f, 0.05f, 0f), LocalSize);

            // 셀 경계선
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.25f);
            Vector3 size = LocalSize;
            for (int x = 1; x < _sizeInCells.x; x++)
            {
                float px = -size.x * 0.5f + x * CellSize;
                Gizmos.DrawLine(new Vector3(px, 0.05f, -size.z * 0.5f), new Vector3(px, 0.05f, size.z * 0.5f));
            }

            for (int z = 1; z < _sizeInCells.y; z++)
            {
                float pz = -size.z * 0.5f + z * CellSize;
                Gizmos.DrawLine(new Vector3(-size.x * 0.5f, 0.05f, pz), new Vector3(size.x * 0.5f, 0.05f, pz));
            }
        }
    }
}
