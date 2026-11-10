using UnityEngine;

namespace BoneBreaker
{
    /// <summary>조건 특성(TraitBehaviour)이 쓸 수 있는 것들. 이것만 쓴다.</summary>
    public readonly struct TraitHost
    {
        public readonly GameObject Owner;
        public readonly TraitData Trait;
        public readonly ICombatEvents Combat;
        public readonly IHealth Health;
        public readonly ISkillCooldowns Cooldowns;
        public readonly IStatusReceiver Status;
        public readonly IProcTimers Timers;

        public TraitHost(GameObject owner, TraitData trait, ICombatEvents combat, IHealth health,
                         ISkillCooldowns cooldowns, IStatusReceiver status, IProcTimers timers)
        {
            Owner = owner;
            Trait = trait;
            Combat = combat;
            Health = health;
            Cooldowns = cooldowns;
            Status = status;
            Timers = timers;
        }
    }
}
