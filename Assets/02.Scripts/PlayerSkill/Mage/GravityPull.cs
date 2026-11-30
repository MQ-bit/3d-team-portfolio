using System.Collections.Generic;
using BoneBreaker;
using BoneBreaker.Enemy;
using UnityEngine;

/// <summary>
/// 블랙홀 중력: 켜져 있는 동안 반경 안의 적을 이 오브젝트 쪽으로 끌어당긴다 (마력 구체에 붙인다).
/// 가까울수록 세게 끌고(가장자리 0.25배 → 중심 쪽 최대 속도), 중심 가까이(StopDistance)에서는 더 끌지 않는다.
/// 적의 IDisplaceable로 옮긴다 (NavMesh·벽 앞에서 멈추는 처리와 끌림 면역은 적이 한다).
/// 적마다 TugSeconds 동안 이어지는 "한 번 잡아당기기"를 반복한다: 적의 끌림 모션(Pulled)은 한 번 재생하고 끝나는 클립이라,
/// 짧은 간격으로 계속 부르면 첫 0.4초 뒤 마지막 자세로 굳은 채 끌려간다. 클립보다 긴 간격으로 끊어 부르면 잡아당길 때마다 모션이 다시 나온다.
/// 다른 스킬이 밀어내는 중인 적(마력 폭풍 넉백 등)은 그 이동이 끝날 때까지 끌지 않는다 (덮어써서 넉백을 지우지 않게).
/// SetEndTime으로 끝날 시각을 알려 주면, 그 직전 PulledClipSeconds 동안은 새로 잡아당기지 않는다:
/// 끌림 모션이 남아 있으면 적이 폭발 피해에 피격 모션을 보이지 못하기 때문이다.
/// SetTickDamage로 피해를 정하면 끌어당기는 동안 반경 안의 적에게 일정 간격으로 약한 지속 피해(SkillTick)를 준다.
/// 끌림 면역인 적도 반경 안에 있으면 지속 피해는 받는다.
/// </summary>
public class GravityPull : MonoBehaviour
{
    // 반경 안의 적을 다시 찾는 간격. 새로 들어온 적은 이 간격 안에 첫 당김을 받는다
    private const float Interval = 0.1f;
    // 한 번 잡아당기는 시간. 적 끌림 클립(Dodge_Forward 0.4초)보다 길어야 당길 때마다 모션이 처음부터 다시 나온다 (클립 길이 기준 연출 값)
    private const float TugSeconds = 0.5f;
    // 적 끌림 클립 길이. 끝나기 이만큼 전부터는 새로 당기지 않아 폭발 순간 피격 모션이 보이게 한다 (애니메이션 클립 길이)
    private const float PulledClipSeconds = 0.4f;
    // 이보다 짧게 남은 당김은 하지 않는다 (판정 여유값)
    private const float MinTugSeconds = 0.05f;
    private const float StopDistance = 0.5f;
    private const float MinTickInterval = 0.05f;

    private readonly List<IDamageable> _targets = new();
    // 적마다 지금 당김이 끝나는 시각 (다음 당김 시각)
    private readonly Dictionary<IDamageable, float> _tugEnds = new();
    private readonly List<IDamageable> _stale = new();
    private GameObject _caster;
    private float _radius;
    private float _maxSpeed;
    private float _nextTime;
    private float _endTime = float.PositiveInfinity;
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
        _endTime = float.PositiveInfinity;
        _tugEnds.Clear();
        _visual = GetComponent<BlackHoleVfx>();
        enabled = radius > 0f;
    }

    /// <summary>끌어당김이 끝날 것으로 보이는 시각 (구체가 터질 시각). 그 직전에는 새로 당기지 않는다.</summary>
    public void SetEndTime(float time)
    {
        _endTime = time;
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

        float now = Time.time;
        // 끝나기 직전에는 새로 당기지 않는다: 끌림 모션이 남아 있으면 폭발에 피격 모션이 막힌다
        float lastStart = _endTime - PulledClipSeconds;
        if (now > lastStart)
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

            bool tugging = _tugEnds.TryGetValue(target, out float tugEnd) && now < tugEnd;
            if (tugging)
            {
                continue;
            }

            // 내 당김이 아닌 이동(다른 스킬의 넉백·끌어당김) 중이면 그게 끝날 때까지 기다린다
            if (component.TryGetComponent(out EnemyController enemy) && enemy.Motor != null && enemy.Motor.IsDisplaced)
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

            float seconds = Mathf.Min(TugSeconds, _endTime - now);
            if (seconds < MinTugSeconds)
            {
                continue;
            }

            float strength = 1f - Mathf.Clamp01(distance / _radius);
            float step = Mathf.Min(_maxSpeed * Mathf.Lerp(0.25f, 1f, strength) * seconds, distance - StopDistance);
            // 궁극기라 끌림 면역인 특수 몬스터(브루트)도 끌어당긴다 (11/30 핫픽스)
            displaceable.Displace(toCenter / distance, step, seconds, DisplaceKind.ForcedPull);
            _tugEnds[target] = now + seconds;
            if (_visual != null)
            {
                _visual.EmitPull(component.transform.position);
            }
        }

        ForgetLeftTargets(now);
    }

    // 반경을 벗어났거나 죽은 적의 기록을 지운다 (끝난 당김만)
    private void ForgetLeftTargets(float now)
    {
        _stale.Clear();
        foreach (KeyValuePair<IDamageable, float> pair in _tugEnds)
        {
            if (now >= pair.Value && !_targets.Contains(pair.Key))
            {
                _stale.Add(pair.Key);
            }
        }

        foreach (IDamageable target in _stale)
        {
            _tugEnds.Remove(target);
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
