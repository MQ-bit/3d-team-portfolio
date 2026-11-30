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
        // 11/28: 단계당 효과를 모두 1.5배로 올렸다 (가안)
        // 11/27: 단계 상한을 없앴다 (레벨업 보상으로 계속 올릴 수 있다). 스킬 대기 감소만 Bonus에서 0.9로 막는다
        [Tooltip("가안. 단계당 최대 체력 +")]
        [SerializeField, Min(0f)] private float _healthPerRank = 22.5f;
        [Tooltip("가안. 단계당 평타·강공격 피해 배율 + (0.075 = +7.5%)")]
        [SerializeField, Min(0f)] private float _basicDamagePerRank = 0.075f;
        [Tooltip("가안. 단계당 Q·E·R 피해 배율 +")]
        [SerializeField, Min(0f)] private float _skillDamagePerRank = 0.075f;
        [Tooltip("가안. 단계당 스킬 대기(메이지는 구체 충전) 시간 감소 비율 (최대 0.9)")]
        [SerializeField, Range(0f, 1f)] private float _skillRecoveryPerRank = 0.06f;
        [Tooltip("가안. 단계당 직업 자원 초당 회복 +")]
        [SerializeField, Min(0f)] private float _resourceRecoveryPerRank = 0.75f;
        [Tooltip("가안. 단계당 직업 자원 최대치 +")]
        [SerializeField, Min(0f)] private float _resourceCapacityPerRank = 15f;

        [Header("연출")]
        [Tooltip("최대 체력·최대 자원 증강으로 회복될 때 빛 알갱이 재질 (가산 광원 재질, 예: 04.Art/Effects/BoltGlowAdd). 비우면 연출 없음")]
        [SerializeField] private Material _recoveryGlowMaterial;

        public Material RecoveryGlowMaterial => _recoveryGlowMaterial;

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
