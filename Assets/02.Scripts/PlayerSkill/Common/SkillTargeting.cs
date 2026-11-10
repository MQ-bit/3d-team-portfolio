using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 스킬 판정 대상 찾기. 범위 안의 살아 있는 상대 팀 IDamageable을 한 대상당 한 번씩 돌려준다.
/// </summary>
public static class SkillTargeting
{
    private const int MaxOverlapCount = 64;
    private const float FullCircleDegrees = 360f;

    private static readonly Collider[] Overlaps = new Collider[MaxOverlapCount];
    private static readonly HashSet<IDamageable> Seen = new();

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
        int count = Physics.OverlapSphereNonAlloc(origin, radius, Overlaps, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider hit = Overlaps[i];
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

    /// <summary>시전자의 팀. 시전자에 IDamageable이 아직 없으면 플레이어 팀으로 본다.</summary>
    public static Team GetTeam(GameObject caster)
    {
        return caster != null && caster.TryGetComponent(out IDamageable self) ? self.Team : Team.Player;
    }
}
