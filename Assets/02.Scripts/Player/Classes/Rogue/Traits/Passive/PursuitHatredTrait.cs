using System;
using BoneBreaker;
using UnityEngine;

/// <summary>추격자의 증오가 활성화된 동안 증오 중첩당 이동 속도 보너스를 바꾼다. 중첩이 있는 동안 발밑 정령 오라가 중첩만큼 진해진다.</summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Pursuit Hatred", fileName = "TraitFx_")]
public sealed class PursuitHatredTrait : TraitBehaviour
{
    // 중첩이 적어도 오라가 보이도록 깔아 두는 최소 세기 (연출 파라미터)
    private const float MinAuraIntensity = 0.35f;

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
            _hatred.StacksChanged += UpdateAura;
            UpdateAura();
        }

        // 중첩이 쌓일수록 진해지는 발밑 정령 오라 (쌍석궁 색)
        private void UpdateAura()
        {
            float ratio = _hatred.MaxStacks > 0 ? (float)_hatred.Stacks / _hatred.MaxStacks : 0f;
            TraitFeedback.SpeedAura(_hatred.gameObject, this, _hatred.Stacks > 0 ? Mathf.Lerp(MinAuraIntensity, 1f, ratio) : 0f);
        }

        public void Dispose()
        {
            if (_hatred != null)
            {
                _hatred.StacksChanged -= UpdateAura;
                _hatred.SetMoveBonusOverride(null);
                TraitFeedback.SpeedAura(_hatred.gameObject, this, 0f);
            }
        }
    }
}
