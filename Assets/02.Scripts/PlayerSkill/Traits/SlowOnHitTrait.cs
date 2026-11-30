using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 조건 특성: 지정한 슬롯의 공격에 맞은 적에게 둔화를 건다. 다시 맞히면 시간이 갱신된다.
/// 예) 쌍석궁 E "엄호 사격", 메이지 Q "결박의 조각"(중독의 구슬 조각에 맞으면 둔화).
/// 특수 몬스터의 둔화 면역·내성은 받는 쪽(IStatusFilter)이 정한다.
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Slow On Hit", fileName = "TraitFx_")]
public class SlowOnHitTrait : TraitBehaviour
{
    [SerializeField] private SkillSlot _slot = SkillSlot.E;
    [Tooltip("둔화 시간(초). 경직 뒤에 이어지게 하려면 경직 시간을 더해서 넣는다")]
    [SerializeField, Min(0f)] private float _seconds;
    [Tooltip("이동 속도 감소 비율 (0.25 = 25% 감소)")]
    [SerializeField, Range(0f, 1f)] private float _slowRatio;
    [Tooltip("걸 둔화 효과 (종류가 Slow인 StatusDef). 특성마다 다른 연출을 붙인다. 비우면 공용 둔화로 건다")]
    [SerializeField] private StatusDef _status;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Combat != null ? new Binding(this, host) : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly SlowOnHitTrait _trait;
        private readonly TraitHost _host;

        public Binding(SlowOnHitTrait trait, TraitHost host)
        {
            _trait = trait;
            _host = host;
            _host.Combat.HitLanded += OnHitLanded;
        }

        public void Dispose()
        {
            _host.Combat.HitLanded -= OnHitLanded;
        }

        private void OnHitLanded(HitReport report)
        {
            if (report.Info.Slot != _trait._slot || report.Result.IsKilled || report.Target is not Component component
                || !component.TryGetComponent(out IStatusReceiver receiver))
            {
                return;
            }

            float multiplier = 1f - _trait._slowRatio;
            receiver.Apply(_trait._status != null
                ? new StatusEffect(_trait._status, _trait._seconds, _host.Owner, multiplier)
                : new StatusEffect(StatusType.Slow, _trait._seconds, multiplier, _host.Owner));
        }
    }
}
