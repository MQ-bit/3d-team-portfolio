using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 특성 하나. 수치만 바꾸는 특성은 Modifiers만 채우고, 조건이 있는 특성은 Behaviour도 연결한다.
    /// Q·E 추가 특성은 ChoiceIndex 0/1 (한 번만 사면 두 선택지가 열린다), 그 외는 -1.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Trait", fileName = "Trait_")]
    public class TraitData : ScriptableObject
    {
        [SerializeField] private ClassType _classType;
        [SerializeField] private SkillSlot _slot;
        [SerializeField] private TraitTier _tier;
        [Tooltip("기본 1, 추가 2, 궁극기 1")]
        [SerializeField] private int _cost = 1;
        [Tooltip("Q·E 추가 특성의 선택지 번호(0 또는 1). 그 외는 -1")]
        [SerializeField] private int _choiceIndex = -1;
        [SerializeField] private string _displayName;
        [SerializeField, TextArea] private string _description;
        [SerializeField] private StatModifier[] _modifiers;
        [Tooltip("조건 특성만. 수치 특성은 비워 둔다")]
        [SerializeField] private TraitBehaviour _behaviour;

        public ClassType ClassType => _classType;
        public SkillSlot Slot => _slot;
        public TraitTier Tier => _tier;
        public int Cost => _cost;
        public int ChoiceIndex => _choiceIndex;
        public string DisplayName => _displayName;
        public string Description => _description;
        public TraitBehaviour Behaviour => _behaviour;

        public IReadOnlyList<StatModifier> Modifiers => _modifiers ?? Array.Empty<StatModifier>();
    }
}
