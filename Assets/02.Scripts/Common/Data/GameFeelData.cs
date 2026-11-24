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
        [Tooltip("플레이어 일반 피격 경직(NormalStaggerSeconds) 동안의 이동 속도 배율 (가안)")]
        [SerializeField, Range(0f, 1f)] private float _playerStaggerMoveMultiplier = 0.5f;
        [Tooltip("플레이어가 특수 몬스터 스킬(Brute 돌진 등)에 맞았을 때 완전히 멈추는 시간(초) (가안)")]
        [SerializeField] private float _playerStrongStaggerSeconds = 0.3f;
        [Tooltip("플레이어에게 경직이 한 번 걸린 뒤 다시 걸리지 않는 시간(초): 연속 피격으로 묶이는 것을 막는다 (가안)")]
        [SerializeField] private float _playerStaggerImmunitySeconds = 1f;
        [SerializeField] private float _hitFlashSeconds = 0.1f;
        [SerializeField] private float _cameraShakeSeconds = 0.2f;
        [SerializeField] private float _damageNumberSeconds = 0.8f;
        [Tooltip("이 수 이상 적이 모이면 동료 스킬 칸이 반짝인다")]
        [SerializeField] private int _commandHintEnemyCount = 5;

        public float NormalStaggerSeconds => _normalStaggerSeconds;
        public float ComboStaggerSeconds => _comboStaggerSeconds;
        public float PlayerStaggerMoveMultiplier => _playerStaggerMoveMultiplier;
        public float PlayerStrongStaggerSeconds => _playerStrongStaggerSeconds;
        public float PlayerStaggerImmunitySeconds => _playerStaggerImmunitySeconds;
        public float HitFlashSeconds => _hitFlashSeconds;
        public float CameraShakeSeconds => _cameraShakeSeconds;
        public float DamageNumberSeconds => _damageNumberSeconds;
        public int CommandHintEnemyCount => _commandHintEnemyCount;
    }
}
