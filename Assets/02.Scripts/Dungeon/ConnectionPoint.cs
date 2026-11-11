using UnityEngine;

namespace BoneBreaker
{
    // 방 모듈 프리팹에 저장되는 값이라 번호를 직접 쓴다 (값 추가는 맨 끝에만)
    public enum ConnectionType
    {
        Entrance = 0,
        Exit = 1,
    }

    /// 방 모듈의 입구·출구 연결 지점. 모듈 외곽 위(바닥 높이)에 놓이고 forward가 모듈 바깥을 향한다.
    /// 두 모듈은 한쪽의 연결 지점 위치가 겹치고 forward가 서로 반대일 때 맞물린다.
    public class ConnectionPoint : MonoBehaviour
    {
        [SerializeField] private ConnectionType _type;

        public ConnectionType Type => _type;

        private void OnDrawGizmos()
        {
            Color color = _type == ConnectionType.Entrance ? new Color(0.2f, 0.9f, 0.3f) : new Color(0.95f, 0.3f, 0.25f);
            Vector3 origin = transform.position + Vector3.up * 0.1f;
            Vector3 forward = transform.forward;
            Vector3 right = transform.right;

            Gizmos.color = color;
            Gizmos.DrawSphere(origin, 0.3f);

            // 문 폭(셀 한 칸)을 나타내는 선
            float halfWidth = RoomModule.CellSize * 0.5f;
            Gizmos.DrawLine(origin - right * halfWidth, origin + right * halfWidth);

            // 바깥 방향 화살표
            Vector3 tip = origin + forward * 1.5f;
            Gizmos.DrawLine(origin, tip);
            Gizmos.DrawLine(tip, tip - forward * 0.5f + right * 0.35f);
            Gizmos.DrawLine(tip, tip - forward * 0.5f - right * 0.35f);
        }
    }
}
