using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 추격자의 증오가 활성화된 동안 증오 중첩당 이동 속도 보너스를 바꾼다.
/// 중첩이 있는 동안 이동 속도 버프 효과(_status)를 걸고, 연출(발밑 반딧불이) 세기를 중첩만큼 진하게 한다.
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Pursuit Hatred", fileName = "TraitFx_")]
public sealed class PursuitHatredTrait : TraitBehaviour
{
    // 중첩이 적어도 오라가 보이도록 깔아 두는 최소 세기 (연출 파라미터)
    private const float MinAuraIntensity = 0.35f;

    [SerializeField, Min(0f)] private float _moveBonusPerStack;
    [Tooltip("중첩이 있는 동안 거는 이동 속도 버프 효과 (연출: 발밑 반딧불이, 중첩만큼 진해짐). 비우면 연출 없음")]
    [SerializeField] private StatusDef _status;

    public float MoveBonusPerStack => _moveBonusPerStack;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Owner.TryGetComponent(out RogueHatred hatred)
            ? new Binding(hatred, _moveBonusPerStack, _status)
            : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly RogueHatred _hatred;
        private readonly StatusDef _status;

        public Binding(RogueHatred hatred, float moveBonusPerStack, StatusDef status)
        {
            _hatred = hatred;
            _status = status;
            _hatred.SetMoveBonusOverride(moveBonusPerStack);
            _hatred.StacksChanged += UpdateBuff;
            UpdateBuff();
        }

        // 중첩이 쌓일수록 진해지는 발밑 정령 오라 (쌍석궁 색)
        private void UpdateBuff()
        {
            if (_hatred.Stacks <= 0)
            {
                TraitFeedback.Unbuff(_hatred.gameObject, _status);
                return;
            }

            float ratio = _hatred.MaxStacks > 0 ? (float)_hatred.Stacks / _hatred.MaxStacks : 0f;
            TraitFeedback.Buff(_hatred.gameObject, _status, 0f, Mathf.Lerp(MinAuraIntensity, 1f, ratio));
        }

        public void Dispose()
        {
            if (_hatred != null)
            {
                _hatred.StacksChanged -= UpdateBuff;
                _hatred.SetMoveBonusOverride(null);
                TraitFeedback.Unbuff(_hatred.gameObject, _status);
            }
        }
    }
}
