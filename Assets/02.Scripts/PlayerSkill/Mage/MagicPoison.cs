using BoneBreaker;
using UnityEngine;

/// <summary>
/// 마법 중독: 마법사 Q(중독의 구슬)가 거는 상태 이상.
/// 적 코드를 건드리지 않으려고 새 상태 종류를 만들지 않고, 공용 상태 종류 Marked에 출처 스킬(SourceSkill = 중독의 구슬 SkillData)을 담아 구분한다.
/// 지속 시간·만료·사망 시 해제는 적의 StatusReceiver가 맡는다. 마법 중독 효과(StatusDef, 종류 Marked)로 걸면
/// 그 효과의 유지 연출(보라 기운, MagicPoisonMark)을 대상의 StatusVfxPresenter가 붙이고 상태가 풀리면 지운다.
/// 다른 마법사 스킬이 중독된 적을 맞히면 상태를 풀고(Consume) 터지는 연출과 추가 피해를 준다 (VenomOrbSkill이 처리).
/// 중첩: 걸려 있는 중독에 다시 걸리면 중첩이 1 쌓인다 (최대 maxStacks). 중첩 수는 상태의 Magnitude에 담고,
/// 연출 세기(Intensity)는 중첩 수 / 최대 중첩으로 넘긴다. 같은 출처의 상태는 다시 걸면 새 값으로 덮어쓰이므로(StatusReceiver) 공용 코드를 바꾸지 않는다.
/// shortcut: Marked를 쓰는 스킬이 지금은 이것뿐이라 TryGet(Marked)의 출처만 본다. 다른 스킬이 Marked를 쓰게 되면 출처별로 따로 찾아야 한다.
/// </summary>
public static class MagicPoison
{
    /// <summary>
    /// target을 seconds 동안 중독시키고 중첩을 1 쌓는다 (최대 maxStacks, 걸려 있으면 시간도 새로 고친다). 걸렸으면 true.
    /// poisonStatus가 비어 있으면 연출 없는 기본 표식(StatusType.Marked)으로 건다.
    /// </summary>
    public static bool Apply(in SkillCastContext context, IDamageable target, float seconds, StatusDef poisonStatus, int maxStacks = 1)
    {
        if (seconds <= 0f || target == null || !target.IsAlive || target is not Component component
            || !component.TryGetComponent(out IStatusReceiver receiver))
        {
            return false;
        }

        maxStacks = Mathf.Max(1, maxStacks);
        int stacks = Mathf.Min(GetStacks(receiver, context.Skill) + 1, maxStacks);
        float intensity = (float)stacks / maxStacks;
        receiver.Apply(poisonStatus != null
            ? new StatusEffect(poisonStatus, seconds, context.Caster, stacks, context.Skill, DamageKind.Skill, intensity)
            : new StatusEffect(StatusType.Marked, seconds, stacks, context.Caster, context.Skill));
        return Has(receiver, context.Skill);
    }

    /// <summary>skill이 건 마법 중독의 중첩 수. 걸려 있지 않으면 0.</summary>
    public static int GetStacks(IDamageable target, SkillData skill)
    {
        return target is Component component && component != null && component.TryGetComponent(out IStatusReceiver receiver)
            ? GetStacks(receiver, skill)
            : 0;
    }

    /// <summary>중첩 수에 따른 피해 배율: 1중첩 1배, 그 뒤 중첩마다 bonusPerStack씩 더한다. 걸려 있지 않으면(0) 1배.</summary>
    public static float DamageMultiplier(int stacks, float bonusPerStack)
    {
        return 1f + Mathf.Max(0, stacks - 1) * Mathf.Max(0f, bonusPerStack);
    }

    /// <summary>skill이 건 마법 중독에 걸려 있는지.</summary>
    public static bool IsPoisoned(IDamageable target, SkillData skill)
    {
        return target is Component component && component != null && component.TryGetComponent(out IStatusReceiver receiver)
               && Has(receiver, skill);
    }

    /// <summary>skill이 건 마법 중독을 푼다. 걸려 있었으면 true와 풀기 전의 중첩 수.</summary>
    public static bool Consume(IDamageable target, SkillData skill, out int stacks)
    {
        stacks = 0;
        if (target is not Component component || component == null || !component.TryGetComponent(out IStatusReceiver receiver)
            || !Has(receiver, skill))
        {
            return false;
        }

        stacks = GetStacks(receiver, skill);
        receiver.Remove(StatusType.Marked, skill);
        return true;
    }

    /// <summary>skill이 건 마법 중독을 푼다. 걸려 있었으면 true.</summary>
    public static bool Consume(IDamageable target, SkillData skill)
    {
        return Consume(target, skill, out _);
    }

    public static bool Has(IStatusReceiver receiver, SkillData skill)
    {
        return receiver != null && receiver.TryGet(StatusType.Marked, out StatusEffect effect) && effect.SourceSkill == skill;
    }

    // 예전 방식(중첩 없이 Magnitude 0)으로 걸린 중독도 1중첩으로 센다
    private static int GetStacks(IStatusReceiver receiver, SkillData skill)
    {
        if (receiver == null || !receiver.TryGet(StatusType.Marked, out StatusEffect effect) || effect.SourceSkill != skill)
        {
            return 0;
        }

        return Mathf.Max(1, Mathf.RoundToInt(effect.Magnitude));
    }
}
