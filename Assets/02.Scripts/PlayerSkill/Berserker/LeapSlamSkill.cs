using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 Q 도약 강타: 선딜 후 조준 지점(최대 Range)으로 LeapTime 동안 최고 높이 LeapHeight로 뛰어올라
/// (LeapApexRatio 시점에 정점, 오르기는 느리게·떨어지기는 빠르게),
/// 착지 지점 Radius 안의 적에게 피해와 경직을 준다.
/// 중력 켜고 끄기는 PlayerMovement가 매 물리 프레임 정하므로 건드리지 않고, 대신 공중에서는 매 스텝 속도를 0으로 맞춰 경로만 따르게 한다.
/// </summary>
public class LeapSlamSkill : SkillBehaviour
{
    // 법선의 y가 이보다 크면(경사 약 45도 이하) 바닥으로 본다
    private const float FloorNormalY = 0.7f;
    // 벽 판정을 하는 높이(발밑 기준). 이보다 낮은 턱은 뛰어넘는다 (판정 여유값)
    private const float WallProbeHeight = 1f;
    // 캡슐이 없을 때 벽 판정에 쓰는 몸 두께 (판정 여유값)
    private const float DefaultBodyRadius = 0.4f;
    // 착지할 바닥을 찾는 범위: 도약 정점이 낮아도 이만큼 위에서부터, 시작 높이에서 이만큼 아래까지 (판정 여유값)
    private const float GroundProbeUp = 1f;
    private const float GroundProbeDown = 6f;
    // 바닥이 없으면 이 간격으로 시전자 쪽으로 당겨 오며 다시 찾는다 (판정 여유값)
    private const float GroundSearchStep = 0.5f;

    [Header("착지 이펙트 (재생이 끝나면 스스로 사라진다)")]
    [Tooltip("떨어지기 시작할 때(정점) 착지 지점에 재생하는 전조: 커지는 그림자, 떨리는 자갈, 밀려나는 먼지")]
    [SerializeField] private GameObject _landingAnticipation;
    [SerializeField] private GameObject _landingShockwave;
    [SerializeField] private GameObject _landingRocks;
    [Tooltip("특성 \"착지 분화구\"의 둔화 지대 바닥 표시. 비어 있으면 지대만 생기고 보이지 않는다")]
    [SerializeField] private GameObject _craterZone;

    private readonly List<IDamageable> _targets = new();
    private readonly RaycastHit[] _hits = new RaycastHit[16];
    private GameObject _anticipation;
    private PlayerAim _aim;
    private CapsuleCollider _capsule;

    protected override void Awake()
    {
        base.Awake();
        _aim = GetComponent<PlayerAim>();
        _capsule = GetComponent<CapsuleCollider>();
    }

    // 모션은 선딜 → 도약 → 후딜 전체에 맞춘다
    protected override float GetMotionDuration(in SkillCastContext context)
    {
        return context.Value(SkillKeys.Windup) + context.Value(SkillKeys.LeapTime) + context.Value(SkillKeys.Recovery);
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        SetMoveSpeedScale(0f);

        // 선딜 동안 착지 지점 쪽으로 돌고, 도약·후딜 내내 그 방향을 유지한다 (이동 입력이 있어도 돌지 않게)
        Vector3 aimOffset = context.AimPoint - transform.position;
        aimOffset.y = 0f;
        FaceLanding(aimOffset, GetMotionDuration(context));

        yield return new WaitForSeconds(context.Value(SkillKeys.Windup));

        Vector3 start = transform.position;
        float leapTime = context.Value(SkillKeys.LeapTime);
        float height = context.Value(SkillKeys.LeapHeight);
        float apex = Mathf.Clamp(context.Value(SkillKeys.LeapApexRatio), 0.05f, 0.95f);
        Vector3 end = GetLandingPoint(start, context.AimPoint, context.Value(SkillKeys.Range), height);

        // 전조 이펙트가 착지 전에 스스로 사라져도 다시 만들지 않는다
        bool anticipated = false;
        for (float elapsed = 0f; elapsed < leapTime; elapsed += Time.fixedDeltaTime)
        {
            float t = elapsed / leapTime;
            if (t >= apex && !anticipated)
            {
                anticipated = true;
                _anticipation = SpawnEffect(_landingAnticipation, end);
            }

            MoveTo(Vector3.Lerp(start, end, t) + Vector3.up * (height * ArcHeight(t, apex)));
            yield return new WaitForFixedUpdate();
        }

        MoveTo(end);
        _anticipation = null;   // landed: let it finish on its own
        SpawnEffect(_landingShockwave, end);
        SpawnEffect(_landingRocks, end);
        Slam(context, end);

        yield return new WaitForSeconds(context.Value(SkillKeys.Recovery));
    }

    /// <summary>
    /// 0~1 높이 비율. apex(0~1) 시점에 정점에 닿는 두 개의 포물선을 이어 붙인다:
    /// 오를 때는 점점 느려지며 정점에 닿고, 떨어질 때는 정점에서부터 가속해 내리꽂는다. 정점에서 속도가 0이라 이음매가 매끄럽다.
    /// apex가 0.5보다 크면 오르는 시간이 길고 떨어지는 시간이 짧아진다.
    /// </summary>
    private static float ArcHeight(float t, float apex)
    {
        if (t < apex)
        {
            float rise = 1f - t / apex;
            return 1f - rise * rise;
        }

        float fall = (t - apex) / (1f - apex);
        return 1f - fall * fall;
    }

    // 공중에서 사망·붙잡힘 등으로 끊기면 착지하지 않으므로 전조 이펙트를 지운다 (시전 중에는 회피가 막혀 있다)
    // 방향 유지도 풀어, 끊긴 뒤 회피·이동 방향으로 바로 돌 수 있게 한다
    protected override void OnFinished()
    {
        if (_anticipation != null)
        {
            Destroy(_anticipation);
            _anticipation = null;
        }

        if (_aim != null)
        {
            _aim.CancelFacing();
        }
    }

    // 방향은 PlayerAim이 맡는다 (이동 방향 회전과 다투지 않고 부드럽게 돈다). PlayerAim이 없는 캐릭터(동료)는 바로 돌린다.
    private void FaceLanding(Vector3 direction, float holdSeconds)
    {
        if (direction.sqrMagnitude <= 0.0001f)
        {
            return;
        }

        if (_aim != null)
        {
            _aim.Face(direction);
            _aim.Hold(holdSeconds);
            return;
        }

        var look = Quaternion.LookRotation(direction);
        if (Body != null)
        {
            Body.MoveRotation(look);
        }
        else
        {
            transform.rotation = look;
        }
    }

    private static GameObject SpawnEffect(GameObject prefab, Vector3 position)
    {
        return prefab != null ? Instantiate(prefab, position, Quaternion.identity) : null;
    }

    // 조준 지점을 사거리로 자르고, 앞에 벽이 있으면 그 앞에서 멈춘다 (적은 뛰어넘는다).
    // 그 자리의 바닥을 찾아 높이를 맞춘다: 계단·언덕 위면 올라서고, 낮은 곳이면 내려선다.
    // 바닥이 없으면(구덩이·낭떠러지) 시전자 쪽으로 당겨 오며 바닥이 있는 곳을 찾고, 끝내 없으면 제자리에 내려선다.
    private Vector3 GetLandingPoint(Vector3 start, Vector3 aimPoint, float range, float height)
    {
        Vector3 offset = aimPoint - start;
        offset.y = 0f;
        offset = Vector3.ClampMagnitude(offset, range);

        float distance = offset.magnitude;
        if (distance <= 0f)
        {
            return FindGround(start, start, height, out Vector3 ground) ? ground : start;
        }

        Vector3 direction = offset / distance;
        distance = GetWallDistance(start, direction, distance);

        // 발밑 바닥도 찾을 수 없으면(바닥이 Ground·Environment 레이어가 아닌 테스트 씬 등) 시작 높이 그대로 착지한다
        if (!FindGround(start, start, height, out _))
        {
            return start + direction * distance;
        }

        for (float d = distance; d > 0f; d -= GroundSearchStep)
        {
            if (FindGround(start, start + direction * d, height, out Vector3 ground))
            {
                return ground;
            }
        }

        return start;
    }

    // 허리 높이에서 몸 두께로 쓸어 벽까지의 거리를 잰다. 발 높이에서 재면 계단 턱·낮은 턱이 벽으로 잡힌다.
    // 바닥처럼 위를 향한 면과 피해를 받는 대상·플레이어 캐릭터는 벽으로 보지 않는다
    private float GetWallDistance(Vector3 start, Vector3 direction, float distance)
    {
        Vector3 origin = start + Vector3.up * WallProbeHeight;
        float radius = _capsule != null ? _capsule.radius : DefaultBodyRadius;
        int count = Physics.SphereCastNonAlloc(origin, radius, direction, _hits, distance, GameLayers.TerrainMask,
                                               QueryTriggerInteraction.Ignore);
        // shortcut: 버퍼(16개)가 차면 나머지 벽을 놓칠 수 있다. 도약 한 번의 짧은 거리라 이 이상 겹치는 경우가 드물어 두었다
        float nearest = distance;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _hits[i];
            // 시작부터 겹친 콜라이더(distance 0)는 지금 서 있는 곳이라 벽으로 보지 않는다
            if (hit.distance > 0f && hit.distance < nearest && hit.normal.y < FloorNormalY &&
                SkillTargeting.IsWall(gameObject, hit.collider))
            {
                nearest = hit.distance;
            }
        }

        return nearest;
    }

    // point 위아래에서 걸을 수 있는 바닥을 찾는다. 도약 정점 높이 위에서는 찾지 않는다 (천장·지붕 위에 서지 않게)
    private static bool FindGround(Vector3 start, Vector3 point, float height, out Vector3 ground)
    {
        float top = start.y + Mathf.Max(height, GroundProbeUp);
        var origin = new Vector3(point.x, top, point.z);
        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, top - start.y + GroundProbeDown, GameLayers.TerrainMask,
                            QueryTriggerInteraction.Ignore) && hit.normal.y >= FloorNormalY)
        {
            ground = hit.point;
            return true;
        }

        ground = point;
        return false;
    }

    private void MoveTo(Vector3 position)
    {
        if (Body != null)
        {
            // 공중에서 쌓인 중력 속도가 경로를 끌어내리거나 착지 후 튕기지 않게 한다
            Body.linearVelocity = Vector3.zero;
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
        float knockdownTime = context.Value(SkillKeys.KnockdownTime);

        SkillTargeting.FindEnemies(gameObject, center, context.Value(SkillKeys.Radius), _targets);
        bool hit = false;
        foreach (IDamageable target in _targets)
        {
            hit |= SkillDamage.Deal(context, target, damage, DamageKind.Skill).Accepted;
            // 경직을 먼저 걸고 넘어뜨린다: 넘어짐 면역(Brute)이면 경직만 남는다
            SkillDamage.ApplyStagger(context, target, staggerTime);
            SkillDamage.ApplyKnockdown(context, target, knockdownTime);
        }

        // 특성 "착지 분화구": 착지 지점에 둔화 지대를 남긴다 (특성이 없으면 CraterDuration이 0이라 생기지 않는다)
        SlowZone.Spawn(gameObject, context.Skill, center, context.Value(SkillKeys.Radius),
                       context.Value(SkillKeys.CraterDuration), context.Value(SkillKeys.CraterSlow), _craterZone);

        // 적중했을 때만 카메라가 아래로 쿵 내려앉는다
        if (hit)
        {
            CameraShake.Play(ShakeKind.LeapSlam, gameObject, center, Vector3.down);
        }
    }
}