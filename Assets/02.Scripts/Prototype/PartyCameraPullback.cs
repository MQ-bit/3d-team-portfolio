using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 임시(프로토타입 발표용): 카메라를 바라보는 방향의 뒤로 빼서 더 넓게 보이게 한다.
    /// 기본으로 조금 빼 두고(넓게 보기), 합류한 동료 수만큼 더 빼고, 동료가 멀리 흩어져 있으면 화면에 담기도록 더 뺀다.
    /// 정식 카메라 연출은 카메라 담당 작업에서 대체하므로 모듈화하지 않았다. CameraMove는 고치지 않는다.
    /// CameraMove가 LateUpdate에서 위치를 잡은 뒤에 뒤로 빼고, 다음 프레임 Update에서 되돌려 둔다.
    /// 그래서 CameraMove의 따라가기 보간은 빼기 전 위치를 기준으로 계산된다 (빼는 거리가 프레임마다 쌓이지 않는다).
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class PartyCameraPullback : MonoBehaviour
    {
        [Tooltip("연출 값. 동료가 없어도 항상 뒤로 빼는 거리 (m). 기본 시야를 넓힌다")]
        [SerializeField] private float _baseDistance = 0f;
        [Tooltip("연출 값. 동료 한 명당 더 뒤로 빼는 거리 (m)")]
        [SerializeField] private float _distancePerCompanion = 2f;
        [Tooltip("연출 값. 조종 캐릭터에서 가장 먼 동료까지 거리가 이보다 멀면 더 뺀다 (m)")]
        [SerializeField] private float _spreadFreeRadius = 6f;
        [Tooltip("연출 값. 위 거리를 넘은 1m마다 뒤로 빼는 거리 (m)")]
        [SerializeField] private float _distancePerSpread = 1.2f;
        [Tooltip("연출 값. 뒤로 빼는 거리 최대 (m)")]
        [SerializeField] private float _maxDistance = 12f;
        [Tooltip("연출 값. 목표 거리까지 따라가는 데 걸리는 시간 (초). 작을수록 빠르다")]
        [SerializeField] private float _smoothTime = 0.8f;

        private float _current;
        private float _velocity;
        private Vector3 _applied;

        private void Start()
        {
            _current = _baseDistance;
        }

        private void Update()
        {
            // 지난 프레임에 뺀 만큼 되돌려 CameraMove가 원래 위치에서 보간하게 한다
            transform.position -= _applied;
            _applied = Vector3.zero;
        }

        private void LateUpdate()
        {
            _current = Mathf.SmoothDamp(_current, TargetDistance(), ref _velocity, _smoothTime);
            _applied = -transform.forward * _current;
            transform.position += _applied;
        }

        private void OnDisable()
        {
            transform.position -= _applied;
            _applied = Vector3.zero;
        }

        private float TargetDistance()
        {
            GameObject controlled = PartyControl.Controlled;
            Vector3 center = controlled != null ? controlled.transform.position : Vector3.zero;
            int count = 0;
            float farthest = 0f;

            foreach (PartyMember member in Party.Members)
            {
                if (member.Object == null)
                    continue;

                if (!member.IsPlayer)
                    count++;

                // 퍼진 정도는 조종 중인 캐릭터 기준으로 나머지 파티원(플레이어 몸 포함)까지 잰다
                if (controlled == null || member.Object == controlled)
                    continue;

                Vector3 offset = member.Object.transform.position - center;
                offset.y = 0f;
                farthest = Mathf.Max(farthest, offset.magnitude);
            }

            float spread = Mathf.Max(0f, farthest - _spreadFreeRadius) * _distancePerSpread;
            float target = _baseDistance + count * _distancePerCompanion + spread;
            return Mathf.Min(target, _maxDistance);
        }
    }
}
