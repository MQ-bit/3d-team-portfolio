using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 도약(대시)하는 동안 일정 간격마다 지금 몸의 자세를 잔상으로 남긴다. 지나온 자리마다 자세가 다른 그림자가 길게 늘어선다.
    /// shortcut: 잔상마다 메시와 재질을 새로 만든다. 도약 한 번에 8개 안팎이라 충분하다. 이동 내내 남기려면 Afterimage를 풀링으로 바꾼다.
    /// </summary>
    [DefaultExecutionOrder(200)]   // BodyIK 같은 LateUpdate가 자세를 정리한 뒤에 복사한다
    [RequireComponent(typeof(PlayerMovement))]
    public class RogueTrail : MonoBehaviour
    {
        [Tooltip("알파 블렌딩 재질 (검은 그림자는 가산 발광으로는 만들 수 없다)")]
        [SerializeField] private Material _ghostMaterial;

        [SerializeField] private Color _color = new Color(0.04f, 0.03f, 0.05f, 0.5f);

        [Tooltip("잔상을 남기는 간격(초)")]
        [SerializeField, Range(0.01f, 0.2f)] private float _interval = 0.03f;

        [Tooltip("잔상이 사라지는 데 걸리는 시간(초)")]
        [SerializeField, Range(0.05f, 1f)] private float _ghostSeconds = 0.35f;

        private PlayerMovement _movement;
        private float _nextSpawn;

        private void Awake()
        {
            _movement = GetComponent<PlayerMovement>();
        }

        private void LateUpdate()
        {
            if (!_movement.IsLeaping || Time.time < _nextSpawn)
                return;

            Afterimage.Spawn(transform, Vector3.zero, _ghostMaterial, _color, _ghostSeconds);
            _nextSpawn = Time.time + _interval;
        }
    }
}
