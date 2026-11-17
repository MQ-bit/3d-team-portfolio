using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 탈출구 문 연출 (JH28). EscapeHoldout이 열리면(Opened) 경첩을 돌려 문을 연다.
    /// 문이 다 열리기 전에는 EscapeZone이 탈출시키지 않는다(IsFullyOpen). 탈출은 문 건너편 EscapeExit 트리거에서 한다.
    /// EscapeZone·EscapeHoldout과 같은 오브젝트에 붙인다.
    /// </summary>
    [RequireComponent(typeof(EscapeHoldout))]
    public class EscapeDoor : MonoBehaviour
    {
        [Tooltip("문 열림 시간을 읽는다 (06.ScriptableObjects/Dungeon/GimmickData)")]
        [SerializeField] private GimmickData _data;
        [Tooltip("문짝의 부모. 이 오브젝트의 로컬 Y축으로 돌린다")]
        [SerializeField] private Transform _hinge;
        [Tooltip("문짝 충돌체. 열기 시작하면 끈다")]
        [SerializeField] private Collider _doorCollider;
        [Tooltip("열린 뒤 켜는 연출 (빛·파티클 등, 비워도 됨)")]
        [SerializeField] private GameObject _openEffect;

        // 연출 값
        [Tooltip("다 열렸을 때 경첩 각도 (도)")]
        [SerializeField] private float _openAngle = -105f;

        private EscapeHoldout _holdout;
        private Quaternion _closedRotation;
        private float _openedAt = -1f;

        /// <summary>문이 끝까지 열렸는지. 문을 연결하지 않았으면 버티기가 끝나는 순간 true.</summary>
        public bool IsFullyOpen { get; private set; }

        private float OpenSeconds => _data != null ? _data.EscapeDoorOpenSeconds : 0f;

        private void Awake()
        {
            _holdout = GetComponent<EscapeHoldout>();
            if (_data == null)
            {
                Debug.LogError($"[EscapeDoor] {name}: GimmickData가 연결되지 않아 문이 바로 열립니다.", this);
            }

            if (_hinge != null)
            {
                _closedRotation = _hinge.localRotation;
            }

            if (_openEffect != null)
            {
                _openEffect.SetActive(false);
            }
        }

        private void OnEnable() => _holdout.Opened += OnOpened;
        private void OnDisable() => _holdout.Opened -= OnOpened;

        private void OnOpened(EscapeHoldout holdout)
        {
            _openedAt = Time.time;
            if (_doorCollider != null)
            {
                _doorCollider.enabled = false;
            }

            if (_openEffect != null)
            {
                _openEffect.SetActive(true);
            }
        }

        private void Update()
        {
            if (_openedAt < 0f || IsFullyOpen)
            {
                return;
            }

            float t = OpenSeconds > 0f ? Mathf.Clamp01((Time.time - _openedAt) / OpenSeconds) : 1f;
            if (_hinge != null)
            {
                // 처음엔 무겁게, 끝에서 멈추는 느낌
                float eased = 1f - (1f - t) * (1f - t);
                _hinge.localRotation = _closedRotation * Quaternion.Euler(0f, _openAngle * eased, 0f);
            }

            IsFullyOpen = t >= 1f;
        }
    }
}
