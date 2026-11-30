using System;
using BoneBreaker;
using BoneBreaker.Enemy;
using UnityEngine;

/// <summary>
/// 조건 특성: 지정한 슬롯의 공격이 특수 몬스터(미니언이 아닌 적)에게 주는 피해가 오른다.
/// 피해 증가는 추가 타격으로 준다 (스킬 코드를 고치지 않고 얹기 위해서다).
/// 예) 쌍석궁 R "죽음의 난사".
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Bonus Vs Special", fileName = "TraitFx_")]
public class BonusVsSpecialTrait : TraitBehaviour
{
    [SerializeField] private SkillSlot _slot = SkillSlot.R;
    [Tooltip("피해 증가 비율 (0.4 = +40%)")]
    [SerializeField, Min(0f)] private float _bonusRatio;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Combat != null ? new Binding(this, host) : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly BonusVsSpecialTrait _trait;
        private readonly TraitHost _host;

        public Binding(BonusVsSpecialTrait trait, TraitHost host)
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
            // IDamageable이 적의 자식 오브젝트에 있어도 찾는다
            if (SkillDamage.IsDealingBonus || report.Info.Slot != _trait._slot || report.Result.IsKilled
                || report.Target is not Component component
                || component.GetComponentInParent<EnemyController>() is not EnemyController enemy
                || enemy.Type == EnemyType.Minion)
            {
                return;
            }

            SkillDamage.DealBonus(_host.Combat, report, _trait._bonusRatio);
            TraitFeedback.Proc(_host, report);
        }
    }
}
