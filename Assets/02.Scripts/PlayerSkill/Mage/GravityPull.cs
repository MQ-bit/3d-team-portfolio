using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 블랙홀 중력: 켜져 있는 동안 반경 안의 적을 이 오브젝트 쪽으로 서서히 끌어당긴다 (마력 구체에 붙인다).
/// 가까울수록 세게 끌고(가장자리 0 → 중심 쪽 최대 속도), 중심 가까이(StopDistance)에서는 더 끌지 않는다.
/// 적의 IDisplaceable로 짧은 간격마다 조금씩 옮긴다 (NavMesh·벽 앞에서 멈추는 처리와 끌림 면역은 적이 한다).
/// SetTickDamage로 피해를 정하면 끌어당기는 동안 반경 안의 적에게 일정 간격으로 약한 지속 피해(SkillTick)를 준다.
/// 끌림 면역인 적도 반경 안에 있으면 지속 피해는 받는다.
/// </summary>
public class GravityPull : MonoBehaviour
{
    // 끌어당김을 다시 계산하는 간격. 매번 그 시간 동안의 이동을 맡긴다
    private const float Interval = 0.1f;
    private const float StopDistance = 0.5f;
    private const float MinTickInterval = 0.05f;

    private readonly List<IDamageable> _targets = new();
    private GameObject _caster;
    private float _radius;
    private float _maxSpeed;
    private float _nextTime;
    // 같은 오브젝트에 블랙홀 연출이 있으면 끌려가는 적에게서 빨려 드는 먼지를 띄운다
    private BlackHoleVfx _visual;

    private SkillCastContext _tickContext;
    private float _tickDamage;
    private float _tickInterval;
    private float _nextTickTime;

    /// <summary>caster의 적을 radius 안에서 최대 maxSpeed(m/s)로 끌어당기기 시작한다.</summary>
    public void Begin(GameObject caster, float radius, float maxSpeed)
    {
        _caster = caster;
        _radius = radius;
        _maxSpeed = maxSpeed;
        _nextTime = 0f;
        _visual = GetComponent<BlackHoleVfx>();
        enabled = radius > 0f;
    }

    /// <summary>끌어당기는 동안 interval초마다 반경 안의 적에게 damage를 준다. 첫 피해는 interval초 뒤에 들어간다.</summary>
    public void SetTickDamage(in SkillCastContext context, float damage, float interval)
    {
        _tickContext = context;
        _tickDamage = damage;
        _tickInterval = Mathf.Max(MinTickInterval, interval);
        _nextTickTime = Time.time + _tickInterval;
    }

    private void Update()
    {
        if (_caster == null)
        {
            return;
        }

        if (Time.time >= _nextTime)
        {
            _nextTime = Time.time + Interval;
            Pull();
        }

        if (_tickDamage > 0f && Time.time >= _nextTickTime)
        {
            _nextTickTime += _tickInterval;
            Tick();
        }
    }

    private void Pull()
    {
        if (_maxSpeed <= 0f)
        {
            return;
        }

        Vector3 center = transform.position;
        SkillTargeting.FindEnemies(_caster, center, _radius, _targets);
        foreach (IDamageable target in _targets)
        {
            if (target is not Component component || !component.TryGetComponent(out IDisplaceable displaceable))
            {
                continue;
            }

            Vector3 toCenter = center - component.transform.position;
            toCenter.y = 0f;
            float distance = toCenter.magnitude;
            if (distance <= StopDistance)
            {
                continue;
            }

            float strength = 1f - Mathf.Clamp01(distance / _radius);
            float step = Mathf.Min(_maxSpeed * Mathf.Lerp(0.25f, 1f, strength) * Interval, distance - StopDistance);
            displaceable.Displace(toCenter / distance, step, Interval);
            if (_visual != null)
            {
                _visual.EmitPull(component.transform.position);
            }
        }
    }

    private void Tick()
    {
        SkillTargeting.FindEnemies(_caster, transform.position, _radius, _targets);
        foreach (IDamageable target in _targets)
        {
            SkillDamage.Deal(_tickContext, target, _tickDamage, DamageKind.SkillTick);
        }
    }
}
