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
        [Tooltip("궁극기 사거리 끝까지 붙지 않고 사거리의 이 비율 안쪽에서 쓴다 (가안)")]
        [SerializeField] private float _skillRangeSlack = 0.85f;
        [Tooltip("궁극기 자리를 잡으러 갈 때 무리에서 사거리의 이 비율만큼 떨어진 지점을 목표로 걷는다 (가안)")]
        [SerializeField] private float _skillApproachRatio = 0.7f;

        [Header("판단 주기·행동 유지")]
        [Tooltip("행동 후보 점수를 다시 매기는 간격 (초). 동료 스킬 판단 주기도 같다 (가안)")]
        [SerializeField] private float _thinkInterval = 0.2f;
        [Tooltip("행동을 바꾼 뒤 이 시간(초) 동안은 다른 행동으로 바꾸지 않는다. 피하기·물러나기는 예외 (가안)")]
        [SerializeField] private float _minCommitSeconds = 0.5f;
        [Tooltip("지금 하는 행동에 더하는 점수 (행동이 자주 바뀌지 않게) (가안)")]
        [SerializeField] private float _actionInertia = 0.1f;
        [Tooltip("지금 물러나는 중이면 물러나기에 더하는 점수 (한번 시작하면 조금 더 끝까지) (가안)")]
        [SerializeField] private float _retreatInertia = 0.25f;
        [Tooltip("따라잡기는 플레이어와의 거리가 따라오는 거리 + 이 값(m) 안이 되면 끝난다 (가안)")]
        [SerializeField] private float _catchUpStopMargin = 1f;

        [Header("주변 적 판정")]
        [Tooltip("내 주변 적 수를 세는 반경 (m). 물러나기 판단에 쓴다 (가안)")]
        [SerializeField] private float _nearEnemyRadius = 3f;
        [Tooltip("이 반경(m) 안에 적이 없으면 따라가기 점수를 더 준다 (가안)")]
        [SerializeField] private float _calmRadius = 8f;
        [Tooltip("물러날 체력 기준 아래에서 주변 적이 이 수 이상이면 위급(생존 우선)으로 본다 (가안)")]
        [SerializeField] private int _retreatMinEnemies = 2;
        [Tooltip("\"조심해\" 핑을 받으면 물러나는 체력 기준에 더하는 비율 (가안)")]
        [SerializeField, Range(0f, 1f)] private float _cautionRetreatHpBonus = 0.2f;
        [Tooltip("플레이어가 치는 적의 체력 비율이 이 아래면 가끔 알아서 연계한다 (가안)")]
        [SerializeField, Range(0f, 1f)] private float _comboTargetHpRatio = 0.35f;
        [Tooltip("나를 노리는 적이 이 거리(m) 안이면 공격 점수를 더 준다 (가안)")]
        [SerializeField] private float _targetedByRange = 4f;

        [Header("회피 핑·물러나기")]
        [Tooltip("회피 핑 반경 바깥으로 이만큼(m) 더 떨어져 있으려 한다 (가안)")]
        [SerializeField] private float _avoidBuffer = 1.5f;
        [Tooltip("물러날 지점을 고를 때 내다보는 거리 (m) (가안)")]
        [SerializeField] private float _retreatStep = 4f;
        [Tooltip("물러나는 동안 지점을 다시 고르는 간격 (초) (가안)")]
        [SerializeField] private float _retreatRepickSeconds = 0.25f;
        [Tooltip("위급할 때 피할 적 무리를 모으는 반경이자 그 무리에서 벌릴 안전 거리 (m) (가안)")]
        [SerializeField] private float _retreatThreatRadius = 6f;

        [Header("\"조심해\"·특수 몬스터 경고의 대가")]
        [Tooltip("\"조심해\"를 받은 원거리 동료가 교전 거리에 더하는 거리 (m) (가안)")]
        [SerializeField] private float _cautionBackoff = 1.5f;
        [Tooltip("\"조심해\"를 받으면 공격 간격이 최대 (1 + 이 값)배로 늘어난다 (가안)")]
        [SerializeField] private float _cautionAttackSlow = 0.4f;
        [Tooltip("특수 몬스터 경고 대비(회피 → Brute·Rogue) 중이면 공격 간격이 최대 (1 + 이 값)배로 늘어난다 (가안)")]
        [SerializeField] private float _alertAttackSlow = 0.25f;

        [Header("핑 자리 잡기")]
        [Tooltip("경계(플레이어와 핑 사이): 플레이어에서 핑 쪽으로 이 비율만큼 간 지점 (가안)")]
        [SerializeField] private float _betweenRatio = 0.4f;
        [Tooltip("경계(플레이어와 핑 사이): 플레이어에서 최대 이 거리(m)까지만 나간다 (가안)")]
        [SerializeField] private float _betweenMaxDistance = 5f;
        [Tooltip("등 뒤 봐주기: 대상 뒤로 떨어지는 거리 (m) (가안)")]
        [SerializeField] private float _behindDistance = 2.2f;
        [Tooltip("등 뒤 봐주기: 원거리 동료가 옆으로 비켜 서는 거리 (m) (가안)")]
        [SerializeField] private float _behindSideOffset = 1.5f;
        [Tooltip("막기: 근접 동료가 적에서 플레이어 쪽으로 서는 거리 (m). 원거리는 교전 거리 (가안)")]
        [SerializeField] private float _frontMeleeDistance = 1.8f;
        [Tooltip("자리 지키기: 지킬 범위 + 이 거리(m) 안의 적을 친다 (가안)")]
        [SerializeField] private float _holdEngageMargin = 1f;
        [Tooltip("보호: 지킬 대상의 이 반경(m) 안에 적이 있으면 친다 (가안)")]
        [SerializeField] private float _guardEngageRadius = 4f;
        [Tooltip("보호: 적이 없을 때 지킬 대상에서 떨어져 서는 거리 (m) (가안)")]
        [SerializeField] private float _guardDistance = 2f;

        [Header("곁에 남기 (플레이어 위험)")]
        [Tooltip("플레이어 주변 적 수를 세는 반경 (m) (가안)")]
        [SerializeField] private float _stayThreatRadius = 3f;
        [Tooltip("플레이어 주변 적이 이 수 이상이면 한 명이 곁에 남는다 (가안)")]
        [SerializeField] private int _stayMinEnemies = 3;
        [Tooltip("행동 핑이 플레이어에서 이 거리(m) 이상 떨어져 있을 때만 곁에 남는다 (가안)")]
        [SerializeField] private float _stayPingDistance = 6f;

        [Header("원거리 사격 위치")]
        [Tooltip("사격 위치가 대상에서 교전 거리 + 이 거리(m)보다 멀어지면 다시 고른다 (가안)")]
        [SerializeField] private float _firingSpotDrift = 2f;
        [Tooltip("사격 위치를 다시 고르는 간격 (초) (가안)")]
        [SerializeField] private float _firingSpotRepickSeconds = 1f;
        [Tooltip("다른 원거리 동료의 사격 위치와 이 거리(m) 안이면 겹친다고 본다 (가안)")]
        [SerializeField] private float _firingSpotSpacing = 2f;
        [Tooltip("적이 이 거리(m) 안으로 붙으면 뒤로 물러난다 (\"조심해\" 거리 추가) (가안)")]
        [SerializeField] private float _rangedMinDistance = 3f;
        [Tooltip("적이 붙었을 때 한 번에 물러나는 거리 (m) (가안)")]
        [SerializeField] private float _rangedBackStep = 3f;

        [Header("따라가기 대형")]
        [Tooltip("플레이어 옆으로 서는 거리 (m). 동료 순서대로 왼쪽·오른쪽 (가안)")]
        [SerializeField] private float _followSideOffset = 1.6f;
        [Tooltip("원거리 동료가 플레이어 뒤로 서는 거리 (m) (가안)")]
        [SerializeField] private float _followBackRanged = 2f;
        [Tooltip("근접 동료가 플레이어 앞으로 서는 거리 (m) (가안)")]
        [SerializeField] private float _followFrontMelee = 0.5f;

        [Header("경고 영역 피하기")]
        [Tooltip("원형 경고: 반경 바깥으로 이만큼(m) 더 나간다 (가안)")]
        [SerializeField] private float _dodgeCircleMargin = 1.5f;
        [Tooltip("직사각형 경고: 반폭 바깥으로 이만큼(m) 더 나간다 (가안)")]
        [SerializeField] private float _dodgeLineMargin = 1.8f;
        [Tooltip("가까운 쪽이 벽이라 반대쪽으로 나갈 때 더 가는 거리 (m) (가안)")]
        [SerializeField] private float _dodgeFarExtra = 1.4f;

        [Header("목적지 위험도·플레이어 대상")]
        [Tooltip("위험도: 이 반경(m) 안의 적을 센다 (가안)")]
        [SerializeField] private float _riskRadius = 4f;
        [Tooltip("위험도: 특수 몬스터는 이 수만큼의 적으로 센다 (가안)")]
        [SerializeField] private float _riskSpecialWeight = 3f;
        [Tooltip("위험도: 적 한 마리의 초당 피해를 최소 이 값으로 센다 (가안)")]
        [SerializeField] private float _riskMinDps = 6f;
        [Tooltip("위험도: 이 시간(초) 동안 받을 피해를 내 체력과 비교한다 (가안)")]
        [SerializeField] private float _riskSeconds = 3f;
        [Tooltip("플레이어가 치는 적으로 볼 플레이어 앞쪽 거리 (m) (가안)")]
        [SerializeField] private float _playerTargetRange = 3f;
        [Tooltip("플레이어 정면과 적 방향의 내적이 이 값 이상이어야 플레이어가 치는 적으로 본다 (가안)")]
        [SerializeField] private float _playerTargetMinDot = 0.2f;

        [Header("이동")]
        [Tooltip("급한 이동(회피 핑·궁극기 자리 잡기)의 이동 속도 배율 (가안)")]
        [SerializeField] private float _urgentSpeedMultiplier = 1.3f;

        [Tooltip("직업별 동료 성격 (기획 정리 3.4·4.5). 체력·이동 속도·피해는 ClassStatsData에서 읽는다")]
        [SerializeField]
        private CompanionClassProfile[] _classProfiles =
        {
            new CompanionClassProfile
            {
                Class = ClassType.Berserker, DisplayName = "Berserker", Tint = new Color(0.85f, 0.35f, 0.3f),
                IsRanged = false, AttackRange = 2f, EngageDistance = 1.6f, AttackInterval = 0.9f, SplashRadius = 0f,
                RiskScale = 0.4f, RetreatHpRatio = 0.15f, EntersCrowd = true, PingScale = new[] { 1.2f, 1.0f, 1.2f, 0.8f },
                AdaptedLine = "뚫고 간다!", StayLine = "여기서 지킬게!",
            },
            new CompanionClassProfile
            {
                Class = ClassType.Crossbow, DisplayName = "Ranger", Tint = new Color(0.3f, 0.75f, 0.35f),
                IsRanged = true, AttackRange = 7.5f, EngageDistance = 5f, AttackInterval = 0.45f, SplashRadius = 0f,
                RiskScale = 1.2f, RetreatHpRatio = 0.3f, EntersCrowd = false, PingScale = new[] { 1.0f, 1.0f, 0.9f, 1.2f },
                AdaptedLine = "밖에서 쏠게!", StayLine = "네 옆에서 쏠게!",
            },
            new CompanionClassProfile
            {
                Class = ClassType.Mage, DisplayName = "Mage", Tint = new Color(0.55f, 0.4f, 0.95f),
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
        public float SkillRangeSlack => _skillRangeSlack;
        public float SkillApproachRatio => _skillApproachRatio;
        public float ThinkInterval => _thinkInterval;
        public float MinCommitSeconds => _minCommitSeconds;
        public float ActionInertia => _actionInertia;
        public float RetreatInertia => _retreatInertia;
        public float CatchUpStopMargin => _catchUpStopMargin;
        public float NearEnemyRadius => _nearEnemyRadius;
        public float CalmRadius => _calmRadius;
        public int RetreatMinEnemies => _retreatMinEnemies;
        public float CautionRetreatHpBonus => _cautionRetreatHpBonus;
        public float ComboTargetHpRatio => _comboTargetHpRatio;
        public float TargetedByRange => _targetedByRange;
        public float AvoidBuffer => _avoidBuffer;
        public float RetreatStep => _retreatStep;
        public float RetreatRepickSeconds => _retreatRepickSeconds;
        public float RetreatThreatRadius => _retreatThreatRadius;
        public float CautionBackoff => _cautionBackoff;
        public float CautionAttackSlow => _cautionAttackSlow;
        public float AlertAttackSlow => _alertAttackSlow;
        public float BetweenRatio => _betweenRatio;
        public float BetweenMaxDistance => _betweenMaxDistance;
        public float BehindDistance => _behindDistance;
        public float BehindSideOffset => _behindSideOffset;
        public float FrontMeleeDistance => _frontMeleeDistance;
        public float HoldEngageMargin => _holdEngageMargin;
        public float GuardEngageRadius => _guardEngageRadius;
        public float GuardDistance => _guardDistance;
        public float StayThreatRadius => _stayThreatRadius;
        public int StayMinEnemies => _stayMinEnemies;
        public float StayPingDistance => _stayPingDistance;
        public float FiringSpotDrift => _firingSpotDrift;
        public float FiringSpotRepickSeconds => _firingSpotRepickSeconds;
        public float FiringSpotSpacing => _firingSpotSpacing;
        public float RangedMinDistance => _rangedMinDistance;
        public float RangedBackStep => _rangedBackStep;
        public float FollowSideOffset => _followSideOffset;
        public float FollowBackRanged => _followBackRanged;
        public float FollowFrontMelee => _followFrontMelee;
        public float DodgeCircleMargin => _dodgeCircleMargin;
        public float DodgeLineMargin => _dodgeLineMargin;
        public float DodgeFarExtra => _dodgeFarExtra;
        public float RiskRadius => _riskRadius;
        public float RiskSpecialWeight => _riskSpecialWeight;
        public float RiskMinDps => _riskMinDps;
        public float RiskSeconds => _riskSeconds;
        public float PlayerTargetRange => _playerTargetRange;
        public float PlayerTargetMinDot => _playerTargetMinDot;
        public float UrgentSpeedMultiplier => _urgentSpeedMultiplier;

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
