using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 조건 특성: 지정한 슬롯의 공격으로 적을 맞힐 때마다 다른 스킬의 대기시간을 줄인다.
/// 대상 스킬을 한 번 쓸 때마다 줄일 수 있는 합에 상한이 있다 (SkillCooldowns가 시전마다 다시 센다).
/// 예) 쌍석궁 E "복수의 박자" (평타 적중당 E −0.25초, E 한 번에 최대 2초).
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Cooldown On Hit", fileName = "TraitFx_")]
public class CooldownOnHitTrait : TraitBehaviour
{
    [Tooltip("이 슬롯의 적중으로 발동한다")]
    [SerializeField] private SkillSlot _triggerSlot = SkillSlot.Basic;
    [Tooltip("대기시간을 줄일 슬롯")]
    [SerializeField] private SkillSlot _targetSlot = SkillSlot.E;
    [Tooltip("적중 한 번에 줄이는 시간(초)")]
    [SerializeField, Min(0f)] private float _seconds;
    [Tooltip("대상 스킬을 한 번 쓸 때마다 줄일 수 있는 합(초). 0이면 상한 없음")]
    [SerializeField, Min(0f)] private float _capPerCast;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Combat != null && host.Cooldowns != null ? new Binding(this, host) : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly CooldownOnHitTrait _trait;
        private readonly TraitHost _host;
        private readonly string _capKey;

        public Binding(CooldownOnHitTrait trait, TraitHost host)
        {
            _trait = trait;
            _host = host;
            _capKey = trait.name;
            _host.Combat.HitLanded += OnHitLanded;
        }

        public void Dispose()
        {
            _host.Combat.HitLanded -= OnHitLanded;
        }

        private void OnHitLanded(HitReport report)
        {
            if (SkillDamage.IsDealingBonus || report.Info.Slot != _trait._triggerSlot || report.Result.FinalAmount <= 0f)
            {
                return;
            }

            if (_host.Cooldowns.Reduce(_trait._targetSlot, _trait._seconds, _capKey, _trait._capPerCast) > 0f)
            {
                TraitFeedback.Boost(_host, _trait._targetSlot);
            }
        }
    }
}
