using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 R 심판의 폭풍: PullRadius 안의 적을 PullTime 동안 끌어당기고, ExplodeTime(시전 시작 기준)에 Radius 안의 적에게 피해와 경직을 준다.
/// 시전 중에는 제자리에 서고 받는 피해가 DamageTakenMul배가 된다 (체력 쪽이 IDamageModifier를 적용).
/// TODO: 기획서의 표식(Marked) 규칙 확인 후 추가.
/// </summary>
public class JudgmentStormSkill : SkillBehaviour, IDamageModifier
{
    // 끌어당길 때 시전자에게서 이만큼 떨어진 곳에서 멈춘다 (적끼리·시전자와 한 점에 겹치지 않게, 판정 여유값)
    private const float PullStopDistance = 1f;

    private readonly List<IDamageable> _targets = new();
    private float _damageTakenMultiplier = 1f;
    private Health _health;

    public float Modify(in DamageInfo info, float amount)
    {
        return IsCasting ? amount * _damageTakenMultiplier : amount;
    }

    // 모션은 끌어당김부터 폭발까지(ExplodeTime)에 맞춘다
    protected override float GetMotionDuration(in SkillCastContext context)
    {
        return context.Value(SkillKeys.ExplodeTime);
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        _damageTakenMultiplier = context.Value(SkillKeys.DamageTakenMul, 1f);
        // Health는 등록된 수정자만 적용한다. 시전이 끝나면(끊겨도) OnFinished가 뺀다
        if (_health != null)
        {
            _health.AddModifier(this);
        }

        SetMoveSpeedScale(0f);

        Pull(context);

        yield return new WaitForSeconds(context.Value(SkillKeys.ExplodeTime));

        Explode(context);
    }

    protected override void OnFinished()
    {
        _damageTakenMultiplier = 1f;
        if (_health != null)
        {
            _health.RemoveModifier(this);
        }
    }

    protected override void Awake()
    {
        base.Awake();
        _health = GetComponent<Health>();
    }

    private void Pull(in SkillCastContext context)
    {
        Vector3 center = transform.position;
        float pullTime = context.Value(SkillKeys.PullTime);

        SkillTargeting.FindEnemies(gameObject, center, context.Value(SkillKeys.PullRadius), _targets);
        foreach (IDamageable target in _targets)
        {
            if (target is not Component component || !component.TryGetComponent(out IDisplaceable displaceable))
            {
                continue;
            }

            Vector3 toCenter = center - component.transform.position;
            toCenter.y = 0f;
            float distance = toCenter.magnitude;
            float pull = distance - PullStopDistance;
            if (pull > 0f)
            {
                displaceable.Displace(toCenter / distance, pull, pullTime, DisplaceKind.Pull);
            }
        }
    }

    private void Explode(in SkillCastContext context)
    {
        float damage = context.Value(SkillKeys.Damage);
        float staggerTime = context.Value(SkillKeys.StaggerTime);

        SkillTargeting.FindEnemies(gameObject, transform.position, context.Value(SkillKeys.Radius), _targets);
        foreach (IDamageable target in _targets)
        {
            SkillDamage.Deal(context, target, damage, DamageKind.Skill);
            SkillDamage.ApplyStagger(context, target, staggerTime);
        }
    }
}
