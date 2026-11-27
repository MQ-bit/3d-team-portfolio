using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 조건 특성: 투지(BerserkerFury)가 최대 중첩인 동안 이동 속도가 오른다.
/// 예) 광전사 패시브 기본 특성 "추격 본능".
/// 이동 속도는 PlayerMovement 배율로 걸고, 같은 동안 이동 속도 버프 효과(_status)를 걸어 연출(발밑 반딧불이)과 버프 목록에 올린다.
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Speed At Max Fury", fileName = "TraitFx_")]
public class SpeedAtMaxFuryTrait : TraitBehaviour
{
    [Tooltip("최대 중첩 동안 이동 속도에 곱하는 배율")]
    [SerializeField, Min(0f)] private float _speedMultiplier = 1f;
    [Tooltip("최대 중첩 동안 거는 이동 속도 버프 효과 (연출: 발밑 반딧불이). 비우면 연출 없음")]
    [SerializeField] private StatusDef _status;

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
                TraitFeedback.Unbuff(_movement.gameObject, _trait._status);
            }
        }

        private void Apply()
        {
            bool maxed = _fury.MaxStacks > 0 && _fury.Stacks >= _fury.MaxStacks;
            if (maxed)
            {
                _movement.SetSpeedScale(_owner, _trait._speedMultiplier);
                TraitFeedback.Buff(_movement.gameObject, _trait._status, 0f);
            }
            else
            {
                _movement.ClearSpeedScale(_owner);
                TraitFeedback.Unbuff(_movement.gameObject, _trait._status);
            }
        }
    }
}
