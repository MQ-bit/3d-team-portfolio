using System;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 조건이 있는 특성("~할 때 ~한다")의 효과. 수치만 바꾸는 특성은 StatModifier로 충분하므로 만들지 않는다.
    /// 구독은 Bind에서 하고, 돌려준 객체의 Dispose에서 해제한다. 발동 간격은 host.Timers로 관리한다.
    /// </summary>
    public abstract class TraitBehaviour : ScriptableObject
    {
        public abstract IDisposable Bind(TraitHost host);
    }
}
