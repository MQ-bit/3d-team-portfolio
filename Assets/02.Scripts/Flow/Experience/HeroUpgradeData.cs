using UnityEngine;

namespace BoneBreaker
{
    /// <summary>능력치 강화 종류 (캐릭터 책·증강). 에셋·저장값이 숫자로 남을 수 있으니 뒤에만 추가한다.</summary>
    public enum HeroUpgrade
    {
        MaxHealth,
        BasicDamage,
        SkillDamage,
        SkillRecovery,
        ResourceRecovery,
        ResourceCapacity
    }

    /// <summary>
    /// 능력치 강화 단계당 효과 (11/26, 뼈 경제 SO에서 옮김). 값은 모두 가안.
    /// 단계를 무엇으로 얻는지(증강 선택 등)는 여기서 정하지 않는다. HeroUpgrades.TryAddRanks를 부르는 쪽이 정한다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Hero Upgrade Data", fileName = "HeroUpgradeData")]
    public sealed class HeroUpgradeData : ScriptableObject
    {
        [Tooltip("가안. 종류마다 올릴 수 있는 최대 단계")]
        [SerializeField, Min(1)] private int _maxRank = 5;
        [Tooltip("가안. 단계당 최대 체력 +")]
        [SerializeField, Min(0f)] private float _healthPerRank = 15f;
        [Tooltip("가안. 단계당 평타·강공격 피해 배율 + (0.05 = +5%)")]
        [SerializeField, Min(0f)] private float _basicDamagePerRank = 0.05f;
        [Tooltip("가안. 단계당 Q·E·R 피해 배율 +")]
        [SerializeField, Min(0f)] private float _skillDamagePerRank = 0.05f;
        [Tooltip("가안. 단계당 스킬 대기(메이지는 구체 충전) 시간 감소 비율 (최대 0.9)")]
        [SerializeField, Range(0f, 1f)] private float _skillRecoveryPerRank = 0.04f;
        [Tooltip("가안. 단계당 직업 자원 초당 회복 +")]
        [SerializeField, Min(0f)] private float _resourceRecoveryPerRank = 0.5f;
        [Tooltip("가안. 단계당 직업 자원 최대치 +")]
        [SerializeField, Min(0f)] private float _resourceCapacityPerRank = 10f;

        public int MaxRank => _maxRank;

        /// <summary>rank 단계일 때의 효과량.</summary>
        public float Bonus(HeroUpgrade upgrade, int rank) => upgrade switch
        {
            HeroUpgrade.MaxHealth => _healthPerRank * rank,
            HeroUpgrade.BasicDamage => _basicDamagePerRank * rank,
            HeroUpgrade.SkillDamage => _skillDamagePerRank * rank,
            HeroUpgrade.SkillRecovery => Mathf.Min(0.9f, _skillRecoveryPerRank * rank),
            HeroUpgrade.ResourceRecovery => _resourceRecoveryPerRank * rank,
            HeroUpgrade.ResourceCapacity => _resourceCapacityPerRank * rank,
            _ => 0f,
        };
    }
}
