using System;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 직업 하나의 자원(마나 같은 오른쪽 구슬) 수치. 최대치·초당 회복량과 스킬 슬롯별 코스트를 한곳에 둔다.
    /// 코스트는 쿨타임을 대신하지 않고 쿨타임과 함께 쓰는 값이다(자원이 모자라면 시전 불가).
    /// 마법사는 마법 구슬(MageOrbMana, SkillData의 OrbCost)을 쓰므로 이 에셋이 필요 없다.
    /// 런타임에 값을 바꾸지 않는다. 임시 보정은 배율·수정자로 다룬다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Resource", fileName = "Resource_")]
    public class ResourceData : ScriptableObject
    {
        [Serializable]
        private struct CostEntry
        {
            public SkillSlot Slot;
            [Tooltip("랭크 순서 (1랭크부터). 길이 1이면 모든 랭크 동일")]
            public float[] Values;
        }

        [SerializeField] private ClassType _classType;
        [SerializeField] private string _displayName = "자원";
        [SerializeField, Min(1f)] private float _max = 100f;
        [Tooltip("초당 회복량")]
        [SerializeField, Min(0f)] private float _regenPerSecond = 5f;
        [Tooltip("스킬 슬롯별 코스트. 목록에 없는 슬롯은 코스트가 없다")]
        [SerializeField] private CostEntry[] _costs;
        [Tooltip("수치의 출처·가안 여부")]
        [SerializeField, TextArea] private string _note;

        public ClassType ClassType => _classType;
        public string DisplayName => _displayName;
        public float Max => _max;
        public float RegenPerSecond => _regenPerSecond;

        /// <summary>슬롯·랭크의 코스트 (없으면 0).</summary>
        public float GetCost(SkillSlot slot, int rank)
        {
            if (_costs == null)
            {
                return 0f;
            }

            foreach (CostEntry entry in _costs)
            {
                if (entry.Slot != slot || entry.Values == null || entry.Values.Length == 0)
                {
                    continue;
                }

                return entry.Values[Mathf.Clamp(rank - 1, 0, entry.Values.Length - 1)];
            }

            return 0f;
        }
    }
}
