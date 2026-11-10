using UnityEngine;

namespace BoneBreaker
{
    public readonly struct PartyMember
    {
        public readonly GameObject Object;
        public readonly ClassType Class;
        public readonly bool IsPlayer;
        public readonly IHealth Health;
        public readonly IStatusReceiver Status;
        /// <summary>플레이어만. 동료는 null.</summary>
        public readonly ILeveling Leveling;

        public PartyMember(GameObject obj, ClassType classType, bool isPlayer, IHealth health,
                           IStatusReceiver status, ILeveling leveling = null)
        {
            Object = obj;
            Class = classType;
            IsPlayer = isPlayer;
            Health = health;
            Status = status;
            Leveling = leveling;
        }
    }
}
