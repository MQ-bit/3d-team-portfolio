using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 스킬 투사체 (굶주린 볼트, 난사, 마력 구체). 스킬 코루틴은 발사하면 끝나므로 비행과 도착은 투사체가 스스로 맡는다.
/// 피해는 주지 않고 도착을 알려 주기만 한다: 피해·폭발은 발사한 스킬이 onArrive에서 처리한다.
/// - 직선: 처음 닿은 적이나 벽, 또는 사거리 끝에서 onArrive(도착 지점, 맞은 적 또는 null). PierceEnemies면 적은 지나친다.
///   FollowGround를 부르면 지면을 따라 난다: 발밑 지면에서 같은 높이를 지키며 경사면을 타고 오르내린다 (사거리는 경사면 위 거리).
/// - 추적: 대상의 몸통으로 날아가 닿으면 onArrive(대상 위치, 대상). 날아가는 중에 대상이 죽으면 그 자리에서 onArrive(위치, null).
/// 도착하면 파티클 방출만 멈추고 꼬리가 사라질 시간을 둔 뒤 스스로 지운다.
/// shortcut: 풀링 없이 만들고 지운다.
/// </summary>
public class SkillProjectile : MonoBehaviour
{
    // 도착 뒤 꼬리 파티클이 사라질 때까지 남겨 두는 시간
    private const float LingerTime = 0.6f;

    private const int MaxHits = 16;
    private static RaycastHit[] _hits = new RaycastHit[MaxHits];

    // 지면을 따라 날 때 발밑 지면을 찾는 범위: 지키는 높이보다 이만큼 위에서 쏘아 이만큼 아래까지 본다 (판정 여유값)
    private const float GroundProbeUp = 1.5f;
    private const float GroundProbeDown = 4f;

    private GameObject _caster;
    private Team _casterTeam;
    private Action<Vector3, IDamageable> _onArrive;
    private IDamageable _homingTarget;
    private Vector3 _direction;
    private float _speed;
    private float _remaining;
    private float _radius;
    private bool _active;
    // 지면을 따라 날 때: 처음 수평 방향과 발밑 지면에서 지킬 높이 (0이면 따르지 않는다)
    private Vector3 _flatDirection;
    private float _groundHeight;

    /// <summary>true면 적을 관통한다: 적에게 닿아도 멈추지 않고 벽이나 사거리 끝에서만 도착한다 (발사 전에 정한다).</summary>
    public bool PierceEnemies { get; set; }

    /// <summary>지금까지 날아간 거리.</summary>
    public float Traveled { get; private set; }

    /// <summary>지면을 따라 날 때 지금 발밑 지면의 법선. 따르지 않거나 발밑에 지면이 없으면 위쪽.</summary>
    public Vector3 GroundNormal { get; private set; } = Vector3.up;

    /// <summary>매 프레임 이동한 뒤 불린다 (비행 거리에 따라 크기를 바꾸는 연출 등).</summary>
    public event Action<SkillProjectile> Moved;

    /// <summary>visualPrefab(비어 있으면 빈 오브젝트)을 position에 만들고 투사체로 쓴다.</summary>
    public static SkillProjectile Spawn(GameObject visualPrefab, Vector3 position)
    {
        GameObject go = visualPrefab != null
            ? Instantiate(visualPrefab, position, Quaternion.identity)
            : new GameObject(nameof(SkillProjectile));
        go.transform.position = position;
        return go.AddComponent<SkillProjectile>();
    }

    /// <summary>direction으로 range까지 직선 비행. radius는 충돌 판정 굵기다.</summary>
    public void LaunchStraight(GameObject caster, Vector3 direction, float speed, float range, float radius,
                               Action<Vector3, IDamageable> onArrive)
    {
        Begin(caster, speed, onArrive);
        _direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : caster.transform.forward;
        _remaining = range;
        _radius = radius;
        transform.rotation = Quaternion.LookRotation(_direction);
    }

    /// <summary>
    /// 직선 비행이 지면을 따라가게 한다 (LaunchStraight 뒤에 부른다). 수평 진행 방향은 그대로 두고,
    /// 매 걸음 발밑 지면(Ground)의 경사면을 따라 나아가며 지면에서 height 높이를 지킨다. 발밑에 지면이 없으면 그 높이로 곧게 난다.
    /// </summary>
    public void FollowGround(float height)
    {
        _groundHeight = Mathf.Max(0.01f, height);
        _flatDirection = new Vector3(_direction.x, 0f, _direction.z);
        if (_flatDirection.sqrMagnitude < 0.0001f)
        {
            _flatDirection = _caster != null ? _caster.transform.forward : Vector3.forward;
            _flatDirection.y = 0f;
        }

        _flatDirection.Normalize();
        SnapToGround();
    }

    /// <summary>target의 몸통을 따라가 닿을 때까지 비행.</summary>
    public void LaunchHoming(GameObject caster, IDamageable target, float speed, Action<Vector3, IDamageable> onArrive)
    {
        Begin(caster, speed, onArrive);
        _homingTarget = target;
    }

    private void Begin(GameObject caster, float speed, Action<Vector3, IDamageable> onArrive)
    {
        _caster = caster;
        _casterTeam = SkillTargeting.GetTeam(caster);
        _speed = speed;
        _onArrive = onArrive;
        _active = true;
    }

    private void Update()
    {
        if (!_active)
        {
            return;
        }

        float step = _speed * Time.deltaTime;
        if (_homingTarget != null)
        {
            StepHoming(step);
        }
        else
        {
            StepStraight(step);
        }

        Moved?.Invoke(this);
    }

    private void StepStraight(float step)
    {
        step = Mathf.Min(step, _remaining);
        bool followGround = _groundHeight > 0f;
        if (followGround)
        {
            // 이번 걸음은 발밑 경사면을 따라 나아간다 (오르막에 부딪혀 터지거나 내리막에서 떠오르지 않게)
            _direction = Vector3.ProjectOnPlane(_flatDirection, GroundNormal).normalized;
            transform.rotation = Quaternion.LookRotation(_direction, GroundNormal);
        }

        if (TryFindHit(step, out RaycastHit hit, out IDamageable target))
        {
            Advance(hit.distance);
            Arrive(target);
            return;
        }

        Advance(step);
        if (followGround)
        {
            SnapToGround();
        }

        _remaining -= step;
        if (_remaining <= 0f)
        {
            Arrive(null);
        }
    }

    private void StepHoming(float step)
    {
        if (_homingTarget is not Component targetComponent || targetComponent == null || !_homingTarget.IsAlive)
        {
            Arrive(null);
            return;
        }

        Vector3 toTarget = SkillTargeting.GetCenter(_homingTarget) - transform.position;
        float distance = toTarget.magnitude;
        if (distance <= step)
        {
            Advance(distance, toTarget);
            Arrive(_homingTarget);
            return;
        }

        Advance(step, toTarget);
    }

    private void Advance(float distance, Vector3 direction = default)
    {
        if (direction.sqrMagnitude > 0.0001f)
        {
            _direction = direction.normalized;
            transform.rotation = Quaternion.LookRotation(_direction);
        }

        transform.position += _direction * distance;
        Traveled += distance;
    }

    // 발밑 지면에서 _groundHeight 높이로 맞추고 지면 법선을 기억한다. 발밑에 지면이 없으면(낭떠러지 등) 그 높이 그대로 둔다
    private void SnapToGround()
    {
        Vector3 origin = transform.position + Vector3.up * GroundProbeUp;
        if (!Physics.Raycast(origin, Vector3.down, out RaycastHit ground, GroundProbeUp + _groundHeight + GroundProbeDown,
                             GameLayers.GroundMask, QueryTriggerInteraction.Ignore))
        {
            GroundNormal = Vector3.up;
            return;
        }

        Vector3 position = transform.position;
        position.y = ground.point.y + _groundHeight;
        transform.position = position;
        GroundNormal = ground.normal;
    }

    // 이번 걸음 안에서 가장 가까운 막는 대상. 살아 있는 상대 팀이면 target도 돌려주고, 벽이면 target은 null이다.
    private bool TryFindHit(float distance, out RaycastHit best, out IDamageable bestTarget)
    {
        best = default;
        bestTarget = null;
        int count = Physics.SphereCastNonAlloc(transform.position, _radius, _direction, _hits, distance, GameLayers.ProjectileHitMask,
                                               QueryTriggerInteraction.Ignore);
        // 관통하는 구체는 적에게 둘러싸이면 버퍼가 적으로 차서 벽을 놓칠 수 있다: 꽉 차면 늘려서 다시 쏜다 (늘린 버퍼는 계속 쓴다)
        while (count == _hits.Length)
        {
            _hits = new RaycastHit[_hits.Length * 2];
            count = Physics.SphereCastNonAlloc(transform.position, _radius, _direction, _hits, distance, GameLayers.ProjectileHitMask,
                                               QueryTriggerInteraction.Ignore);
        }

        float nearest = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _hits[i];
            if (hit.distance >= nearest)
            {
                continue;
            }

            IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
            bool isEnemy = target != null && target.IsAlive && target.Team != _casterTeam;
            if (isEnemy && PierceEnemies)
            {
                continue;
            }

            if (!isEnemy && !SkillTargeting.IsWall(_caster, hit.collider))
            {
                continue;
            }

            nearest = hit.distance;
            best = hit;
            bestTarget = isEnemy ? target : null;
            found = true;
        }

        return found;
    }

    private void Arrive(IDamageable target)
    {
        _active = false;
        _onArrive?.Invoke(transform.position, target);

        foreach (ParticleSystem particles in GetComponentsInChildren<ParticleSystem>())
        {
            particles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        Destroy(gameObject, LingerTime);
    }
}
