using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 스킬 투사체 (굶주린 볼트, 난사, 마력 구체). 스킬 코루틴은 발사하면 끝나므로 비행과 도착은 투사체가 스스로 맡는다.
/// 피해는 주지 않고 도착을 알려 주기만 한다: 피해·폭발은 발사한 스킬이 onArrive에서 처리한다.
/// - 직선: 처음 닿은 적이나 벽, 또는 사거리 끝에서 onArrive(도착 지점, 맞은 적 또는 null). PierceEnemies면 적은 지나친다.
/// - 추적: 대상의 몸통으로 날아가 닿으면 onArrive(대상 위치, 대상). 날아가는 중에 대상이 죽으면 그 자리에서 onArrive(위치, null).
/// 도착하면 파티클 방출만 멈추고 꼬리가 사라질 시간을 둔 뒤 스스로 지운다.
/// shortcut: 풀링 없이 만들고 지운다.
/// </summary>
public class SkillProjectile : MonoBehaviour
{
    // 도착 뒤 꼬리 파티클이 사라질 때까지 남겨 두는 시간
    private const float LingerTime = 0.6f;

    private const int MaxHits = 16;
    private static readonly RaycastHit[] Hits = new RaycastHit[MaxHits];

    private GameObject _caster;
    private Team _casterTeam;
    private Action<Vector3, IDamageable> _onArrive;
    private IDamageable _homingTarget;
    private Vector3 _direction;
    private float _speed;
    private float _remaining;
    private float _radius;
    private bool _active;

    /// <summary>true면 적을 관통한다: 적에게 닿아도 멈추지 않고 벽이나 사거리 끝에서만 도착한다 (발사 전에 정한다).</summary>
    public bool PierceEnemies { get; set; }

    /// <summary>지금까지 날아간 거리.</summary>
    public float Traveled { get; private set; }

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
        if (TryFindHit(step, out RaycastHit hit, out IDamageable target))
        {
            Advance(hit.distance);
            Arrive(target);
            return;
        }

        Advance(step);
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

    // 이번 걸음 안에서 가장 가까운 막는 대상. 살아 있는 상대 팀이면 target도 돌려주고, 벽이면 target은 null이다.
    private bool TryFindHit(float distance, out RaycastHit best, out IDamageable bestTarget)
    {
        best = default;
        bestTarget = null;
        int count = Physics.SphereCastNonAlloc(transform.position, _radius, _direction, Hits, distance, GameLayers.ProjectileHitMask,
                                               QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = Hits[i];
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
