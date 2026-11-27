using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 우클릭 추가 특성 격노의 일격: 대지 베기 판정이 발생한 N번째 시전마다 그 시전의 피해가 오른다.
/// 시전은 BerserkerAttack.HeavyStruck로 센다: 적을 맞히지 못한(빗나간) 시전도 판정이 발생했으므로 센다.
/// 강화된 시전이 맞힌 적 모두(본 타격·충격파)에게 적용한다. 피해 증가는 추가 타격으로 준다 (공격 코드를 고치지 않고 얹기 위해서다).
/// 수치(몇 번째마다, 증가 비율)는 이 에셋에서 읽는다.
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Every Nth Cast Bonus", fileName = "TraitFx_")]
public class EveryNthCastBonusTrait : TraitBehaviour
{
    [Tooltip("강화되는 슬롯. 시전을 세는 이벤트가 대지 베기(Heavy)에만 있어 Heavy만 쓴다")]
    [SerializeField] private SkillSlot _slot = SkillSlot.Heavy;
    [Tooltip("이 횟수째 시전마다 강화한다")]
    [SerializeField, Min(1)] private int _every = 1;
    [Tooltip("피해 증가 비율 (0.3 = +30%)")]
    [SerializeField, Min(0f)] private float _bonusRatio;

    /// <summary>이 횟수째 시전마다 강화한다. 확인 화면이 카운터와 기댓값으로 읽는다.</summary>
    public int Every => _every;

    /// <summary>피해 증가 비율. 확인 화면이 기댓값으로 읽는다.</summary>
    public float BonusRatio => _bonusRatio;

    public override IDisposable Bind(TraitHost host)
    {
        if (host.Combat == null || _slot != SkillSlot.Heavy || !host.Owner.TryGetComponent(out BerserkerAttack attack))
        {
            Debug.LogWarning("EveryNthCastBonusTrait: 전투 이벤트 또는 BerserkerAttack이 없거나 슬롯이 Heavy가 아니어서 특성을 켜지 않는다.", host.Owner);
            return null;
        }

        return new Binding(this, host, attack);
    }

    private sealed class Binding : IDisposable
    {
        private readonly EveryNthCastBonusTrait _trait;
        private readonly TraitHost _host;
        private readonly BerserkerAttack _attack;
        private int _count;
        private int _boostedCastId = -1;

        public Binding(EveryNthCastBonusTrait trait, TraitHost host, BerserkerAttack attack)
        {
            _trait = trait;
            _host = host;
            _attack = attack;
            _attack.HeavyStruck += OnHeavyStruck;
            _host.Combat.HitLanded += OnHitLanded;
        }

        public void Dispose()
        {
            _attack.HeavyStruck -= OnHeavyStruck;
            _host.Combat.HitLanded -= OnHitLanded;
        }

        // 판정이 발생한 시전마다 센다. 이 이벤트는 피해를 주기 직전에 오므로 같은 시전의 적중보다 먼저다
        private void OnHeavyStruck(int castId)
        {
            _count++;
            if (_count >= _trait._every)
            {
                _count = 0;
                _boostedCastId = castId;
            }
        }

        private void OnHitLanded(HitReport report)
        {
            if (SkillDamage.IsDealingBonus || report.Info.Slot != _trait._slot || report.Result.FinalAmount <= 0f)
            {
                return;
            }

            if (report.Info.CastId == _boostedCastId && !report.Result.IsKilled)
            {
                SkillDamage.DealBonus(_host.Combat, report, _trait._bonusRatio);
                TraitFeedback.Proc(_host, report);
            }
        }
    }
}
