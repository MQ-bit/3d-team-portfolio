using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 탈출구 옆 레버 (JH28). 플레이어가 F로 상호작용하면 부모의 EscapeHoldout 카운트다운을 시작한다.
    /// F 입력·홀드 판정은 PlayerInteraction이 한다. 상호작용 트리거 콜라이더는 Interactable 레이어로 둔다.
    /// 탈출구 프리팹(EscapeZone) 안에 두면 EscapeZone은 들어오는 것만으로는 카운트다운을 시작하지 않는다.
    /// </summary>
    public class EscapeLever : MonoBehaviour, IInteractable
    {
        private const string PromptText = "레버 당기기";

        [Tooltip("레버 홀드 시간을 읽는다 (06.ScriptableObjects/Dungeon/GimmickData)")]
        [SerializeField] private GimmickData _data;
        [Tooltip("당기면 돌아가는 손잡이. 로컬 X축으로 돌린다")]
        [SerializeField] private Transform _handle;

        // 연출 값
        [Tooltip("당긴 뒤 손잡이 각도 (도)")]
        [SerializeField] private float _pulledAngle = 70f;
        [Tooltip("손잡이가 넘어가는 시간 (초)")]
        [SerializeField] private float _pullSeconds = 0.25f;

        private EscapeHoldout _holdout;
        private Quaternion _restRotation;
        private float _pulledAt = -1f;

        public string Prompt => PromptText;
        public float HoldSeconds => _data != null ? _data.EscapeLeverHoldSeconds : 0f;

        private void Awake()
        {
            _holdout = GetComponentInParent<EscapeHoldout>();
            if (_holdout == null)
            {
                Debug.LogError($"[EscapeLever] {name}: 부모에 EscapeHoldout이 없습니다.", this);
            }

            if (_data == null)
            {
                Debug.LogError($"[EscapeLever] {name}: GimmickData가 연결되지 않았습니다.", this);
            }

            if (_handle != null)
            {
                _restRotation = _handle.localRotation;
            }
        }

        // 카운트다운이 시작된 뒤에는 다시 당길 수 없다 (다른 경로로 시작돼도 마찬가지)
        public bool CanInteract(GameObject user) =>
            isActiveAndEnabled && user != null && _holdout != null && !_holdout.IsHolding && !_holdout.IsOpen;

        public void Interact(GameObject user)
        {
            if (!CanInteract(user))
            {
                return;
            }

            _pulledAt = Time.time;
            SoundManager.Play(SoundId.Gimmick_Lever, transform.position);
            _holdout.Begin();
        }

        private void Update()
        {
            if (_pulledAt < 0f || _handle == null)
            {
                return;
            }

            float t = _pullSeconds > 0f ? Mathf.Clamp01((Time.time - _pulledAt) / _pullSeconds) : 1f;
            _handle.localRotation = _restRotation * Quaternion.Euler(_pulledAngle * t, 0f, 0f);
            if (t >= 1f)
            {
                _pulledAt = -1f;
            }
        }
    }
}
