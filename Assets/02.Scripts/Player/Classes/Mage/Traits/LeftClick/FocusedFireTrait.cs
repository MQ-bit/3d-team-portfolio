using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    public sealed class FocusedFireTrait : TraitBehaviour
    {
        [SerializeField, Min(0f)] private float _bonusDamage;

        internal IBoltHitModifier CreateVolley() => new Volley(_bonusDamage);

        public override IDisposable Bind(TraitHost host)
        {
            return host.Owner.TryGetComponent(out MageAttack attack) ? new Binding(attack, this) : null;
        }

        private sealed class Binding : IDisposable
        {
            private readonly MageAttack _attack;
            private readonly FocusedFireTrait _trait;

            public Binding(MageAttack attack, FocusedFireTrait trait)
            {
                _attack = attack;
                _trait = trait;
                _attack.FocusedFire = trait;
            }

            public void Dispose()
            {
                if (_attack != null && _attack.FocusedFire == _trait)
                    _attack.FocusedFire = null;
            }
        }

        private sealed class Volley : IBoltHitModifier
        {
            private const int HitsBeforeBonus = 2;
            private readonly float _bonusDamage;
            private readonly Dictionary<IDamageable, int> _hits = new();

            public Volley(float bonusDamage)
            {
                _bonusDamage = bonusDamage;
            }

            public float BonusDamage(IDamageable target)
            {
                return _hits.TryGetValue(target, out int count) && count == HitsBeforeBonus ? _bonusDamage : 0f;
            }

            public void RecordHit(IDamageable target, DamageResult result)
            {
                if (!result.Accepted)
                    return;

                _hits.TryGetValue(target, out int count);
                _hits[target] = count + 1;
            }
        }
    }
}
