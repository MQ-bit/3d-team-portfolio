using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 E 소용돌이: Duration 동안 TickInterval마다 주변 Radius 안의 적에게 틱 피해를 주며 이동할 수 있다 (MoveSpeedMul).
/// 준 피해의 LifestealRate만큼 회복하고, 시전 한 번의 회복량은 최대 체력 × LifestealCap까지다.
/// </summary>
public class WhirlwindSkill : ChannelSkillBehaviour
{
    private readonly List<IDamageable> _targets = new();
    private float _healedThisCast;

    protected override void OnChannelStarted(in SkillCastContext context)
    {
        _healedThisCast = 0f;
        // TODO: 회전 애니메이션 재생 (컨트롤러에 스킬 상태 추가 후)
    }

    protected override void OnTick(in SkillCastContext context, int tickIndex)
    {
        float tickDamage = context.Value(SkillKeys.TickDamage);
        float appliedTotal = 0f;

        SkillTargeting.FindEnemies(gameObject, transform.position, context.Value(SkillKeys.Radius), _targets);
        foreach (IDamageable target in _targets)
        {
            DamageResult result = SkillDamage.Deal(context, target, tickDamage, DamageKind.SkillTick);
            appliedTotal += result.AppliedAmount;
        }

        Lifesteal(context, appliedTotal);
    }

    private void Lifesteal(in SkillCastContext context, float appliedDamage)
    {
        if (Health == null || appliedDamage <= 0f)
        {
            return;
        }

        float cap = Health.Max * context.Value(SkillKeys.LifestealCap);
        float amount = Mathf.Min(appliedDamage * context.Value(SkillKeys.LifestealRate), cap - _healedThisCast);
        if (amount > 0f)
        {
            _healedThisCast += Health.Heal(amount);
        }
    }
}
