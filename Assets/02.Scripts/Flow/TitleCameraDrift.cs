using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 타이틀 배경 카메라가 천천히 숨 쉬듯 흔들리며 아주 조금씩 다가간다 (11/28 송재현). 처음 자리를 기준으로 움직인다.
    /// 값은 모두 연출 값이다.
    /// </summary>
    public sealed class TitleCameraDrift : MonoBehaviour
    {
        [Tooltip("연출 값. 좌우·위아래로 흔들리는 폭 (m)")]
        [SerializeField] private Vector2 _sway = new(0.35f, 0.12f);
        [Tooltip("연출 값. 흔들림 한 번에 걸리는 시간 (초)")]
        [SerializeField, Min(1f)] private float _period = 14f;
        [Tooltip("연출 값. 앞으로 다가갔다 돌아오는 거리 (m)")]
        [SerializeField] private float _push = 0.6f;

        private Vector3 _home;
        private Quaternion _homeRotation;

        private void Awake()
        {
            _home = transform.position;
            _homeRotation = transform.rotation;
        }

        private void LateUpdate()
        {
            float t = Time.unscaledTime * Mathf.PI * 2f / _period;
            Vector3 offset = transform.right * (Mathf.Sin(t) * _sway.x)
                + Vector3.up * (Mathf.Sin(t * 0.7f + 1.3f) * _sway.y)
                + (_homeRotation * Vector3.forward) * ((1f - Mathf.Cos(t * 0.5f)) * 0.5f * _push);
            transform.SetPositionAndRotation(_home + offset, _homeRotation * Quaternion.Euler(0f, Mathf.Sin(t) * -0.8f, 0f));
        }
    }
}
