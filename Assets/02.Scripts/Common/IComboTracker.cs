using UnityEngine;

namespace BoneBreaker
{
    /// <summary>적에게만 붙는다. 없으면 연계 없음 (JH17에서 구현).</summary>
    public interface IComboTracker
    {
        /// <summary>연계 인정 시간 안에 공격한 서로 다른 인원 수 (1~3)를 돌려준다.</summary>
        int Register(GameObject attacker);
    }
}
