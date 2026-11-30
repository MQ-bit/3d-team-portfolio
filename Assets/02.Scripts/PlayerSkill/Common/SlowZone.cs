using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 바닥에 남는 둔화 지대. 유지되는 동안 안에 있는 적에게 짧은 둔화를 계속 다시 건다 (나가면 곧 풀린다). 통행은 막지 않는다.
/// 특수 몬스터의 둔화 면역은 받는 쪽(IStatusFilter)이 정한다.
/// 예) 광전사 Q 추가 특성 "착지 분화구".
/// </summary>
public class SlowZone : MonoBehaviour
{
    // 둔화를 다시 거는 간격과, 지대를 나간 뒤 둔화가 남는 여유 (판정 여유값)
    private const float RefreshInterval = 0.2f;
    private const float LingerSeconds = 0.15f;

    private readonly List<IDamageable> _targets = new();

    private GameObject _caster;
    private SkillData _skill;
    private StatusDef _status;
    private float _radius;
    private float _speedMultiplier;
    private float _endTime;
    private float _nextRefresh;

    /// <summary>
    /// center에 radius 크기의 지대를 seconds 동안 둔다. slowRatio는 이동 속도 감소 비율 (0.25 = 25% 감소).
    /// visual이 있으면 지대의 자식으로 만들어 지대가 사라질 때 같이 지운다 (바닥 표시 연출).
    /// status가 있으면 그 효과(종류가 Slow인 StatusDef)로 걸어 지대 전용 연출을 붙이고, 없으면 공용 둔화로 건다.
    /// </summary>
    public static void Spawn(GameObject caster, SkillData skill, Vector3 center, float radius, float seconds, float slowRatio,
                             GameObject visual = null, StatusDef status = null)
    {
        if (seconds <= 0f || radius <= 0f || slowRatio <= 0f)
        {
            return;
        }

        SlowZone zone = new GameObject(nameof(SlowZone)).AddComponent<SlowZone>();
        zone.transform.position = center;
        if (visual != null)
        {
            Instantiate(visual, center, Quaternion.identity, zone.transform);
        }

        zone._caster = caster;
        zone._skill = skill;
        zone._status = status;
        zone._radius = radius;
        zone._speedMultiplier = Mathf.Clamp01(1f - slowRatio);
        zone._endTime = Time.time + seconds;
    }

    private void Update()
    {
        if (Time.time >= _endTime)
        {
            Destroy(gameObject);
            return;
        }

        if (Time.time < _nextRefresh)
        {
            return;
        }

        _nextRefresh = Time.time + RefreshInterval;
        SkillTargeting.FindEnemies(_caster, transform.position, _radius, _targets);
        foreach (IDamageable target in _targets)
        {
            if (target is Component component && component.TryGetComponent(out IStatusReceiver receiver))
            {
                float seconds = RefreshInterval + LingerSeconds;
                receiver.Apply(_status != null
                    ? new StatusEffect(_status, seconds, _caster, _speedMultiplier, _skill)
                    : new StatusEffect(StatusType.Slow, seconds, _speedMultiplier, _caster, _skill));
            }
        }
    }
}
