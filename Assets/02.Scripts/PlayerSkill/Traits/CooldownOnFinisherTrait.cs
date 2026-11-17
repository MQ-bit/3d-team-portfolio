using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 조건 특성: 콤보의 마지막 타격이 적에게 명중하면 다른 스킬의 남은 대기시간을 줄인다. 여러 적을 맞혀도 한 타에 한 번만 발동한다.
/// 예) 광전사 좌클릭 추가 특성 "난전 가속" (Q −0.5초).
/// shortcut: 피해 정보(DamageInfo)에 콤보 번호가 없어서, 타격의 기본 피해가 마지막 타의 데이터 값 이상이면 마지막 타로 본다.
/// 마지막 타의 피해가 앞선 타보다 충분히 클 때만 맞는다. 평타 코드가 콤보 번호를 알려 주게 되면 그 값으로 바꾼다.
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Cooldown On Finisher", fileName = "TraitFx_")]
public class CooldownOnFinisherTrait : TraitBehaviour
{
    // 부동소수점 오차 여유 (판정 여유값)
    private const float AmountTolerance = 0.999f;

    [SerializeField] private SkillSlot _comboSlot = SkillSlot.Basic;
    [Tooltip("콤보의 마지막 타 번호 (SkillData의 Damage에서 이 번째 값을 마지막 타의 피해로 읽는다)")]
    [SerializeField, Min(1)] private int _finisherIndex = 1;
    [Tooltip("대기시간을 줄일 슬롯")]
    [SerializeField] private SkillSlot _targetSlot = SkillSlot.Q;
    [Tooltip("줄이는 시간(초)")]
    [SerializeField, Min(0f)] private float _seconds;

    public override IDisposable Bind(TraitHost host)
    {
        if (host.Combat == null || host.Cooldowns == null || !host.Owner.TryGetComponent(out PlayerMovement movement)
            || movement.ClassStats == null)
        {
            return null;
        }

        SkillData combo = movement.ClassStats.GetSkill(_comboSlot);
        return combo != null ? new Binding(this, host, combo.Get(Stat.Damage, _finisherIndex)) : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly CooldownOnFinisherTrait _trait;
        private readonly TraitHost _host;
        private readonly float _finisherDamage;
        private int _castId = -1;

        public Binding(CooldownOnFinisherTrait trait, TraitHost host, float finisherDamage)
        {
            _trait = trait;
            _host = host;
            _finisherDamage = finisherDamage;
            _host.Combat.HitLanded += OnHitLanded;
        }

        public void Dispose()
        {
            _host.Combat.HitLanded -= OnHitLanded;
        }

        private void OnHitLanded(HitReport report)
        {
            // 추가 타격(광폭화·특성 보너스)은 원래 타격보다 피해가 작아 걸러지지만, 같은 타에 두 번 세지 않게 먼저 거른다
            if (SkillDamage.IsDealingBonus || report.Info.Slot != _trait._comboSlot || report.Info.CastId == _castId
                || report.Result.FinalAmount <= 0f || report.Info.Amount < _finisherDamage * AmountTolerance)
            {
                return;
            }

            _castId = report.Info.CastId;
            _host.Cooldowns.Reduce(_trait._targetSlot, _trait._seconds);
        }
    }
}
