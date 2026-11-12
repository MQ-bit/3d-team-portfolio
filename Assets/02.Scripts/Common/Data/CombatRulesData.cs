using UnityEngine;
using UnityEngine.Serialization;

namespace BoneBreaker
{
    /// <summary>전투·상호작용·기믹 규칙 수치 (상세 기획 메모 9장).</summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Combat Rules", fileName = "CombatRules")]
    public class CombatRulesData : ScriptableObject
    {
        [Header("연계 공격")]
        [Tooltip("같은 적을 이 시간 안에 함께 공격하면 연계")]
        [SerializeField] private float _comboWindowSeconds = 1f;
        [Tooltip("인원 수별 피해 배율 (1명, 2명, 3명 순서)")]
        [SerializeField] private float[] _comboMultipliers = { 1f, 1.5f, 2f };

        [Header("지휘")]
        [Tooltip("G 핑 휠이 열려 있는 동안 게임 속도")]
        [FormerlySerializedAs("_tacticWheelTimeScale")]
        [SerializeField] private float _pingWheelTimeScale = 0.3f;

        [Header("상호작용·기믹")]
        [SerializeField] private float _interactRange = 2f;
        [Tooltip("막힌 벽 열기 F 누르는 시간")]
        [SerializeField] private float _wallHoldSeconds = 3f;
        [Tooltip("탈출구 버티기 시간")]
        [SerializeField] private float _escapeHoldSeconds = 30f;
        [Tooltip("붙잡힘·넘어짐에서 벗어나는 연타 횟수")]
        [SerializeField] private int _mashCount = 10;

        [Header("비전투 판정")]
        [SerializeField] private float _nonCombatRadius = 12f;
        [SerializeField] private float _nonCombatSeconds = 4f;

        [Header("진행률 위치")]
        [Tooltip("첫 번째 감옥 (약 10~15%)")]
        [SerializeField, Range(0f, 1f)] private float _firstJailProgress = 0.125f;
        [Tooltip("막힌 벽 (약 35%)")]
        [SerializeField, Range(0f, 1f)] private float _blockedWallProgress = 0.35f;
        [Tooltip("두 번째 감옥 (40~60%)")]
        [SerializeField, Range(0f, 1f)] private float _secondJailProgress = 0.5f;

        public float ComboWindowSeconds => _comboWindowSeconds;
        public float PingWheelTimeScale => _pingWheelTimeScale;

        [System.Obsolete("전술은 11/11 폐지됐다. PingWheelTimeScale을 쓴다")]
        public float TacticWheelTimeScale => _pingWheelTimeScale;
        public float InteractRange => _interactRange;
        public float WallHoldSeconds => _wallHoldSeconds;
        public float EscapeHoldSeconds => _escapeHoldSeconds;
        public int MashCount => _mashCount;
        public float NonCombatRadius => _nonCombatRadius;
        public float NonCombatSeconds => _nonCombatSeconds;
        public float FirstJailProgress => _firstJailProgress;
        public float BlockedWallProgress => _blockedWallProgress;
        public float SecondJailProgress => _secondJailProgress;

        /// <summary>연계 인원 수(1~3)에 따른 피해 배율. 범위를 넘으면 마지막 값.</summary>
        public float GetComboMultiplier(int comboCount)
        {
            if (_comboMultipliers == null || _comboMultipliers.Length == 0)
            {
                return 1f;
            }

            return _comboMultipliers[Mathf.Clamp(comboCount - 1, 0, _comboMultipliers.Length - 1)];
        }
    }
}
