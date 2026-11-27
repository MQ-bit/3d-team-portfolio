using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 조건 특성: 지정한 슬롯의 시전이 시작될 때 상태 이상 한 종류를 해제한다.
/// 예) 광전사 E 기본 특성 "회오리 돌파" (소용돌이 시작에 이동 둔화 해제).
/// shortcut: 기획의 "이동만 제한하는 속박"은 아직 상태 종류(StatusType)에 없어서 둔화만 푼다.
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Cleanse On Cast", fileName = "TraitFx_")]
public class CleanseOnCastTrait : TraitBehaviour
{
    [SerializeField] private SkillSlot _slot = SkillSlot.E;
    [SerializeField] private StatusType _status = StatusType.Slow;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Combat != null && host.Status != null ? new Binding(this, host) : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly CleanseOnCastTrait _trait;
        private readonly TraitHost _host;

        public Binding(CleanseOnCastTrait trait, TraitHost host)
        {
            _trait = trait;
            _host = host;
            _host.Combat.CastStarted += OnCastStarted;
        }

        public void Dispose()
        {
            _host.Combat.CastStarted -= OnCastStarted;
        }

        private void OnCastStarted(SkillCastContext context)
        {
            if (context.Slot == _trait._slot)
            {
                // 실제로 걸려 있던 상태를 풀 때만 사방으로 퍼지는 공기 파동으로 보여 준다
                bool had = _host.Status.Has(_trait._status);
                _host.Status.Remove(_trait._status);
                if (had)
                {
                    TraitFeedback.Whirl(_host);
                }
            }
        }
    }
}
