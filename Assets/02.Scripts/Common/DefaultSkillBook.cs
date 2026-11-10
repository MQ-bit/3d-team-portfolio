using System;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 프로토타입용 임시 스킬북: 모든 스킬을 해금한 1랭크 상태로 고정한다 (레벨이 생기기 전까지).
    /// JU25에서 실제 SkillBook으로 바꿀 때 이 컴포넌트를 빼면 된다.
    /// </summary>
    public class DefaultSkillBook : MonoBehaviour, ISkillBook
    {
        public bool IsUnlocked(SkillSlot slot)
        {
            return slot != SkillSlot.None;
        }

        public int GetRank(SkillSlot slot)
        {
            return 1;
        }

        /// <summary>이미 모두 해금돼 있으므로 아무것도 바꾸지 않는다.</summary>
        public bool TryLearnFirstSkill(SkillSlot qOrE)
        {
            return false;
        }

        /// <summary>랭크는 1로 고정이다.</summary>
        public bool TryRankUp(SkillSlot slot)
        {
            return false;
        }

        // 값이 바뀌지 않으므로 구독만 받고 호출하지 않는다.
        public event Action Changed
        {
            add { }
            remove { }
        }
    }
}
