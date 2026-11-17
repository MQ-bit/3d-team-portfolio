using UnityEngine;

namespace BoneBreaker.Indicators
{
    /// <summary>
    /// 직업별 인디케이터 스타일 묶음. 플레이어 캐릭터는 조종 중이든 동료(AI)든 자기 직업의 고유색으로 범위를 그린다.
    /// 고유색: 광전사 #8B1E3F, 쌍석궁 #00A896, 마법사 #6A0DAD (스킬 VFX와 같은 색).
    /// 직업을 아는 공용 코드(동료 스킬, 파티 공용 기능 등)는 이 에셋을 받아 Get(직업)으로 고른다.
    /// 한 직업 전용 코드는 해당 직업 스타일 에셋(IndicatorStyle_Berserker 등)을 바로 받아도 된다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Class Indicator Styles", fileName = "ClassIndicatorStyles")]
    public sealed class ClassIndicatorStyles : ScriptableObject
    {
        [SerializeField] private IndicatorStyle _berserker;
        [SerializeField] private IndicatorStyle _crossbow;
        [SerializeField] private IndicatorStyle _mage;

        public IndicatorStyle Get(ClassType classType)
        {
            switch (classType)
            {
                case ClassType.Berserker:
                    return _berserker;
                case ClassType.Crossbow:
                    return _crossbow;
                case ClassType.Mage:
                    return _mage;
                default:
                    Debug.LogWarning($"[ClassIndicatorStyles] {classType} 직업 스타일이 없습니다.", this);
                    return null;
            }
        }
    }
}
