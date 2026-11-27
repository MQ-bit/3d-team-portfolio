using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 조건 특성: 한 슬롯의 공격이 적중하면, 일정 시간 안에 처음 나가는 다른 슬롯의 공격 한 번(시전 하나)의 피해가 오른다.
/// 강화는 중첩되지 않고(다시 적중하면 시간만 새로 센다), 강화된 공격 한 번이 맞힌 적 모두에게 적용된다.
/// 피해 증가는 추가 타격으로 준다 (평타 코드를 고치지 않고 얹기 위해서다. 광폭화의 피해 증가와 같은 방식).
/// 예) 광전사 패시브 추가 특성 "격발하는 투지" (대지 베기 적중 → 2초 안 첫 평타 +20%).
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Empowered Next Attack", fileName = "TraitFx_")]
public class EmpoweredNextAttackTrait : TraitBehaviour
{
    [Tooltip("이 슬롯의 공격이 적중하면 강화가 준비된다")]
    [SerializeField] private SkillSlot _triggerSlot = SkillSlot.Heavy;
    [Tooltip("강화되는 슬롯")]
    [SerializeField] private SkillSlot _empoweredSlot = SkillSlot.Basic;
    [Tooltip("강화가 유지되는 시간(초)")]
    [SerializeField, Min(0f)] private float _windowSeconds;
    [Tooltip("피해 증가 비율 (0.2 = +20%)")]
    [SerializeField, Min(0f)] private float _bonusRatio;
    [Tooltip("강화가 준비된 동안 거는 버프 효과 (무기를 쥔 손에 불씨). 강화된 공격이 나가거나 시간이 지나면 풀린다. 비우면 표시하지 않는다")]
    [SerializeField] private StatusDef _status;

    /// <summary>강화가 유지되는 시간(초). 확인 화면이 기댓값으로 읽는다.</summary>
    public float WindowSeconds => _windowSeconds;

    /// <summary>피해 증가 비율. 확인 화면이 기댓값으로 읽는다.</summary>
    public float BonusRatio => _bonusRatio;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Combat != null ? new Binding(this, host) : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly EmpoweredNextAttackTrait _trait;
        private readonly TraitHost _host;
        private float _armedUntil = float.NegativeInfinity;
        private int _empoweredCastId = -1;

        public Binding(EmpoweredNextAttackTrait trait, TraitHost host)
        {
            _trait = trait;
            _host = host;
            _host.Combat.HitLanded += OnHitLanded;
        }

        public void Dispose()
        {
            _host.Combat.HitLanded -= OnHitLanded;
            TraitFeedback.Unbuff(_host.Owner, _trait._status);
        }

        private void OnHitLanded(HitReport report)
        {
            if (SkillDamage.IsDealingBonus || report.Result.FinalAmount <= 0f)
            {
                return;
            }

            if (report.Info.Slot == _trait._triggerSlot)
            {
                // 강화가 새로 준비될 때만 발밑 펄스로 알린다 (이미 준비된 채 다시 맞히면 시간만 새로 센다)
                if (Time.time > _armedUntil)
                {
                    TraitFeedback.Pulse(_host);
                }

                _armedUntil = Time.time + _trait._windowSeconds;
                TraitFeedback.Buff(_host.Owner, _trait._status, _trait._windowSeconds);
                return;
            }

            if (report.Info.Slot != _trait._empoweredSlot)
            {
                return;
            }

            // 준비된 뒤 처음 맞힌 시전 하나만 강화한다. 그 시전이 맞힌 다른 적에게도 같이 적용한다
            if (report.Info.CastId != _empoweredCastId)
            {
                if (Time.time > _armedUntil)
                {
                    return;
                }

                _empoweredCastId = report.Info.CastId;
                _armedUntil = float.NegativeInfinity;
                TraitFeedback.Unbuff(_host.Owner, _trait._status);
            }

            if (!report.Result.IsKilled)
            {
                SkillDamage.DealBonus(_host.Combat, report, _trait._bonusRatio);
                TraitFeedback.Proc(_host, report);
            }
        }
    }
}
