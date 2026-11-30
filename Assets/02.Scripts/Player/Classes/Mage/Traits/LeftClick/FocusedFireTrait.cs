using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    public sealed class FocusedFireTrait : TraitBehaviour
    {
        [SerializeField, Min(0f)] private float _bonusDamage;

        internal IBoltHitModifier CreateVolley(GameObject owner) => new Volley(_bonusDamage, owner);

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
            private readonly GameObject _owner;
            private readonly Dictionary<IDamageable, int> _hits = new();

            public Volley(float bonusDamage, GameObject owner)
            {
                _bonusDamage = bonusDamage;
                _owner = owner;
            }

            public float BonusDamage(IDamageable target)
            {
                if (!_hits.TryGetValue(target, out int count) || count != HitsBeforeBonus)
                    return 0f;
                // 세 번째 탄이 같은 적을 맞히는 순간: 그 적 몸에 강화 섬광
                TraitFeedback.Proc(_owner, SkillTargeting.GetCenter(target));
                return _bonusDamage;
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
