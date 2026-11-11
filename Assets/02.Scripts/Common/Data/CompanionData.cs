using UnityEngine;

namespace BoneBreaker
{
    /// <summary>동료 AI의 수치 (상세 기획 메모 8·9장).</summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Companion", fileName = "Companion")]
    public class CompanionData : ScriptableObject
    {
        [Tooltip("플레이어 이 거리 안에서 따라온다")]
        [SerializeField] private float _followDistance = 3f;
        [SerializeField] private float _detectRange = 7f;
        [Tooltip("벽에 걸려도 이 시간 안에 복귀")]
        [SerializeField] private float _stuckReturnSeconds = 5f;
        [Tooltip("폐지(11/11 전술 폐지). 물러나는 체력 기준은 직업별 값으로 옮긴다")]
        [SerializeField, Range(0f, 1f)] private float _defensiveHpRatio = 0.3f;
        [Tooltip("폐지(11/11 전술 폐지). 교전 거리는 직업별 값으로 옮긴다")]
        [SerializeField] private float[] _engageDistanceByTactic = { 2f, 5f, 3f };
        [Tooltip("복수의 화살비 조준 사거리")]
        [SerializeField] private float _rainAimRange = 10f;

        public float FollowDistance => _followDistance;
        public float DetectRange => _detectRange;
        public float StuckReturnSeconds => _stuckReturnSeconds;
        [System.Obsolete("전술은 11/11 폐지됐다. 물러나는 체력 기준은 동료 AI 작업에서 직업별 값으로 옮긴다")]
        public float DefensiveHpRatio => _defensiveHpRatio;
        public float RainAimRange => _rainAimRange;

        [System.Obsolete("전술은 11/11 폐지됐다. 교전 거리는 동료 AI 작업에서 직업별 값(광전사 2m, 원거리 5m)으로 옮긴다")]
        public float GetEngageDistance(Tactic tactic)
        {
            int index = (int)tactic;
            return _engageDistanceByTactic != null && index < _engageDistanceByTactic.Length
                ? _engageDistanceByTactic[index]
                : 0f;
        }
    }
}
