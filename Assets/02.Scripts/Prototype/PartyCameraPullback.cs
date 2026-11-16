using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 임시(프로토타입 발표용): 합류한 동료 수만큼 카메라를 바라보는 방향의 뒤로 조금씩 뺀다.
    /// 정식 카메라 연출은 카메라 담당 작업에서 대체하므로 모듈화하지 않았다. CameraMove는 고치지 않는다.
    /// CameraMove가 LateUpdate에서 위치를 잡은 뒤에 뒤로 빼고, 다음 프레임 Update에서 되돌려 둔다.
    /// 그래서 CameraMove의 따라가기 보간은 빼기 전 위치를 기준으로 계산된다 (빼는 거리가 프레임마다 쌓이지 않는다).
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class PartyCameraPullback : MonoBehaviour
    {
        [Tooltip("연출 값. 동료 한 명당 뒤로 빼는 거리 (m)")]
        [SerializeField] private float _distancePerCompanion = 1.5f;
        [Tooltip("연출 값. 목표 거리까지 따라가는 속도 (m/초)")]
        [SerializeField] private float _speed = 2f;

        private float _current;
        private Vector3 _applied;

        private void Update()
        {
            // 지난 프레임에 뺀 만큼 되돌려 CameraMove가 원래 위치에서 보간하게 한다
            transform.position -= _applied;
            _applied = Vector3.zero;
        }

        private void LateUpdate()
        {
            float target = CompanionCount() * _distancePerCompanion;
            _current = Mathf.MoveTowards(_current, target, _speed * Time.deltaTime);
            _applied = -transform.forward * _current;
            transform.position += _applied;
        }

        private void OnDisable()
        {
            transform.position -= _applied;
            _applied = Vector3.zero;
        }

        private static int CompanionCount()
        {
            int count = 0;
            foreach (PartyMember member in Party.Members)
            {
                if (!member.IsPlayer && member.Object != null)
                    count++;
            }

            return count;
        }
    }
}
