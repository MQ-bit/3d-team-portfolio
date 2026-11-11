using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 마력 폭풍 장판 (ArcaneStormSkill이 만든다). 생기는 순간 Radius 안의 적에게 Damage,
/// 그 뒤 Duration 동안 TickInterval마다 TickDamage를 준다.
/// Follow가 켜져 있으면 첫 타격에 맞은 적 중 중심에서 가장 가까운 적을 FollowSpeed로 따라가고, 대상이 죽으면 그 자리에 머문다.
/// MoveTo로 지점을 받으면 따라가기를 멈추고 그 지점으로 옮겨 가 머문다. 남은 지속시간과 피해 주기는 그대로 이어진다.
/// TODO: 기획서의 벽·낭떠러지 경계에서 멈추기와 벽 너머 판정 제외는 맵 레이어가 정해지면 추가한다.
/// </summary>
public class ArcaneStormArea : MonoBehaviour
{
    // 끝난 뒤 파티클이 사라질 때까지 남겨 두는 시간
    private const float LingerTime = 1f;

    private readonly List<IDamageable> _targets = new();

    private SkillCastContext _context;
    private IDamageable _followTarget;
    private Vector3 _center;
    private Vector3? _destination;
    private float _radius;
    private float _followSpeed;
    private float _moveSpeed;
    private float _height;
    private float _duration;
    private float _interval;
    private float _elapsed;
    private float _nextTickTime;

    public bool IsActive { get; private set; }

    public void Begin(in SkillCastContext context, Vector3 center, float moveSpeed, float height)
    {
        _context = context;
        _center = center;
        _moveSpeed = moveSpeed;
        _height = height;
        _radius = context.Value(SkillKeys.Radius);
        _duration = context.Value(SkillKeys.Duration);
        _interval = Mathf.Max(0.05f, context.Value(SkillKeys.TickInterval));
        _followSpeed = context.Value(SkillKeys.Follow) > 0f ? context.Value(SkillKeys.FollowSpeed) : 0f;
        _nextTickTime = _interval;
        IsActive = true;

        SkillTargeting.FindEnemies(context.Caster, _center, _radius, _targets);
        float damage = context.Value(SkillKeys.Damage);
        float nearestSqr = float.MaxValue;
        foreach (IDamageable target in _targets)
        {
            SkillDamage.Deal(context, target, damage, DamageKind.Skill);
            float sqr = (SkillTargeting.GetCenter(target) - _center).sqrMagnitude;
            if (_followSpeed > 0f && sqr < nearestSqr)
            {
                nearestSqr = sqr;
                _followTarget = target;
            }
        }

        Place();
    }

    /// <summary>폭풍을 point로 옮긴다. 적 따라가기는 멈춘다.</summary>
    public void MoveTo(Vector3 point)
    {
        _followTarget = null;
        _destination = point;
    }

    private void Update()
    {
        if (!IsActive)
        {
            return;
        }

        Move(Time.deltaTime);

        _elapsed += Time.deltaTime;
        while (_elapsed >= _nextTickTime && _nextTickTime <= _duration)
        {
            Tick();
            _nextTickTime += _interval;
        }

        if (_elapsed >= _duration)
        {
            End();
        }
    }

    private void Move(float deltaTime)
    {
        if (_destination.HasValue)
        {
            _center = Vector3.MoveTowards(_center, _destination.Value, _moveSpeed * deltaTime);
            if ((_center - _destination.Value).sqrMagnitude < 0.0001f)
            {
                _destination = null;
            }
        }
        else if (_followTarget != null)
        {
            if (_followTarget is not Component component || component == null || !_followTarget.IsAlive)
            {
                _followTarget = null;
                return;
            }

            Vector3 goal = component.transform.position;
            goal.y = _center.y;
            _center = Vector3.MoveTowards(_center, goal, _followSpeed * deltaTime);
        }

        Place();
    }

    private void Tick()
    {
        float damage = _context.Value(SkillKeys.TickDamage);
        SkillTargeting.FindEnemies(_context.Caster, _center, _radius, _targets);
        foreach (IDamageable target in _targets)
        {
            SkillDamage.Deal(_context, target, damage, DamageKind.SkillTick);
        }
    }

    private void Place()
    {
        transform.position = _center + Vector3.up * _height;
    }

    private void End()
    {
        IsActive = false;
        foreach (ParticleSystem particles in GetComponentsInChildren<ParticleSystem>())
        {
            particles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        Destroy(gameObject, LingerTime);
    }
}
