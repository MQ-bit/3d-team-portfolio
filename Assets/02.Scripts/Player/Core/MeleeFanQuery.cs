using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 근접·부채꼴 판정의 공통 도우미 (광전사 평타·우클릭, 쌍석궁 우클릭): 반경 안 후보 수집 → 피해를 받는 대상 거르기 →
/// 수평 거리·각도 검사 → 벽 가림 검사. 피해를 주는 일과 어떤 부채꼴을 쓸지는 부르는 쪽이 정한다.
/// 후보는 경사 여유(PlayerAim.SlopeReachScale)만큼 넓게 모으고, 거리·각도는 수평 기준으로 다시 검사한다.
/// 소유자마다 하나씩 만든다 (콜라이더 버퍼와 한 판정의 중복 방지 목록을 가진다).
/// </summary>
public sealed class MeleeFanQuery
{
    // shortcut: 범위 안 콜라이더가 32개를 넘으면 넘친 만큼은 맞지 않는다. 레이어 마스크로 지형을 거르면 줄어든다. 적이 이만큼 몰리면 늘린다.
    private const int MaxOverlapCount = 32;

    // 벽 뒤 판정: 가슴 높이에서 대상까지 선을 쏜다. 피해를 받는 대상(적·동료)은 가리지 않는 것으로 본다
    private const float SightHeight = 1f;

    // shortcut: 선 위 콜라이더가 8개를 넘으면 넘친 만큼은 가림 판정에서 빠진다. 벽 둘 이상을 사이에 두는 경우가 드물다고 본다. 늘려야 하면 늘린다.
    private const int MaxSightHits = 8;

    private readonly Transform _owner;
    private readonly LayerMask _sightMask;
    private readonly Collider[] _overlaps = new Collider[MaxOverlapCount];
    private readonly HashSet<IDamageable> _hitTargets = new();
    private readonly RaycastHit[] _sightHits = new RaycastHit[MaxSightHits];

    /// <param name="owner">공격하는 몸. 자기 자신의 콜라이더는 판정에서 뺀다.</param>
    /// <param name="sightMask">벽 가림으로 보는 레이어. 벽 가림 검사(IsBehindWall)를 쓰지 않으면 0.</param>
    public MeleeFanQuery(Transform owner, LayerMask sightMask)
    {
        _owner = owner;
        _sightMask = sightMask;
    }

    /// <summary>
    /// 반경 안의 콜라이더를 모으고 이번 판정의 중복 방지 목록을 비운다. 모은 개수를 돌려준다.
    /// 후보만 경사 여유만큼 넓게 모은다. 거리·각도는 이후 수평 기준으로 다시 검사한다.
    /// </summary>
    public int Gather(Vector3 origin, float radius)
    {
        _hitTargets.Clear();
        return Physics.OverlapSphereNonAlloc(origin, radius * PlayerAim.SlopeReachScale, _overlaps, GameLayers.TargetMask, QueryTriggerInteraction.Ignore);
    }

    /// <summary>
    /// Gather가 모은 index번째가 피해를 받는 대상이면 true. toTarget은 수평 방향·거리, hitPoint는 origin에서 가장 가까운 콜라이더 위의 점이다.
    /// 바닥·벽처럼 피해를 받지 않는 콜라이더와 소유자의 몸은 걸러진다. 같은 편·죽은 대상 거르기는 부르는 쪽 몫이다.
    /// </summary>
    public bool TryGetTarget(int index, Vector3 origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint)
    {
        target = null;
        toTarget = default;
        hitPoint = default;
        Collider overlap = _overlaps[index];
        if (overlap.transform.IsChildOf(_owner))
            return false;

        target = overlap.GetComponentInParent<IDamageable>();
        if (target == null)
            return false;

        hitPoint = overlap.ClosestPoint(origin);
        toTarget = hitPoint - origin;
        toTarget.y = 0f;
        return true;
    }

    /// <summary>이번 판정에서 이 대상을 처음 맞히는 것이면 true (이미 맞힌 대상은 false). Gather가 목록을 비운다.</summary>
    public bool TryMarkHit(IDamageable target)
    {
        return _hitTargets.Add(target);
    }

    /// <summary>수평 방향·거리 toTarget이 forward 기준 부채꼴(사거리 range, 각도 angle) 안인가.</summary>
    public static bool IsInFan(Vector3 toTarget, Vector3 forward, float range, float angle)
    {
        return toTarget.magnitude <= range && Vector3.Angle(forward, toTarget) <= angle * 0.5f;
    }

    /// <summary>나(발 위치)에서 대상까지 가슴 높이로 선을 쏴서, 피해를 받지 않는 콜라이더(벽·소품)가 사이에 있으면 가려진 것으로 본다.</summary>
    public bool IsBehindWall(Vector3 origin, Vector3 targetPoint)
    {
        Vector3 from = origin + Vector3.up * SightHeight;
        Vector3 delta = targetPoint + Vector3.up * SightHeight - from;
        float distance = delta.magnitude;
        if (distance < 0.01f)
            return false;

        int count = Physics.RaycastNonAlloc(from, delta / distance, _sightHits, distance, _sightMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider hit = _sightHits[i].collider;
            if (!hit.transform.IsChildOf(_owner) && hit.GetComponentInParent<IDamageable>() == null)
                return true;
        }

        return false;
    }
}
