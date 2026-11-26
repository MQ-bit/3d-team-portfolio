using System;
using BoneBreaker;
using UnityEngine;

public sealed class FinishingShotTrait : TraitBehaviour
{
    [SerializeField, Min(0f)] private float _interval;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Combat != null && host.Cooldowns != null && host.Timers != null
            ? new Binding(this, host)
            : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly FinishingShotTrait _trait;
        private readonly TraitHost _host;

        public Binding(FinishingShotTrait trait, TraitHost host)
        {
            _trait = trait;
            _host = host;
            _host.Combat.HitLanded += OnHitLanded;
        }

        public void Dispose()
        {
            _host.Combat.HitLanded -= OnHitLanded;
        }

        private void OnHitLanded(HitReport report)
        {
            if (report.Info.Slot != SkillSlot.Q || report.Info.Attacker != _host.Owner ||
                !report.Result.IsKilled || SkillDamage.IsDealingBonus || _host.Cooldowns.GetRemaining(SkillSlot.Dodge) <= 0f)
            {
                return;
            }

            if (_host.Timers.TryProc(_host.Trait, _trait._interval))
            {
                _host.Cooldowns.ResetCooldown(SkillSlot.Dodge);
                TraitFeedback.Boost(_host, SkillSlot.Dodge);
            }
        }
    }
}
