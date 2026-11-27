using BoneBreaker;
using UnityEngine;

/// <summary>
/// 마법 중독: 마법사 Q(중독의 구슬)가 거는 상태 이상.
/// 적 코드를 건드리지 않으려고 새 상태 종류를 만들지 않고, 공용 상태 종류 Marked에 출처 스킬(SourceSkill = 중독의 구슬 SkillData)을 담아 구분한다.
/// 지속 시간·만료·사망 시 해제는 적의 StatusReceiver가 맡는다. 마법 중독 효과(StatusDef, 종류 Marked)로 걸면
/// 그 효과의 유지 연출(보라 기운, MagicPoisonMark)을 대상의 StatusVfxPresenter가 붙이고 상태가 풀리면 지운다.
/// 다른 마법사 스킬이 중독된 적을 맞히면 상태를 풀고(Consume) 터지는 연출과 추가 피해를 준다 (VenomOrbSkill이 처리).
/// shortcut: Marked를 쓰는 스킬이 지금은 이것뿐이라 TryGet(Marked)의 출처만 본다. 다른 스킬이 Marked를 쓰게 되면 출처별로 따로 찾아야 한다.
/// </summary>
public static class MagicPoison
{
    /// <summary>
    /// target을 seconds 동안 중독시킨다. 걸렸으면 true (이미 걸려 있으면 시간을 새로 고친다).
    /// poisonStatus가 비어 있으면 연출 없는 기본 표식(StatusType.Marked)으로 건다.
    /// </summary>
    public static bool Apply(in SkillCastContext context, IDamageable target, float seconds, StatusDef poisonStatus)
    {
        if (seconds <= 0f || target == null || !target.IsAlive || target is not Component component
            || !component.TryGetComponent(out IStatusReceiver receiver))
        {
            return false;
        }

        receiver.Apply(poisonStatus != null
            ? new StatusEffect(poisonStatus, seconds, context.Caster, 0f, context.Skill)
            : new StatusEffect(StatusType.Marked, seconds, 0f, context.Caster, context.Skill));
        return Has(receiver, context.Skill);
    }

    /// <summary>skill이 건 마법 중독에 걸려 있는지.</summary>
    public static bool IsPoisoned(IDamageable target, SkillData skill)
    {
        return target is Component component && component != null && component.TryGetComponent(out IStatusReceiver receiver)
               && Has(receiver, skill);
    }

    /// <summary>skill이 건 마법 중독을 푼다. 걸려 있었으면 true.</summary>
    public static bool Consume(IDamageable target, SkillData skill)
    {
        if (target is not Component component || component == null || !component.TryGetComponent(out IStatusReceiver receiver)
            || !Has(receiver, skill))
        {
            return false;
        }

        receiver.Remove(StatusType.Marked, skill);
        return true;
    }

    public static bool Has(IStatusReceiver receiver, SkillData skill)
    {
        return receiver != null && receiver.TryGet(StatusType.Marked, out StatusEffect effect) && effect.SourceSkill == skill;
    }
}
