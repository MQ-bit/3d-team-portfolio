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
        [Tooltip("휠이 열린 채 느려지는 최대 시간 (실제 초). 넘으면 원래 속도로 돌아온다")]
        [SerializeField] private float _pingWheelMaxSeconds = 2f;
        [Tooltip("G를 이 시간 안에 떼면 휠 없이 커서 지점에 공격 핑")]
        [SerializeField] private float _pingQuickTapSeconds = 0.2f;
        [Tooltip("연타 제한: 충전된 핑 수")]
        [SerializeField] private int _pingMaxCharges = 5;
        [Tooltip("연타 제한: 핑 1번이 다시 차는 시간 (실제 초)")]
        [SerializeField] private float _pingChargeSeconds = 2f;
        [Tooltip("찍은 지점에서 이 반경 안의 대상에 핑을 붙인다")]
        [SerializeField] private float _pingSnapRadius = 1.5f;
        [Tooltip("같은 핑을 이 거리 안에 다시 찍으면 새로 만들지 않고 시간만 되돌린다")]
        [SerializeField] private float _pingMergeDistance = 2f;
        [Tooltip("다른 종류의 핑이 이 거리 안에 찍히면 이전 핑을 덮어쓴다")]
        [SerializeField] private float _pingConflictDistance = 3f;
        [Tooltip("함께 유지되는 구역 핑(방어·회피) 수. 넘으면 가장 오래된 것이 지워진다")]
        [SerializeField] private int _maxAreaPings = 2;
        [Tooltip("핑 달성 조건 '안전': 대상 주변 PingSafeRadius 안에 적이 없는 상태가 이 시간 이어지면 달성")]
        [SerializeField] private float _pingSafeSeconds = 2f;
        [Tooltip("핑 달성 조건 '안전'에서 적이 없어야 하는 반경")]
        [SerializeField] private float _pingSafeRadius = 3f;
        [Tooltip("핑 달성 조건 '도착'·'합류': 플레이어나 동료가 이 거리 안에 오면 달성")]
        [SerializeField] private float _pingArriveDistance = 3f;
        [Tooltip("핑 달성 조건 '무리 줄이기': 핑 주변 적이 이 수 이하가 되면 달성")]
        [SerializeField] private int _pingClusterThinCount = 2;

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
        public float PingWheelMaxSeconds => _pingWheelMaxSeconds;
        public float PingQuickTapSeconds => _pingQuickTapSeconds;
        public int PingMaxCharges => _pingMaxCharges;
        public float PingChargeSeconds => _pingChargeSeconds;
        public float PingSnapRadius => _pingSnapRadius;
        public float PingMergeDistance => _pingMergeDistance;
        public float PingConflictDistance => _pingConflictDistance;
        public int MaxAreaPings => _maxAreaPings;
        public float PingSafeSeconds => _pingSafeSeconds;
        public float PingSafeRadius => _pingSafeRadius;
        public float PingArriveDistance => _pingArriveDistance;
        public int PingClusterThinCount => _pingClusterThinCount;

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
