using System;
using BoneBreaker;
using UnityEngine;

public sealed class FreeShotTrait : TraitBehaviour
{
    [SerializeField, Min(1)] private int _stacksPerTarget;
    [SerializeField, Min(1)] private int _maxStacksPerAttack;

    public int StacksPerTarget => _stacksPerTarget;
    public int MaxStacksPerAttack => _maxStacksPerAttack;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Owner.TryGetComponent(out RogueHatred hatred) ? new Binding(hatred, this) : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly RogueHatred _hatred;
        private readonly FreeShotTrait _trait;

        public Binding(RogueHatred hatred, FreeShotTrait trait)
        {
            _hatred = hatred;
            _trait = trait;
            _hatred.FreeShot = trait;
        }

        public void Dispose()
        {
            if (_hatred != null && _hatred.FreeShot == _trait)
                _hatred.FreeShot = null;
        }
    }
}
