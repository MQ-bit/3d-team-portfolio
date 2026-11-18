using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 조건 특성: 지정한 슬롯의 N번째 시전마다 그 시전의 피해가 오른다. 그 시전이 맞힌 적 모두(본 타격·충격파)에게 적용된다.
/// 피해 증가는 추가 타격으로 준다 (공격 코드를 고치지 않고 얹기 위해서다).
/// 예) 광전사 우클릭 추가 특성 "격노의 일격" (네 번째 시전마다 +30%).
/// shortcut: 빗나간 시전은 알 수 없어서(적중 이벤트만 온다) 적을 맞힌 시전만 센다.
/// 기획은 "판정이 발생한 시전"이라 빗나간 시전도 세야 한다. 공격 코드가 시전을 알려 주게 되면(CastStarted) 그것으로 센다.
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Every Nth Cast Bonus", fileName = "TraitFx_")]
public class EveryNthCastBonusTrait : TraitBehaviour
{
    [SerializeField] private SkillSlot _slot = SkillSlot.Heavy;
    [Tooltip("이 횟수째 시전마다 강화한다")]
    [SerializeField, Min(1)] private int _every = 1;
    [Tooltip("피해 증가 비율 (0.3 = +30%)")]
    [SerializeField, Min(0f)] private float _bonusRatio;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Combat != null ? new Binding(this, host) : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly EveryNthCastBonusTrait _trait;
        private readonly TraitHost _host;
        private int _count;
        private int _lastCastId = -1;
        private int _boostedCastId = -1;

        public Binding(EveryNthCastBonusTrait trait, TraitHost host)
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
            if (SkillDamage.IsDealingBonus || report.Info.Slot != _trait._slot || report.Result.FinalAmount <= 0f)
            {
                return;
            }

            if (report.Info.CastId != _lastCastId)
            {
                _lastCastId = report.Info.CastId;
                _count++;
                if (_count >= _trait._every)
                {
                    _count = 0;
                    _boostedCastId = report.Info.CastId;
                }
            }

            if (report.Info.CastId == _boostedCastId && !report.Result.IsKilled)
            {
                SkillDamage.DealBonus(_host.Combat, report, _trait._bonusRatio);
            }
        }
    }
}
