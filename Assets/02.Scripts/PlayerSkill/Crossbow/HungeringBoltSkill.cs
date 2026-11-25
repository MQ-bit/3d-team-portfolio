using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 쌍석궁 Q 굶주린 볼트: 캐릭터 기준 Range 안의 적 중에서 마우스(조준점)에 가장 가까운 적에게 유도 화살을 쏴 FirstHitDamage를 준다 (1웨이브).
/// 화살이 맞은 자리를 기점으로 SplitRadius 안의 다른 적마다 작은 유도 화살이 하나씩 갈라져 날아가 SplitDamage를 준다 (2웨이브).
/// 2웨이브 화살이 맞으면 그 자리에서 다시 갈라져 Waves웨이브까지 연쇄한다. 웨이브마다 화살이 조금 더 작아진다.
/// 한 번의 시전에서 이미 노린 적은 다시 노리지 않는다 (연쇄가 같은 적 사이를 오가지 않게).
/// 사거리 안에 적이 없으면 조준 방향으로 직진하고, 날아가다 처음 닿는 적을 맞힌다 (그 자리에서 똑같이 갈라진다).
/// 화살은 발사된 뒤 스스로 날아가고, 피해는 쏠 때 담아 둔 값을 맞힌 순간 화살이 전달한다 (ArrowProjectile).
/// TODO: 기획서의 특수 몬스터 우선 추적은 특수 몬스터 구분이 생기면 추가한다 (지금은 마우스에 가장 가까운 적).
/// </summary>
public class HungeringBoltSkill : SkillBehaviour
{
    // 발사 위치 (연출)
    private const float MuzzleHeight = 1f;
    private const float MuzzleForward = 0.5f;
    // 갈라지는 화살은 맞은 자리에서 조금 위로 튀어 오르며 출발한다
    private const float SplitLift = 0.6f;
    private const float SplitLaunchUp = 0.8f;

    [SerializeField] private ArrowProjectile _arrowPrefab;
    [Tooltip("갈라지는 화살의 크기 배율 (웨이브마다 한 번 더 곱한다: 2웨이브 0.6, 3웨이브 0.36)")]
    [SerializeField, Range(0.2f, 1f)] private float _splitScale = 0.6f;

    private readonly List<IDamageable> _targets = new();
    private PlayerAim _aim;

    protected override void Awake()
    {
        base.Awake();
        _aim = GetComponent<PlayerAim>();
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        if (_arrowPrefab == null)
        {
            yield break;
        }

        float windup = context.Value(SkillKeys.Windup);
        IDamageable target = FindNearestToAim(context.AimPoint, context.Value(SkillKeys.Range));
        Vector3 direction = target != null ? SkillTargeting.GetCenter(target) - transform.position : context.AimPoint - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
        {
            direction = transform.forward;
        }

        direction.Normalize();
        Face(direction, windup);

        yield return new WaitForSeconds(windup);

        Vector3 muzzle = transform.position + Vector3.up * MuzzleHeight + direction * MuzzleForward;
        SkillCastContext cast = context;
        var claimed = new HashSet<IDamageable>();
        if (target != null)
        {
            claimed.Add(target);
        }

        DamageInfo damage = MakeDamage(cast, cast.Value(SkillKeys.FirstHitDamage), muzzle);
        ArrowProjectile.Fire(_arrowPrefab, muzzle, direction, damage, target, cast.Value(SkillKeys.ProjectileSpeed),
                             cast.Value(SkillKeys.MaxDistance), 1f, (hit, point) => Split(cast, hit, point, 2, _splitScale, claimed));
    }

    // 사거리(range) 안의 적 중에서 마우스(조준점)에 가장 가까운 적. 없으면 null
    private IDamageable FindNearestToAim(Vector3 aimPoint, float range)
    {
        SkillTargeting.FindEnemies(gameObject, transform.position, range, _targets);
        IDamageable nearest = null;
        float nearestSqr = float.MaxValue;
        foreach (IDamageable candidate in _targets)
        {
            Vector3 offset = SkillTargeting.GetCenter(candidate) - aimPoint;
            offset.y = 0f;
            if (offset.sqrMagnitude < nearestSqr)
            {
                nearestSqr = offset.sqrMagnitude;
                nearest = candidate;
            }
        }

        return nearest;
    }

    // 맞은 자리 주변에서 아직 노리지 않은 적마다 작은 화살을 하나씩 쏜다. 그 화살이 맞으면 다음 웨이브로 이어진다.
    private void Split(SkillCastContext context, IDamageable hit, Vector3 point, int wave, float scale,
                       HashSet<IDamageable> claimed)
    {
        claimed.Add(hit);
        if (_arrowPrefab == null || wave > Mathf.RoundToInt(context.Value(SkillKeys.Waves)))
        {
            return;
        }

        SkillTargeting.FindEnemies(context.Caster, point, context.Value(SkillKeys.SplitRadius), _targets);
        float splitDamage = context.Value(SkillKeys.SplitDamage);
        float speed = context.Value(SkillKeys.ProjectileSpeed);
        float maxDistance = context.Value(SkillKeys.MaxDistance);
        Vector3 origin = point + Vector3.up * SplitLift;
        foreach (IDamageable target in _targets)
        {
            if (!claimed.Add(target))
            {
                continue;
            }

            Vector3 outward = SkillTargeting.GetCenter(target) - point;
            outward.y = 0f;
            Vector3 direction = outward.normalized + Vector3.up * SplitLaunchUp;
            // 노린 적이 날아가는 중에 죽어 직진하게 되면, 이미 다른 분열 화살이 노렸거나 맞힌 적은 통과한다 (같은 적을 다시 때리고 또 갈라지지 않게)
            IDamageable aimed = target;
            ArrowProjectile.Fire(_arrowPrefab, origin, direction, MakeDamage(context, splitDamage, origin), target, speed,
                                 maxDistance, scale, (next, nextPoint) => Split(context, next, nextPoint, wave + 1, scale * _splitScale, claimed),
                                 candidate => candidate == aimed || !claimed.Contains(candidate));
        }
    }

    // 화살에 담을 피해: 시전자·팀·판정 ID를 쏘는 순간 정한다 (화살마다 판정 하나)
    private static DamageInfo MakeDamage(in SkillCastContext context, float amount, Vector3 origin)
    {
        return new DamageInfo(amount * context.DamageScale, context.Caster, SkillTargeting.GetTeam(context.Caster), origin,
                              DamageKind.Skill, context.Slot, AttackIds.Next(), context.CastId);
    }

    // 쏘는 쪽으로 돌아선다 (PlayerAim이 없는 캐릭터는 바로 돈다)
    private void Face(Vector3 direction, float holdSeconds)
    {
        if (_aim != null)
        {
            _aim.Face(direction);
            _aim.Hold(holdSeconds + 0.2f);
            return;
        }

        transform.rotation = Quaternion.LookRotation(direction);
    }
}
