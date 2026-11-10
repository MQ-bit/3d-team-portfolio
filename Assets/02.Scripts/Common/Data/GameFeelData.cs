using UnityEngine;

namespace BoneBreaker
{
    /// <summary>게임 필 수치 (상세 기획 메모 9장).</summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Game Feel", fileName = "GameFeel")]
    public class GameFeelData : ScriptableObject
    {
        [Tooltip("일반 타격 경직")]
        [SerializeField] private float _normalStaggerSeconds = 0.2f;
        [Tooltip("연계 타격 경직")]
        [SerializeField] private float _comboStaggerSeconds = 0.4f;
        [SerializeField] private float _hitFlashSeconds = 0.1f;
        [SerializeField] private float _cameraShakeSeconds = 0.2f;
        [SerializeField] private float _damageNumberSeconds = 0.8f;
        [Tooltip("이 수 이상 적이 모이면 동료 스킬 칸이 반짝인다")]
        [SerializeField] private int _commandHintEnemyCount = 5;

        public float NormalStaggerSeconds => _normalStaggerSeconds;
        public float ComboStaggerSeconds => _comboStaggerSeconds;
        public float HitFlashSeconds => _hitFlashSeconds;
        public float CameraShakeSeconds => _cameraShakeSeconds;
        public float DamageNumberSeconds => _damageNumberSeconds;
        public int CommandHintEnemyCount => _commandHintEnemyCount;
    }
}
