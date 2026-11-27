using System;
using UnityEngine;

namespace BoneBreaker
{
    public sealed class EmergencyEscapeTrait : TraitBehaviour
    {
        [SerializeField, Range(0f, 1f)] private float _threshold;
        [SerializeField, Min(0f)] private float _interval;

        public override IDisposable Bind(TraitHost host)
        {
            return host.Health != null && host.Cooldowns != null ? new Binding(host, this) : null;
        }

        private sealed class Binding : IDisposable
        {
            private readonly TraitHost _host;
            private readonly EmergencyEscapeTrait _trait;

            public Binding(TraitHost host, EmergencyEscapeTrait trait)
            {
                _host = host;
                _trait = trait;
                _host.Health.Damaged += OnDamaged;
            }

            private void OnDamaged(DamageInfo info, DamageResult result)
            {
                if (!result.Accepted || result.IsKilled || !_host.Health.IsAlive || info.Attacker == null || info.AttackerTeam != Team.Enemy ||
                    result.AppliedAmount < _host.Health.Max * _trait._threshold || _host.Cooldowns.GetRemaining(SkillSlot.Dodge) <= 0f)
                {
                    return;
                }

                if (_host.Timers.TryProc(_host.Trait, _trait._interval))
                {
                    _host.Cooldowns.ResetCooldown(SkillSlot.Dodge);
                    TraitFeedback.Boost(_host, SkillSlot.Dodge);
                }
            }

            public void Dispose()
            {
                _host.Health.Damaged -= OnDamaged;
            }
        }
    }
}
