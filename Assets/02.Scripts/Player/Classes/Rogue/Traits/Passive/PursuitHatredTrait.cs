using System;
using BoneBreaker;
using UnityEngine;

/// <summary>추격자의 증오가 활성화된 동안 증오 중첩당 이동 속도 보너스를 바꾼다.</summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Pursuit Hatred", fileName = "TraitFx_")]
public sealed class PursuitHatredTrait : TraitBehaviour
{
    [SerializeField, Min(0f)] private float _moveBonusPerStack;

    public float MoveBonusPerStack => _moveBonusPerStack;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Owner.TryGetComponent(out RogueHatred hatred)
            ? new Binding(hatred, _moveBonusPerStack)
            : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly RogueHatred _hatred;

        public Binding(RogueHatred hatred, float moveBonusPerStack)
        {
            _hatred = hatred;
            _hatred.SetMoveBonusOverride(moveBonusPerStack);
        }

        public void Dispose()
        {
            if (_hatred != null)
                _hatred.SetMoveBonusOverride(null);
        }
    }
}
