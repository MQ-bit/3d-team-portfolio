using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 쌍석궁 Q 굶주린 볼트: 조준 방향으로 볼트를 쏴 처음 맞힌 적에게 FirstHitDamage를 주고,
/// 그 적 주변 BounceRadius 안에서 이번 발에 아직 맞지 않은 가장 가까운 적을 찾아 최대 Bounces번 추적한다 (도탄마다 BounceDamage).
/// 새 대상이 없거나 벽·사거리 끝에 닿으면 볼트가 사라진다.
/// TODO: 기획서의 특수 몬스터 우선 추적은 특수 몬스터 구분이 생기면 추가한다 (지금은 가장 가까운 적).
/// </summary>
public class HungeringBoltSkill : SkillBehaviour
{
    // 기획서에 없는 연출 수치. SkillData에 같은 키가 있으면 그 값을 쓴다.
    private const float DefaultRange = 12f;
    private const float DefaultWindup = 0.15f;
    private const float DefaultSpeed = 24f;
    private const float BoltRadius = 0.15f;
    private const float MuzzleHeight = 1f;
    private const float MuzzleForward = 0.5f;

    [SerializeField] private GameObject _boltPrefab;
    [SerializeField] private GameObject _hitPrefab;

    protected override IEnumerator Run(SkillCastContext context)
    {
        yield return new WaitForSeconds(context.Value(SkillKeys.Windup, DefaultWindup));

        Vector3 direction = context.AimPoint - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
        {
            direction = transform.forward;
        }

        direction.Normalize();
        Vector3 muzzle = transform.position + Vector3.up * MuzzleHeight + direction * MuzzleForward;
        var hitList = new HashSet<IDamageable>();
        SkillCastContext cast = context;

        var bolt = SkillProjectile.Spawn(_boltPrefab, muzzle);
        bolt.LaunchStraight(gameObject, direction, Speed(cast), cast.Value(SkillKeys.Range, DefaultRange), BoltRadius,
                            (point, target) =>
                            {
                                if (target == null)
                                {
                                    return;
                                }

                                Hit(cast, target, point, cast.Value(SkillKeys.FirstHitDamage), hitList);
                                Bounce(cast, point, Mathf.RoundToInt(cast.Value(SkillKeys.Bounces)), hitList);
                            });
    }

    // 맞힌 자리에서 다음 대상을 찾아 추적 볼트를 쏜다. 남은 도탄 수가 없거나 새 대상이 없으면 끝난다.
    private void Bounce(SkillCastContext context, Vector3 from, int remaining, HashSet<IDamageable> hitList)
    {
        if (remaining <= 0)
        {
            return;
        }

        IDamageable next = SkillTargeting.FindNearestEnemy(context.Caster, from, context.Value(SkillKeys.BounceRadius),
                                                           hitList);
        if (next == null)
        {
            return;
        }

        var bolt = SkillProjectile.Spawn(_boltPrefab, from);
        bolt.LaunchHoming(context.Caster, next, Speed(context), (point, target) =>
        {
            if (target == null)
            {
                return;
            }

            Hit(context, target, point, context.Value(SkillKeys.BounceDamage), hitList);
            Bounce(context, point, remaining - 1, hitList);
        });
    }

    private void Hit(in SkillCastContext context, IDamageable target, Vector3 point, float damage,
                     HashSet<IDamageable> hitList)
    {
        hitList.Add(target);
        SkillDamage.Deal(context, target, damage, DamageKind.Skill);
        if (_hitPrefab != null)
        {
            Instantiate(_hitPrefab, point, Quaternion.identity);
        }
    }

    private static float Speed(in SkillCastContext context)
    {
        return context.Value(SkillKeys.ProjectileSpeed, DefaultSpeed);
    }
}
