using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 인터페이스 컴파일용 최소 구현. 이름·아이콘·이펙트 같은 나머지 필드는 JH04-2(GameEvents·SO 클래스 코드 반영)에서 채운다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Skill", fileName = "Skill_")]
    public class SkillData : ScriptableObject
    {
        [SerializeField] private SkillSlot _slot;
        [SerializeField] private int _maxRank = 1;
        /// <summary>슬롯 전체 쿨타임 감소 상한 (0 = 제한 없음). 메이지 Q 2초.</summary>
        [SerializeField] private float _maxReductionPerCast;
        /// <summary>이름 붙은 수치 (피해, 쿨타임, 사거리, 반경 …). 랭크별 값을 가질 수 있다.</summary>
        [SerializeField] private StatEntry[] _stats;

        public SkillSlot Slot => _slot;
        public int MaxRank => _maxRank;
        public float MaxReductionPerCast => _maxReductionPerCast;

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
    }
}
