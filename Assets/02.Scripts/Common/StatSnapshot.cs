using System;
using System.Collections.Generic;

namespace BoneBreaker
{
    /// <summary>
    /// 적용 중인 특성을 합친 불변 객체. 특성·선택지가 바뀔 때만 새로 만든다.
    /// 인터페이스 컴파일용 자리표시자다. 계산은 JH04-2에서 구현한다.
    /// </summary>
    public sealed class StatSnapshot
    {
        public static readonly StatSnapshot Empty = new StatSnapshot(null);

        public StatSnapshot(IEnumerable<TraitData> activeTraits)
        {
        }

        public float Resolve(SkillSlot slot, string key, float baseValue)
        {
            throw new NotImplementedException("JH04-2에서 구현");
        }

        public bool Flag(SkillSlot slot, string key, bool baseValue)
        {
            return Resolve(slot, key, baseValue ? 1f : 0f) > 0.5f;
        }
    }
}
