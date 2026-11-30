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

    private static int _bonusDepth;

    /// <summary>
    /// 지금 추가 타격(DealBonus)을 처리하는 중인지. 추가 타격도 HitLanded를 올리므로,
    /// 피해를 얹는 쪽(광폭화, 특성)은 이 값이 true면 무시해서 추가 타격이 다시 추가 타격을 부르지 않게 한다.
    /// </summary>
    public static bool IsDealingBonus => _bonusDepth > 0;

    /// <summary>
    /// 방금 맞힌 타격(source)이 실제로 준 피해의 ratio만큼을 같은 대상에게 추가 타격으로 한 번 더 준다.
    /// 공격 코드를 고치지 않고 피해 증가를 얹을 때 쓴다 (광폭화, 특성). 종류·슬롯·시전(CastId)은 원래 타격을 따른다.
    /// </summary>
    public static DamageResult DealBonus(ICombatEvents combat, in HitReport source, float ratio)
    {
        if (combat == null || ratio <= 0f || source.Result.FinalAmount <= 0f)
        {
            return DamageResult.Rejected;
        }

        var info = new DamageInfo(source.Result.FinalAmount * ratio, source.Info.Attacker, source.Info.AttackerTeam,
                                  source.Info.HitPoint, source.Info.Kind, source.Info.Slot, AttackIds.Next(), source.Info.CastId);
        _bonusDepth++;
        try
        {
            return combat.Deal(source.Target, in info);
        }
        finally
        {
            _bonusDepth--;
        }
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

    /// <summary>
    /// 대상에게 IStatusReceiver가 있으면 넘어뜨린다 (seconds 동안 누워 있다가 일어난다).
    /// 적은 source 쪽을 보고 뒤로 넘어진다: 폭발처럼 시전자와 다른 곳에서 터지면 그 자리의 오브젝트를 넘긴다 (비우면 시전자).
    /// 넘어짐 면역(Brute)이나 지금 끊길 수 없는 상태(공격 판정 뒤 등)면 적이 받지 않는다.
    /// 밀어내기와 같이 쓰면 밀어내기(Displace)를 먼저 건다: 넘어진 적은 밀리지 않는다.
    /// </summary>
    public static void ApplyKnockdown(in SkillCastContext context, IDamageable target, float seconds, GameObject source = null)
    {
        if (seconds <= 0f || !target.IsAlive || target is not Component component
            || !component.TryGetComponent(out IStatusReceiver receiver))
        {
            return;
        }

        receiver.Apply(new StatusEffect(StatusType.Knockdown, seconds, 0f, source != null ? source : context.Caster, context.Skill));
    }
}
