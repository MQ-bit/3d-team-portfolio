using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 뼈 재화 가격표 (11/23 성장 개편: 레벨·경험치·레벨 피해 성장을 없애고, 적이 떨어뜨리는 뼈를 모아 쓴다).
    /// 뼈로 하는 것: 스킬 해금(Q·E·R, 처음엔 모두 잠김), 특성 배우기, 동료 구출(감옥 앞에서).
    /// 뼈를 많이 모을수록 적이 강해지고 많이 나온다 (FullDifficultyBones에서 가장 어렵다).
    /// 값은 모두 가안이다. 적이 주는 뼈 양은 ExperienceData(적별 경험치)를 그대로 쓴다.
    /// 에셋: 06.ScriptableObjects/Flow/BoneEconomy
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Bone Economy", fileName = "BoneEconomy")]
    public class BoneEconomyData : ScriptableObject
    {
        [Header("스킬 해금 (가안)")]
        [SerializeField, Min(0)] private int _qCost = 40;
        [SerializeField, Min(0)] private int _eCost = 70;
        [SerializeField, Min(0)] private int _rCost = 140;

        [Header("특성 (가안)")]
        [Tooltip("기본 특성 (스킬마다 첫 단계)")]
        [SerializeField, Min(0)] private int _basicTraitCost = 30;
        [Tooltip("추가 특성 (Q·E는 둘 중 하나)")]
        [SerializeField, Min(0)] private int _extraTraitCost = 60;
        [Tooltip("궁극기(R) 특성")]
        [SerializeField, Min(0)] private int _ultimateTraitCost = 50;

        [Header("동료 구출 (가안)")]
        [Tooltip("구출 순서대로의 가격. 첫 동료, 두 번째 동료 …. 칸이 모자라면 마지막 값")]
        [SerializeField] private int[] _rescueCosts = { 30, 80 };

        [Header("난이도 (가안)")]
        [Tooltip("이번 판에 모은 뼈(쓴 것 포함)가 이만큼이면 적이 가장 강하고 많다 (진행률 1)")]
        [SerializeField, Min(1)] private int _fullDifficultyBones = 600;

        public int FullDifficultyBones => _fullDifficultyBones;

        /// <summary>Q·E·R 해금 가격. 그 밖의 칸은 처음부터 열려 있어 0.</summary>
        public int GetSkillCost(SkillSlot slot)
        {
            return slot switch
            {
                SkillSlot.Q => _qCost,
                SkillSlot.E => _eCost,
                SkillSlot.R => _rCost,
                _ => 0
            };
        }

        public int GetTraitCost(TraitTier tier)
        {
            return tier switch
            {
                TraitTier.Basic => _basicTraitCost,
                TraitTier.Extra => _extraTraitCost,
                _ => _ultimateTraitCost
            };
        }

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

        /// <summary>스킬 칸이 뼈로 사서 여는 칸인지 (Q·E·R).</summary>
        public static bool IsPurchasable(SkillSlot slot) => slot == SkillSlot.Q || slot == SkillSlot.E || slot == SkillSlot.R;
    }
}
