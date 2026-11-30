using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 화살 발사체. 발사된 뒤에는 스킬과 상관없이 스스로 날아가고, 맞히면 스스로 피해를 준다.
/// - 피해: 쏠 때 받은 DamageInfo(피해량·공격자·팀·종류·판정 ID)를 담아 두었다가, 맞힌 순간 그 정보로 피해를 준다.
///   공격자의 ICombatEvents.Deal을 거쳐 HitLanded(피격 연출·특성)가 불린다.
/// - 이동: 대상이 있으면 그쪽으로 회전 한도 안에서 방향을 틀며 날아간다(유도). 비행이 길어질수록 회전 한도가 커져 결국 닿는다.
///   대상이 없거나 죽으면 그 방향 그대로 직진하고, 최대 비행 거리에서 사라진다.
/// - 충돌: 쏜 쪽과 다른 팀의 살아 있는 IDamageable에만 맞는다. 벽·바닥·같은 팀 콜라이더는 그냥 지나간다.
///   유도 중에는 그 대상에만 맞고(가는 길의 다른 적은 통과), 대상이 없거나 죽으면 처음 닿는 적에 맞는다.
/// 맞힌 뒤에는 꼬리(Trail)와 잔상 파티클이 사라질 시간만큼 남았다가 스스로 지워진다.
/// </summary>
public class ArrowProjectile : MonoBehaviour
{
    private const int MaxHits = 16;
    private static readonly RaycastHit[] Hits = new RaycastHit[MaxHits];

    [Tooltip("유도 회전 한도(도/초). 비행 시간에 비례해 커진다")]
    [SerializeField] private float _turnDegreesPerSecond = 540f;
    [Tooltip("충돌 판정 굵기(m, 크기 배율이 곱해진다)")]
    [SerializeField] private float _radius = 0.2f;
    [Tooltip("맞힌 자리에 재생하는 이펙트 (재생이 끝나면 스스로 사라져야 한다)")]
    [SerializeField] private GameObject _hitEffect;
    [Tooltip("맞힌 뒤 꼬리가 사라질 때까지 남겨 두는 시간")]
    [SerializeField] private float _lingerSeconds = 0.25f;

    private DamageInfo _damage;
    private ICombatEvents _dealer;
    private IDamageable _target;
    private Action<IDamageable, Vector3> _onHit;
    private Predicate<IDamageable> _canHit;
    private Vector3 _direction;
    private float _speed;
    private float _maxDistance;
    private float _age;
    private float _traveled;
    private float _scaledRadius;
    private bool _flying;

    /// <summary>
    /// prefab을 position에 만들어 direction으로 쏜다. damage는 이 화살이 맞힐 때 줄 피해다.
    /// target이 있으면 그쪽으로 유도한다. onHit은 맞힌 뒤 (맞은 대상, 맞은 지점)으로 한 번 불린다 (분열 화살 등).
    /// speed·maxDistance는 쏘는 스킬의 SkillData 값을 넘긴다.
    /// canHit이 있으면 대상을 잃고 직진할 때 canHit이 false인 적은 통과한다 (이미 맞힌 적을 다시 맞히지 않게 등).
    /// </summary>
    public static ArrowProjectile Fire(ArrowProjectile prefab, Vector3 position, Vector3 direction, in DamageInfo damage,
                                       IDamageable target, float speed, float maxDistance, float scale = 1f,
                                       Action<IDamageable, Vector3> onHit = null, Predicate<IDamageable> canHit = null)
    {
        if (direction.sqrMagnitude < 0.0001f)
        {
            direction = Vector3.forward;
        }

        ArrowProjectile arrow = Instantiate(prefab, position, Quaternion.LookRotation(direction));
        arrow.transform.localScale = prefab.transform.localScale * scale;
        arrow.Launch(damage, direction.normalized, target, speed, maxDistance, scale, onHit, canHit);
        return arrow;
    }

    private void Launch(in DamageInfo damage, Vector3 direction, IDamageable target, float speed, float maxDistance,
                        float scale, Action<IDamageable, Vector3> onHit, Predicate<IDamageable> canHit)
    {
        _canHit = canHit;
        _damage = damage;
        _speed = speed;
        _maxDistance = maxDistance;
        _dealer = damage.Attacker != null ? damage.Attacker.GetComponent<ICombatEvents>() : null;
        _target = target;
        _onHit = onHit;
        _direction = direction;
        _scaledRadius = _radius * scale;
        _flying = true;
        foreach (TrailRenderer trail in GetComponentsInChildren<TrailRenderer>())
        {
            trail.widthMultiplier *= scale;
        }
    }

    private void Update()
    {
        if (!_flying)
        {
            return;
        }

        _age += Time.deltaTime;
        Steer();

        float step = _speed * Time.deltaTime;
        if (TryHit(step, out IDamageable hit, out Vector3 point))
        {
            transform.position = point;
            Impact(hit, point);
            return;
        }

        transform.position += _direction * step;
        transform.rotation = Quaternion.LookRotation(_direction);
        _traveled += step;
        if (_traveled >= _maxDistance)
        {
            Expire();
        }
    }

    // 살아 있는 대상 쪽으로 방향을 튼다. 회전 한도는 비행 시간에 비례해 커져 대상 주위를 맴돌지 않는다.
    private void Steer()
    {
        if (!IsValid(_target))
        {
            _target = null;
            return;
        }

        Vector3 toTarget = SkillTargeting.GetCenter(_target) - transform.position;
        if (toTarget.sqrMagnitude < 0.0001f)
        {
            return;
        }

        float maxRadians = _turnDegreesPerSecond * (1f + _age * 4f) * Mathf.Deg2Rad * Time.deltaTime;
        _direction = Vector3.RotateTowards(_direction, toTarget.normalized, maxRadians, 0f).normalized;
    }

    // 이번 걸음 안에서 처음 닿는 적.
    // 유도 중에는 대상에만 맞는다: 걸음 안에 들어오면 몸통 중심으로 맞힌다 (빠른 회전에도 놓치지 않게, 출발 자리의 적에 막히지 않게).
    // 대상이 없거나 죽은 뒤에는 처음 닿는 적에 맞는다.
    private bool TryHit(float step, out IDamageable hit, out Vector3 point)
    {
        hit = null;
        point = default;
        if (_target != null)
        {
            Vector3 center = SkillTargeting.GetCenter(_target);
            if ((center - transform.position).sqrMagnitude > (step + _scaledRadius) * (step + _scaledRadius))
            {
                return false;
            }

            hit = _target;
            point = center;
            return true;
        }

        // shortcut: 한 걸음(한 프레임 이동 거리) 안에 콜라이더가 16개를 넘으면 일부를 못 볼 수 있다.
        // 가장 가까운 적 하나만 맞히는 판정이라 놓쳐도 다음 걸음에 다시 찾으므로 버퍼를 늘리지 않는다
        int count = Physics.SphereCastNonAlloc(transform.position, _scaledRadius, _direction, Hits, step, GameLayers.TargetMask,
                                               QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            if (Hits[i].distance >= nearest)
            {
                continue;
            }

            IDamageable candidate = Hits[i].collider.GetComponentInParent<IDamageable>();
            if (!IsEnemy(candidate) || (_canHit != null && !_canHit(candidate)))
            {
                continue;
            }

            nearest = Hits[i].distance;
            hit = candidate;
            point = Hits[i].distance > 0f ? Hits[i].point : transform.position;
        }

        return hit != null;
    }

    private bool IsEnemy(IDamageable candidate)
    {
        return IsValid(candidate) && candidate.Team != _damage.AttackerTeam;
    }

    private static bool IsValid(IDamageable candidate)
    {
        return candidate != null && !(candidate is UnityEngine.Object unityObject && unityObject == null) && candidate.IsAlive;
    }

    // 담아 둔 피해를 맞은 지점 기준으로 전달한다
    private void Impact(IDamageable hit, Vector3 point)
    {
        _flying = false;
        var info = new DamageInfo(_damage.Amount, _damage.Attacker, _damage.AttackerTeam, point, _damage.Kind,
                                  _damage.Slot, _damage.AttackId, _damage.CastId);
        if (_dealer != null)
        {
            _dealer.Deal(hit, in info);
        }
        else
        {
            hit.TakeDamage(in info);
        }

        if (_hitEffect != null)
        {
            Instantiate(_hitEffect, point, Quaternion.LookRotation(-_direction));
        }

        _onHit?.Invoke(hit, point);
        Finish();
    }

    private void Expire()
    {
        _flying = false;
        Finish();
    }

    // 몸체는 바로 숨기고, 꼬리와 잔상 파티클이 사라질 시간을 둔 뒤 지운다
    private void Finish()
    {
        foreach (Renderer body in GetComponentsInChildren<MeshRenderer>())
        {
            body.enabled = false;
        }

        foreach (TrailRenderer trail in GetComponentsInChildren<TrailRenderer>())
        {
            trail.emitting = false;
        }

        foreach (ParticleSystem particles in GetComponentsInChildren<ParticleSystem>())
        {
            particles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        Destroy(gameObject, _lingerSeconds);
    }
}
