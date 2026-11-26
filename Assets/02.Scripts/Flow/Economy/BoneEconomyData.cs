using UnityEngine;
using UnityEngine.Serialization;

namespace BoneBreaker
{
    internal enum BoneUpgrade
    {
        MaxHealth,
        BasicDamage,
        SkillDamage,
        SkillRecovery,
        ResourceRecovery,
        ResourceCapacity
    }

    /// <summary>
    /// 뼈 재화 가격표 (11/23 성장 개편: 레벨·경험치·레벨 피해 성장을 없애고, 적이 떨어뜨리는 뼈를 모아 쓴다).
    /// 누적 획득량에 따라 Q·E·R이 열린다. 보유 뼈는 특성 구매와 동료 구출에 쓴다.
    /// 뼈를 많이 모을수록 적이 강해지고 많이 나온다 (FullDifficultyBones에서 가장 어렵다).
    /// 값은 모두 가안이다. 적이 주는 뼈 양은 ExperienceData(적별 경험치)를 그대로 쓴다.
    /// 에셋: 06.ScriptableObjects/Flow/BoneEconomy
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Bone Economy", fileName = "BoneEconomy")]
    public class BoneEconomyData : ScriptableObject
    {
        [Header("스킬 자동 해금 (누적 획득 뼈)")]
        [SerializeField, Min(0), FormerlySerializedAs("_qCost")] private int _qUnlockBones = 40;
        [SerializeField, Min(0), FormerlySerializedAs("_eCost")] private int _eUnlockBones = 70;
        [SerializeField, Min(0), FormerlySerializedAs("_rCost")] private int _rUnlockBones = 140;

        internal static readonly SkillSlot[] ProgressionSlots = { SkillSlot.Q, SkillSlot.E, SkillSlot.R };

        [Header("특성 (가안, 11/23 칸마다 하나)")]
        [Tooltip("평타·우클릭·회피·Q·E·패시브 칸의 특성을 처음 사는 가격. 산 뒤에는 그 칸 안에서 무료로 바꾼다")]
        [SerializeField, Min(0)] private int _traitCost = 50;
        [Tooltip("궁극기(R) 칸의 특성을 처음 사는 가격")]
        [SerializeField, Min(0)] private int _ultimateTraitCost = 80;

        [Header("능력치 강화 (가안)")]
        [SerializeField, Min(1)] private int _upgradeMaxRank = 5;
        [SerializeField, Min(0)] private int _upgradeFirstCost = 20;
        [SerializeField, Min(0)] private int _upgradeCostStep = 10;
        [SerializeField, Min(0f)] private float _upgradeHealthPerRank = 15f;
        [SerializeField, Min(0f)] private float _upgradeBasicDamagePerRank = 0.05f;
        [SerializeField, Min(0f)] private float _upgradeSkillDamagePerRank = 0.05f;
        [SerializeField, Range(0f, 1f)] private float _upgradeSkillRecoveryPerRank = 0.04f;
        [SerializeField, Min(0f)] private float _upgradeResourceRecoveryPerRank = 0.5f;
        [SerializeField, Min(0f)] private float _upgradeResourceCapacityPerRank = 10f;

        internal int UpgradeMaxRank => _upgradeMaxRank;
        internal int UpgradeCost(int rank) => _upgradeFirstCost + rank * _upgradeCostStep;

        internal float UpgradeBonus(BoneUpgrade upgrade, int rank) => upgrade switch
        {
            BoneUpgrade.MaxHealth => _upgradeHealthPerRank * rank,
            BoneUpgrade.BasicDamage => _upgradeBasicDamagePerRank * rank,
            BoneUpgrade.SkillDamage => _upgradeSkillDamagePerRank * rank,
            BoneUpgrade.SkillRecovery => Mathf.Min(0.9f, _upgradeSkillRecoveryPerRank * rank),
            BoneUpgrade.ResourceRecovery => _upgradeResourceRecoveryPerRank * rank,
            BoneUpgrade.ResourceCapacity => _upgradeResourceCapacityPerRank * rank,
            _ => 0f,
        };

        [Header("동료 구출 (가안)")]
        [Tooltip("구출 순서대로의 가격. 첫 동료, 두 번째 동료 …. 칸이 모자라면 마지막 값")]
        [SerializeField] private int[] _rescueCosts = { 30, 80 };

        [Header("난이도 (가안)")]
        [Tooltip("이번 판에 모은 뼈(쓴 것 포함)가 이만큼이면 적이 가장 강하고 많다 (진행률 1)")]
        [SerializeField, Min(1)] private int _fullDifficultyBones = 600;

        public int FullDifficultyBones => _fullDifficultyBones;

        /// <summary>스킬이 열리는 누적 획득량. 처음부터 열리는 칸은 0.</summary>
        public int GetSkillUnlockThreshold(SkillSlot slot)
        {
            int threshold = slot switch
            {
                SkillSlot.Q => _qUnlockBones,
                SkillSlot.E => _eUnlockBones,
                SkillSlot.R => _rUnlockBones,
                _ => 0
            };
            return Mathf.Max(0, threshold);
        }

        /// <summary>그 칸의 특성을 처음 사는 가격.</summary>
        public int GetTraitCost(SkillSlot slot) => slot == SkillSlot.R ? _ultimateTraitCost : _traitCost;

        /// <summary>rescuedSoFar명을 이미 구한 상태에서 다음 동료를 구하는 가격.</summary>
        public int GetRescueCost(int rescuedSoFar)
        {
            if (_rescueCosts == null || _rescueCosts.Length == 0)
            {
                return 0;
            }

            return _rescueCosts[Mathf.Clamp(rescuedSoFar, 0, _rescueCosts.Length - 1)];
        }

        /// <summary>모은 뼈로 본 난이도 진행률 0~1.</summary>
        public float GetDifficulty(int totalCollected)
        {
            return Mathf.Clamp01((float)totalCollected / _fullDifficultyBones);
        }

        public static bool HasUnlockThreshold(SkillSlot slot) => slot == SkillSlot.Q || slot == SkillSlot.E || slot == SkillSlot.R;
    }
}
