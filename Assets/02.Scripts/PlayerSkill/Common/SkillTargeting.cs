using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 스킬 판정 대상 찾기. 범위 안의 살아 있는 상대 팀 IDamageable을 한 대상당 한 번씩 돌려준다.
/// 투사체·광선이 벽에 막히는 거리도 여기서 잰다.
/// </summary>
public static class SkillTargeting
{
    private const int MaxOverlapCount = 64;
    private const int MaxRayHits = 32;
    private const float FullCircleDegrees = 360f;

    // 결과가 버퍼를 꽉 채우면 놓친 대상이 있을 수 있어, 두 배로 늘려 다시 조회한다 (늘린 버퍼는 계속 쓰므로 매번 늘리지 않는다)
    private static Collider[] _overlaps = new Collider[MaxOverlapCount];
    private static RaycastHit[] _hits = new RaycastHit[MaxRayHits];
    private static readonly HashSet<IDamageable> Seen = new();
    private static readonly List<IDamageable> NearestBuffer = new();

    /// <summary>
    /// origin 중심 radius 안의 적을 results에 채운다 (results는 먼저 비운다).
    /// angleDegrees가 360보다 작으면 forward 기준 부채꼴 안만 고른다.
    /// </summary>
    public static void FindEnemies(GameObject caster, Vector3 origin, float radius, List<IDamageable> results,
                                   float angleDegrees = FullCircleDegrees, Vector3 forward = default)
    {
        results.Clear();
        Seen.Clear();

        Team casterTeam = GetTeam(caster);
        bool usesAngle = angleDegrees < FullCircleDegrees && forward.sqrMagnitude > 0f;
        int count = Physics.OverlapSphereNonAlloc(origin, radius, _overlaps, GameLayers.TargetMask, QueryTriggerInteraction.Ignore);
        while (count == _overlaps.Length)
        {
            _overlaps = new Collider[_overlaps.Length * 2];
            count = Physics.OverlapSphereNonAlloc(origin, radius, _overlaps, GameLayers.TargetMask, QueryTriggerInteraction.Ignore);
        }

        for (int i = 0; i < count; i++)
        {
            Collider hit = _overlaps[i];
            if (caster != null && hit.transform.IsChildOf(caster.transform))
            {
                continue;
            }

            IDamageable target = hit.GetComponentInParent<IDamageable>();
            if (target == null || !target.IsAlive || target.Team == casterTeam || !Seen.Add(target))
            {
                continue;
            }

            if (usesAngle)
            {
                Vector3 toTarget = hit.ClosestPoint(origin) - origin;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 0.0001f && Vector3.Angle(forward, toTarget) > angleDegrees * 0.5f)
                {
                    continue;
                }
            }

            results.Add(target);
        }
    }

    /// <summary>center·halfExtents·rotation 상자 안의 적을 results에 채운다 (광선처럼 긴 직사각형 판정).</summary>
    public static void FindEnemiesInBox(GameObject caster, Vector3 center, Vector3 halfExtents, Quaternion rotation,
                                        List<IDamageable> results)
    {
        results.Clear();
        Seen.Clear();

        Team casterTeam = GetTeam(caster);
        int count = Physics.OverlapBoxNonAlloc(center, halfExtents, _overlaps, rotation, GameLayers.TargetMask, QueryTriggerInteraction.Ignore);
        while (count == _overlaps.Length)
        {
            _overlaps = new Collider[_overlaps.Length * 2];
            count = Physics.OverlapBoxNonAlloc(center, halfExtents, _overlaps, rotation, GameLayers.TargetMask, QueryTriggerInteraction.Ignore);
        }
        for (int i = 0; i < count; i++)
        {
            Collider hit = _overlaps[i];
            if (caster != null && hit.transform.IsChildOf(caster.transform))
            {
                continue;
            }

            IDamageable target = hit.GetComponentInParent<IDamageable>();
            if (target != null && target.IsAlive && target.Team != casterTeam && Seen.Add(target))
            {
                results.Add(target);
            }
        }
    }

    /// <summary>origin에서 radius 안의 가장 가까운 적. exclude에 든 적은 건너뛴다. 없으면 null.</summary>
    public static IDamageable FindNearestEnemy(GameObject caster, Vector3 origin, float radius,
                                               ICollection<IDamageable> exclude = null)
    {
        FindEnemies(caster, origin, radius, NearestBuffer);

        IDamageable nearest = null;
        float nearestSqr = float.MaxValue;
        foreach (IDamageable target in NearestBuffer)
        {
            if (exclude != null && exclude.Contains(target))
            {
                continue;
            }

            Vector3 offset = GetCenter(target) - origin;
            offset.y = 0f;
            if (offset.sqrMagnitude < nearestSqr)
            {
                nearestSqr = offset.sqrMagnitude;
                nearest = target;
            }
        }

        return nearest;
    }

    /// <summary>대상을 노릴 지점 (콜라이더 중심). 투사체가 발밑이 아니라 몸통으로 날아가게 한다.</summary>
    public static Vector3 GetCenter(IDamageable target)
    {
        if (target is not Component component)
        {
            return Vector3.zero;
        }

        // 몸 콜라이더는 대상 루트에 있다. 루트에 없을 때만 자식에서 찾는다 (자식의 무기 판정 콜라이더를 먼저 집지 않게)
        if (!component.TryGetComponent(out Collider body))
        {
            body = component.GetComponentInChildren<Collider>();
        }

        return body != null ? body.bounds.center : component.transform.position + Vector3.up;
    }

    /// <summary>
    /// origin에서 direction으로 distance까지 가는 동안 벽에 막히는 거리 (막히지 않으면 distance).
    /// 시전자, 피해를 받는 대상(적·동료), 플레이어 캐릭터는 벽으로 보지 않는다.
    /// </summary>
    public static float GetBlockedDistance(GameObject caster, Vector3 origin, Vector3 direction, float distance,
                                           float radius = 0f)
    {
        int count = CastTerrain(origin, direction, distance, radius);
        while (count == _hits.Length)
        {
            _hits = new RaycastHit[_hits.Length * 2];
            count = CastTerrain(origin, direction, distance, radius);
        }

        float nearest = distance;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _hits[i];
            if (hit.distance < nearest && IsWall(caster, hit.collider))
            {
                nearest = hit.distance;
            }
        }

        return nearest;
    }

    private static int CastTerrain(Vector3 origin, Vector3 direction, float distance, float radius)
    {
        return radius > 0f
            ? Physics.SphereCastNonAlloc(origin, radius, direction, _hits, distance, GameLayers.TerrainMask, QueryTriggerInteraction.Ignore)
            : Physics.RaycastNonAlloc(origin, direction, _hits, distance, GameLayers.TerrainMask, QueryTriggerInteraction.Ignore);
    }

    /// <summary>투사체·광선을 막는 콜라이더인지. 시전자, 피해를 받는 대상, 플레이어 캐릭터가 아니면 벽이다.</summary>
    public static bool IsWall(GameObject caster, Collider collider)
    {
        if (caster != null && collider.transform.IsChildOf(caster.transform))
        {
            return false;
        }

        return collider.GetComponentInParent<IDamageable>() == null
               && collider.GetComponentInParent<PlayerMovement>() == null;
    }

    /// <summary>시전자의 팀. 시전자에 IDamageable이 아직 없으면 플레이어 팀으로 본다.</summary>
    public static Team GetTeam(GameObject caster)
    {
        return caster != null && caster.TryGetComponent(out IDamageable self) ? self.Team : Team.Player;
    }
}
