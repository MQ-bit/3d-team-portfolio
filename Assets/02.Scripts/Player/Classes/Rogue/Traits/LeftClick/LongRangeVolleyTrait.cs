using System;
using BoneBreaker;
using UnityEngine;

public sealed class LongRangeVolleyTrait : TraitBehaviour
{
    [SerializeField, Min(0f)] private float _rangeMultiplier;
    [SerializeField, Min(0f)] private float _maxHatredRangeMultiplier;

    public float RangeMultiplier(RogueHatred hatred)
    {
        return hatred != null && hatred.IsMaxed ? _maxHatredRangeMultiplier : _rangeMultiplier;
    }

    public override IDisposable Bind(TraitHost host)
    {
        if (!host.Owner.TryGetComponent(out RogueAttack attack))
            return null;

        attack.LongRangeVolley = this;
        return new Binding(attack, this);
    }

    private sealed class Binding : IDisposable
    {
        private readonly RogueAttack _attack;
        private readonly LongRangeVolleyTrait _trait;

        public Binding(RogueAttack attack, LongRangeVolleyTrait trait)
        {
            _attack = attack;
            _trait = trait;
        }

        public void Dispose()
        {
            if (_attack != null && _attack.LongRangeVolley == _trait)
                _attack.LongRangeVolley = null;
        }
    }
}
