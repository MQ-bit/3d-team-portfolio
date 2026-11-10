using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 스킬 하나의 수치. 이름 붙은 수치(StatEntry)에 피해·쿨타임·사거리 등을 넣고, 랭크별 값은 Values 배열로 둔다.
    /// 평타는 콤보 번호 순서로 Values를 쓴다. 런타임에 값을 바꾸지 않는다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Skill", fileName = "Skill_")]
    public class SkillData : ScriptableObject
    {
        [SerializeField] private string _displayName;
        [SerializeField] private Sprite _icon;
        [SerializeField] private ClassType _classType;
        [SerializeField] private SkillSlot _slot;
        [SerializeField] private int _maxRank = 1;
        [Tooltip("슬롯 전체 쿨타임 감소 상한 (0 = 제한 없음). 메이지 Q 2초")]
        [SerializeField] private float _maxReductionPerCast;
        [Tooltip("이름 붙은 수치: Damage, Cooldown, Range, Radius, Windup … 랭크별 값은 Values 배열에")]
        [SerializeField] private StatEntry[] _stats;
        [SerializeField] private GameObject _effectPrefab;

        public string DisplayName => _displayName;
        public Sprite Icon => _icon;
        public ClassType ClassType => _classType;
        public SkillSlot Slot => _slot;
        public int MaxRank => _maxRank;
        public float MaxReductionPerCast => _maxReductionPerCast;
        public GameObject EffectPrefab => _effectPrefab;

        /// <summary>key의 rank 값을 돌려준다 (Values 길이가 1이면 모든 랭크 동일). 없으면 fallback.</summary>
        public float Get(string key, int rank, float fallback = 0f)
        {
            if (_stats == null)
            {
                return fallback;
            }

            foreach (StatEntry entry in _stats)
            {
                if (entry.Key != key || entry.Values == null || entry.Values.Length == 0)
                {
                    continue;
                }

                int index = Mathf.Clamp(rank - 1, 0, entry.Values.Length - 1);
                return entry.Values[index];
            }

            return fallback;
        }

        public bool Has(string key)
        {
            if (_stats == null)
            {
                return false;
            }

            foreach (StatEntry entry in _stats)
            {
                if (entry.Key == key)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
