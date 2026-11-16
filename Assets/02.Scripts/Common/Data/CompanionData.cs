using UnityEngine;

namespace BoneBreaker
{
    /// <summary>동료 AI의 수치 (상세 기획 메모 8·9장).</summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Companion", fileName = "Companion")]
    public class CompanionData : ScriptableObject
    {
        [Tooltip("플레이어 이 거리 안에서 따라온다")]
        [SerializeField] private float _followDistance = 3f;
        [Tooltip("이 거리 안의 적을 알아챈다 (플레이어 주변도 같은 거리)")]
        [SerializeField] private float _detectRange = 7f;
        [Tooltip("플레이어와 이보다 멀어지면 하던 일을 멈추고 달려간다 (따라잡기)")]
        [SerializeField] private float _catchUpDistance = 12f;
        [Tooltip("벽에 걸려도 이 시간 안에 복귀")]
        [SerializeField] private float _stuckReturnSeconds = 5f;
        [Tooltip("폐지(11/11 전술 폐지). 물러나는 체력 기준은 직업별 값으로 옮긴다")]
        [SerializeField, Range(0f, 1f)] private float _defensiveHpRatio = 0.3f;
        [Tooltip("폐지(11/11 전술 폐지). 교전 거리는 직업별 값으로 옮긴다")]
        [SerializeField] private float[] _engageDistanceByTactic = { 2f, 5f, 3f };
        [Tooltip("복수의 화살비 조준 사거리")]
        [SerializeField] private float _rainAimRange = 10f;
        [Header("동료 스킬 (JH19, 동료 AI·핑 구현 명세 10장)")]
        [Tooltip("가안. 숫자 키 궁극기 지시를 받고 쓰기 좋은 자리로 가는 최대 시간(초). 넘기면 그 자리에서 쓴다")]
        [SerializeField] private float _ultSetupSeconds = 3f;
        [Tooltip("가안. Q·E를 스스로 쓰는 최소 적 수 (스킬 범위 안). 1마리에는 광역 스킬을 쓰지 않는다")]
        [SerializeField] private int _skillMinTargets = 3;
        [Tooltip("가안. 한 동료가 Q·E 사이에 두는 간격(초)")]
        [SerializeField] private float _skillSelfGap = 2f;
        [Tooltip("가안. 동료끼리 스킬 사이에 두는 간격(초)")]
        [SerializeField] private float _skillPartyGap = 1f;
        [Tooltip("가안. 범위 반경이 없는 스킬(광폭화 등)에서 무리로 셀 반경 (m)")]
        [SerializeField] private float _crowdRadius = 3f;
        [Tooltip("가안. 마법 준비 중 피격되면 취소되고 시전 중 제자리에 묶이는 직업(메이지)은 이 거리 안에 적이 있으면 스킬을 미룬다 (m)")]
        [SerializeField] private float _casterSafeDistance = 4f;

        [Tooltip("직업별 동료 성격 (기획 정리 3.4·4.5). 체력·이동 속도·피해는 ClassStatsData에서 읽는다")]
        [SerializeField]
        private CompanionClassProfile[] _classProfiles =
        {
            new CompanionClassProfile
            {
                Class = ClassType.Berserker, DisplayName = "광전사", Tint = new Color(0.85f, 0.35f, 0.3f),
                IsRanged = false, AttackRange = 2f, EngageDistance = 1.6f, AttackInterval = 0.9f, SplashRadius = 0f,
                RiskScale = 0.4f, RetreatHpRatio = 0.15f, EntersCrowd = true, PingScale = new[] { 1.2f, 1.0f, 1.2f, 0.8f },
                AdaptedLine = "뚫고 간다!", StayLine = "여기서 지킬게!",
            },
            new CompanionClassProfile
            {
                Class = ClassType.Crossbow, DisplayName = "쌍석궁", Tint = new Color(0.3f, 0.75f, 0.35f),
                IsRanged = true, AttackRange = 7.5f, EngageDistance = 5f, AttackInterval = 0.45f, SplashRadius = 0f,
                RiskScale = 1.2f, RetreatHpRatio = 0.3f, EntersCrowd = false, PingScale = new[] { 1.0f, 1.0f, 0.9f, 1.2f },
                AdaptedLine = "밖에서 쏠게!", StayLine = "네 옆에서 쏠게!",
            },
            new CompanionClassProfile
            {
                Class = ClassType.Mage, DisplayName = "메이지", Tint = new Color(0.55f, 0.4f, 0.95f),
                IsRanged = true, AttackRange = 7.5f, EngageDistance = 5.5f, AttackInterval = 0.6f, SplashRadius = 1.5f,
                RiskScale = 1.5f, RetreatHpRatio = 0.3f, EntersCrowd = false, PingScale = new[] { 1.0f, 1.0f, 0.9f, 1.3f },
                AdaptedLine = "여기서 터뜨릴게.", StayLine = "곁에서 지킬게.",
            },
        };

        public float FollowDistance => _followDistance;
        public float DetectRange => _detectRange;
        public float CatchUpDistance => _catchUpDistance;
        public float StuckReturnSeconds => _stuckReturnSeconds;
        [System.Obsolete("전술은 11/11 폐지됐다. 물러나는 체력 기준은 동료 AI 작업에서 직업별 값으로 옮긴다")]
        public float DefensiveHpRatio => _defensiveHpRatio;
        public float RainAimRange => _rainAimRange;
        public float UltSetupSeconds => _ultSetupSeconds;
        public int SkillMinTargets => _skillMinTargets;
        public float SkillSelfGap => _skillSelfGap;
        public float SkillPartyGap => _skillPartyGap;
        public float CrowdRadius => _crowdRadius;
        public float CasterSafeDistance => _casterSafeDistance;

        /// <summary>직업별 동료 성격. 없는 직업이면 false.</summary>
        public bool TryGetProfile(ClassType classType, out CompanionClassProfile profile)
        {
            if (_classProfiles != null)
            {
                foreach (CompanionClassProfile candidate in _classProfiles)
                {
                    if (candidate.Class == classType)
                    {
                        profile = candidate;
                        return true;
                    }
                }
            }

            profile = default;
            return false;
        }

        [System.Obsolete("전술은 11/11 폐지됐다. 교전 거리는 동료 AI 작업에서 직업별 값(광전사 2m, 원거리 5m)으로 옮긴다")]
        public float GetEngageDistance(Tactic tactic)
        {
            int index = (int)tactic;
            return _engageDistanceByTactic != null && index < _engageDistanceByTactic.Length
                ? _engageDistanceByTactic[index]
                : 0f;
        }
    }

    /// <summary>직업별 동료 성격 값. 동료 AI가 행동을 고를 때 쓴다.</summary>
    [System.Serializable]
    public struct CompanionClassProfile
    {
        public ClassType Class;
        public string DisplayName;
        public Color Tint;
        public bool IsRanged;
        [Tooltip("기본 공격 사거리 (m)")]
        public float AttackRange;
        [Tooltip("교전할 때 적과 유지하는 거리 (m)")]
        public float EngageDistance;
        [Tooltip("기본 공격 간격 (초)")]
        public float AttackInterval;
        [Tooltip("범위 피해 반경 (m). 0이면 단일 대상")]
        public float SplashRadius;
        [Tooltip("목적지 위험도 배율 k (광전사 0.4: 적진에 밀어넣을 수 있음)")]
        public float RiskScale;
        [Tooltip("이 체력 비율 아래면 핑보다 생존 우선")]
        [Range(0f, 1f)] public float RetreatHpRatio;
        [Tooltip("적진에 들어가는가")]
        public bool EntersCrowd;
        [Tooltip("핑 반응 배율: PingType 순서 (공격, 이동, 방어, 회피)")]
        public float[] PingScale;
        [Tooltip("적진이라 방식을 바꿔 따를 때의 대사")]
        public string AdaptedLine;
        [Tooltip("플레이어가 위험해서 곁에 남을 때의 대사")]
        public string StayLine;
    }
}
