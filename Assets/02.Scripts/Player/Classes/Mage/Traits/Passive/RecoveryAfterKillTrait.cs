using System;
using UnityEngine;

namespace BoneBreaker
{
    public sealed class RecoveryAfterKillTrait : TraitBehaviour
    {
        [SerializeField, Range(0f, 1f)] private float _missingHealthRatio;
        [SerializeField, Range(0f, 1f)] private float _maxHealthRatio;
        [SerializeField, Min(0f)] private float _interval;

        public override IDisposable Bind(TraitHost host)
        {
            return host.Health != null && host.Owner.TryGetComponent(out MageMomentum momentum)
                ? new Binding(momentum, host, this)
                : null;
        }

        private sealed class Binding : IDisposable
        {
            private readonly MageMomentum _momentum;
            private readonly TraitHost _host;
            private readonly RecoveryAfterKillTrait _trait;

            public Binding(MageMomentum momentum, TraitHost host, RecoveryAfterKillTrait trait)
            {
                _momentum = momentum;
                _host = host;
                _trait = trait;
                _momentum.Triggered += OnMomentum;
            }

            private void OnMomentum(float reduced)
            {
                IHealth health = _host.Health;
                float amount = Mathf.Min((health.Max - health.Current) * _trait._missingHealthRatio, health.Max * _trait._maxHealthRatio);
                if (health.IsAlive && amount > 0f && _host.Timers.TryProc(_host.Trait, _trait._interval) && health.Heal(amount) > 0f)
                    TraitFeedback.Heal(_host, (Vector3?)null);
            }

            public void Dispose()
            {
                if (_momentum != null)
                    _momentum.Triggered -= OnMomentum;
            }
        }
    }
}
