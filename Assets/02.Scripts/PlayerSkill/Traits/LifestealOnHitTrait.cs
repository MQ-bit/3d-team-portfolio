using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 조건 특성: 지정한 슬롯의 공격으로 실제 준 피해의 일부만큼 회복한다. 한 번의 시전(베기 한 번)으로 회복하는 양에는 상한이 있다.
/// 예) 광전사 좌클릭 기본 특성 "전투 문양".
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Lifesteal On Hit", fileName = "TraitFx_")]
public class LifestealOnHitTrait : TraitBehaviour
{
    [SerializeField] private SkillSlot _slot = SkillSlot.Basic;
    [Tooltip("실제 준 피해 대비 회복 비율")]
    [SerializeField, Min(0f)] private float _rate;
    [Tooltip("한 번의 시전으로 회복하는 양의 상한 (최대 체력 대비 비율)")]
    [SerializeField, Min(0f)] private float _capRatioPerCast;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Combat != null && host.Health != null ? new Binding(this, host) : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly LifestealOnHitTrait _trait;
        private readonly TraitHost _host;
        private int _castId = -1;
        private float _healedThisCast;

        public Binding(LifestealOnHitTrait trait, TraitHost host)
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
            if (report.Info.Slot != _trait._slot || report.Result.AppliedAmount <= 0f)
            {
                return;
            }

            if (report.Info.CastId != _castId)
            {
                _castId = report.Info.CastId;
                _healedThisCast = 0f;
            }

            float cap = _host.Health.Max * _trait._capRatioPerCast;
            float amount = Mathf.Min(report.Result.AppliedAmount * _trait._rate, cap - _healedThisCast);
            if (amount > 0f)
            {
                float healed = _host.Health.Heal(amount);
                _healedThisCast += healed;
                if (healed > 0f)
                {
                    TraitFeedback.Heal(_host, report);
                }
            }
        }
    }
}
