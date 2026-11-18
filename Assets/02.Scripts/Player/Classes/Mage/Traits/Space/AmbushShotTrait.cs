using System;
using UnityEngine;

namespace BoneBreaker
{
    internal interface IAmbushShot
    {
        float ConsumeBonus();
    }

    public sealed class AmbushShotTrait : TraitBehaviour
    {
        [SerializeField, Min(0f)] private float _window;
        [SerializeField, Min(0f)] private float _bonusDamage;

        public override IDisposable Bind(TraitHost host)
        {
            return host.Owner.TryGetComponent(out MageAttack attack) && host.Owner.TryGetComponent(out PlayerDodge dodge)
                ? new Binding(host, attack, dodge, this)
                : null;
        }

        private sealed class Binding : IDisposable, IAmbushShot
        {
            private readonly TraitHost _host;
            private readonly MageAttack _attack;
            private readonly PlayerDodge _dodge;
            private readonly AmbushShotTrait _trait;
            private float _expiresAt = float.NegativeInfinity;

            public Binding(TraitHost host, MageAttack attack, PlayerDodge dodge, AmbushShotTrait trait)
            {
                _host = host;
                _attack = attack;
                _dodge = dodge;
                _trait = trait;
                _attack.AmbushShot = this;
                _dodge.Teleported += OnTeleported;
            }

            private void OnTeleported(Vector3 from, Vector3 to)
            {
                _expiresAt = Time.time + _trait._window;
            }

            public float ConsumeBonus()
            {
                if (Time.time >= _expiresAt)
                    return 0f;

                _expiresAt = float.NegativeInfinity;
                _host.Timers.TryProc(_host.Trait, 0f);
                return _trait._bonusDamage;
            }

            public void Dispose()
            {
                if (_dodge != null)
                    _dodge.Teleported -= OnTeleported;
                if (_attack != null && _attack.AmbushShot == this)
                    _attack.AmbushShot = null;
            }
        }
    }
}
