using System;
using System.Collections.Generic;

namespace BoneBreaker
{
    /// <summary>
    /// 켜진 특성의 효과를 적용한다. 캐릭터마다 하나 (TraitRunner 컴포넌트가 구현, JH04-2).
    /// 특성 구매 화면(ITraitBook)이 없어도 인스펙터 목록으로 특성을 켜서 효과를 확인할 수 있다.
    /// </summary>
    public interface ITraitRunner
    {
        StatSnapshot Stats { get; }
        /// <summary>캐시된 목록. 매 시전마다 새로 만들지 않는다.</summary>
        IReadOnlyList<TraitData> GetActiveTraits(SkillSlot slot);
        /// <summary>Modifier를 합산에 넣고 Behaviour가 있으면 Bind한다.</summary>
        void Activate(TraitData trait);
        /// <summary>Dispose하고 합산에서 뺀다.</summary>
        void Deactivate(TraitData trait);
        event Action Changed;
    }
}
