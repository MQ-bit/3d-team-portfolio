using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 쌍석궁 E 복수의 화살비: 조준 지점(최대 Range)에 Radius 구역을 Windup 동안 바닥에 예고한 뒤,
/// 구역 안의 적에게 Damage와 StaggerTime 경직을 준다. 이펙트(예고·화살·착탄)는 한 프리팹이 Windup에 맞춰 재생한다.
/// </summary>
public class RainOfVengeanceSkill : SkillBehaviour
{
    // 화살비 프리팹은 루트가 하늘(바닥 위 6m)에 있고, 예고·착탄 파티클이 그 아래 바닥에 붙어 있다
    private const float EffectHeight = 6f;
    // 예고 파티클은 반복 재생이라 스스로 사라지지 않으므로, 판정 뒤 착탄 파티클이 끝날 때쯤 지운다
    private const float ImpactLinger = 1.2f;

    [SerializeField] private GameObject _rainPrefab;

    private readonly List<IDamageable> _targets = new();

    protected override IEnumerator Run(SkillCastContext context)
    {
        Vector3 center = GetCenter(context.AimPoint, context.Value(SkillKeys.Range));
        float windup = context.Value(SkillKeys.Windup);
        if (_rainPrefab != null)
        {
            GameObject effect = Instantiate(_rainPrefab, center + Vector3.up * EffectHeight, Quaternion.identity);
            Destroy(effect, windup + ImpactLinger);
        }

        yield return new WaitForSeconds(windup);

        float damage = context.Value(SkillKeys.Damage);
        float staggerTime = context.Value(SkillKeys.StaggerTime);
        SkillTargeting.FindEnemies(gameObject, center, context.Value(SkillKeys.Radius), _targets);
        foreach (IDamageable target in _targets)
        {
            SkillDamage.Deal(context, target, damage, DamageKind.Skill);
            SkillDamage.ApplyStagger(context, target, staggerTime);
        }
    }

    // 조준 지점을 사거리로 자르고 캐릭터 발 높이에 둔다
    private Vector3 GetCenter(Vector3 aimPoint, float range)
    {
        Vector3 offset = aimPoint - transform.position;
        offset.y = 0f;
        return transform.position + Vector3.ClampMagnitude(offset, range);
    }
}
