using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 Q 도약 강타: 선딜 후 조준 지점(최대 Range)으로 LeapTime 동안 뛰어들어, 착지 지점 Radius 안의 적에게 피해와 경직을 준다.
/// </summary>
public class LeapSlamSkill : SkillBehaviour
{
    // 법선의 y가 이보다 크면(경사 약 45도 이하) 바닥으로 본다
    private const float FloorNormalY = 0.7f;

    private readonly List<IDamageable> _targets = new();

    // 모션은 선딜 → 도약 → 후딜 전체에 맞춘다
    protected override float GetMotionDuration(in SkillCastContext context)
    {
        return context.Value(SkillKeys.Windup) + context.Value(SkillKeys.LeapTime) + context.Value(SkillKeys.Recovery);
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        SetMoveSpeedScale(0f);

        yield return new WaitForSeconds(context.Value(SkillKeys.Windup));

        Vector3 start = transform.position;
        Vector3 end = GetLandingPoint(start, context.AimPoint, context.Value(SkillKeys.Range));
        Vector3 direction = end - start;
        if (direction.sqrMagnitude > 0f)
        {
            transform.rotation = Quaternion.LookRotation(direction);
        }

        float leapTime = context.Value(SkillKeys.LeapTime);
        for (float elapsed = 0f; elapsed < leapTime; elapsed += Time.fixedDeltaTime)
        {
            MoveTo(Vector3.Lerp(start, end, elapsed / leapTime));
            yield return new WaitForFixedUpdate();
        }

        MoveTo(end);
        Slam(context, end);

        yield return new WaitForSeconds(context.Value(SkillKeys.Recovery));
    }

    // 조준 지점을 사거리로 자르고, 앞에 벽이 있으면 그 앞에서 멈춘다 (적은 뛰어넘는다)
    private Vector3 GetLandingPoint(Vector3 start, Vector3 aimPoint, float range)
    {
        Vector3 offset = aimPoint - start;
        offset.y = 0f;
        offset = Vector3.ClampMagnitude(offset, range);

        float distance = offset.magnitude;
        if (Body == null || distance <= 0f)
        {
            return start + offset;
        }

        foreach (RaycastHit hit in Body.SweepTestAll(offset / distance, distance, QueryTriggerInteraction.Ignore))
        {
            if (hit.distance < distance && IsWall(hit))
            {
                distance = hit.distance;
            }
        }

        return start + offset.normalized * distance;
    }

    // 바닥처럼 위를 향한 면과 피해를 받는 대상은 벽으로 보지 않는다
    private static bool IsWall(RaycastHit hit)
    {
        return hit.normal.y < FloorNormalY && hit.collider.GetComponentInParent<IDamageable>() == null;
    }

    private void MoveTo(Vector3 position)
    {
        if (Body != null)
        {
            Body.MovePosition(position);
        }
        else
        {
            transform.position = position;
        }
    }

    private void Slam(in SkillCastContext context, Vector3 center)
    {
        float damage = context.Value(SkillKeys.Damage);
        float staggerTime = context.Value(SkillKeys.StaggerTime);

        SkillTargeting.FindEnemies(gameObject, center, context.Value(SkillKeys.Radius), _targets);
        foreach (IDamageable target in _targets)
        {
            SkillDamage.Deal(context, target, damage, DamageKind.Skill);
            SkillDamage.ApplyStagger(context, target, staggerTime);
        }
    }
}