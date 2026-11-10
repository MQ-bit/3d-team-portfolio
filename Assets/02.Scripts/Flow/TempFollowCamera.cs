using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 임시 추적 카메라. 실행 중에 만든 플레이어를 쿼터뷰로 따라간다.
    /// 쿼터뷰 카메라(QuarterViewCamera)에 실행 중 대상 지정이 생기면 이 컴포넌트를 지우고 교체한다 (JH09-1).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class TempFollowCamera : MonoBehaviour
    {
        [SerializeField] private float _pitch = 52f;
        [SerializeField] private float _yaw = 45f;
        [SerializeField] private float _distance = 20f;
        [SerializeField] private float _targetHeight = 1f;

        private Transform _target;

        public void SetTarget(Transform target)
        {
            _target = target;
            LateUpdate();
        }

        private void LateUpdate()
        {
            if (_target == null)
            {
                return;
            }

            var rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 focus = _target.position + Vector3.up * _targetHeight;
            transform.SetPositionAndRotation(focus - rotation * Vector3.forward * _distance, rotation);
        }
    }
}
