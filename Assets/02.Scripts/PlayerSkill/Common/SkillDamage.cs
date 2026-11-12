using BoneBreaker;
using UnityEngine;

/// <summary>
/// 스킬 피해·상태 이상 적용. 피해는 시전자의 ICombatEvents.Deal을 거쳐서 특성이 HitLanded를 받을 수 있게 한다.
/// </summary>
public static class SkillDamage
{
    /// <summary>판정 한 건(새 AttackId)으로 피해를 준다. 피해량에 context.DamageScale을 곱한다.</summary>
    public static DamageResult Deal(in SkillCastContext context, IDamageable target, float amount, DamageKind kind)
    {
        if (target == null)
        {
            return DamageResult.Rejected;
        }

        Vector3 hitPoint = target is Component component ? component.transform.position : context.AimPoint;
        var info = new DamageInfo(amount * context.DamageScale, context.Caster, SkillTargeting.GetTeam(context.Caster),
                                  hitPoint, kind, context.Slot, AttackIds.Next(), context.CastId);

        return context.Caster != null && context.Caster.TryGetComponent(out ICombatEvents combatEvents)
            ? combatEvents.Deal(target, in info)
            : target.TakeDamage(in info);
    }

    /// <summary>대상에게 IStatusReceiver가 있으면 경직을 건다.</summary>
    public static void ApplyStagger(in SkillCastContext context, IDamageable target, float seconds)
    {
        if (seconds <= 0f || target is not Component component
                          || !component.TryGetComponent(out IStatusReceiver receiver))
        {
            return;
        }

        receiver.Apply(new StatusEffect(StatusType.Stagger, seconds, 0f, context.Caster, context.Skill));
    }
}
