using System;
using BoneBreaker;
using UnityEngine;

public sealed class RapidBoltTrait : TraitBehaviour
{
    [SerializeField, Min(0f)] private float _reduction;
    [SerializeField, Min(0f)] private float _interval;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Combat != null && host.Cooldowns != null && host.Timers != null
            ? new Binding(this, host)
            : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly RapidBoltTrait _trait;
        private readonly TraitHost _host;

        public Binding(RapidBoltTrait trait, TraitHost host)
        {
            _trait = trait;
            _host = host;
            _host.Combat.CastEnded += OnCastEnded;
        }

        public void Dispose()
        {
            _host.Combat.CastEnded -= OnCastEnded;
        }

        private void OnCastEnded(SkillCastContext cast)
        {
            if (cast.Slot != SkillSlot.Dodge || _trait._reduction <= 0f ||
                _host.Cooldowns.GetRemaining(SkillSlot.Q) <= 0f)
            {
                return;
            }

            if (_host.Timers.TryProc(_host.Trait, _trait._interval) && _host.Cooldowns.Reduce(SkillSlot.Q, _trait._reduction) > 0f)
                TraitFeedback.Boost(_host, SkillSlot.Q);
        }
    }
}
