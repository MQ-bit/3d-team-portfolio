using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 조건 특성: 투지(BerserkerFury)가 최대 중첩인 동안 이동 속도가 오른다.
/// 예) 광전사 패시브 기본 특성 "추격 본능".
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Speed At Max Fury", fileName = "TraitFx_")]
public class SpeedAtMaxFuryTrait : TraitBehaviour
{
    [Tooltip("최대 중첩 동안 이동 속도에 곱하는 배율")]
    [SerializeField, Min(0f)] private float _speedMultiplier = 1f;

    /// <summary>최대 중첩 동안 이동 속도에 곱하는 배율. 확인 화면이 기댓값으로 읽는다.</summary>
    public float SpeedMultiplier => _speedMultiplier;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Owner.TryGetComponent(out BerserkerFury fury) && host.Owner.TryGetComponent(out PlayerMovement movement)
            ? new Binding(this, host.Trait, fury, movement)
            : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly SpeedAtMaxFuryTrait _trait;
        private readonly TraitData _owner;   // 속도 배율의 주인 (특성 에셋). 캐릭터마다 PlayerMovement가 따로라 겹치지 않는다
        private readonly BerserkerFury _fury;
        private readonly PlayerMovement _movement;

        public Binding(SpeedAtMaxFuryTrait trait, TraitData owner, BerserkerFury fury, PlayerMovement movement)
        {
            _trait = trait;
            _owner = owner;
            _fury = fury;
            _movement = movement;
            _fury.StacksChanged += Apply;
            Apply();
        }

        public void Dispose()
        {
            if (_fury != null)
            {
                _fury.StacksChanged -= Apply;
            }

            if (_movement != null)
            {
                _movement.ClearSpeedScale(_owner);
                TraitFeedback.SpeedAura(_movement.gameObject, this, 0f);
            }
        }

        private void Apply()
        {
            bool maxed = _fury.MaxStacks > 0 && _fury.Stacks >= _fury.MaxStacks;
            if (maxed)
            {
                _movement.SetSpeedScale(_owner, _trait._speedMultiplier);
            }
            else
            {
                _movement.ClearSpeedScale(_owner);
            }

            // 이동 속도가 오른 동안 발밑 정령 오라 (광전사 색)
            TraitFeedback.SpeedAura(_movement.gameObject, this, maxed ? 1f : 0f);
        }
    }
}
