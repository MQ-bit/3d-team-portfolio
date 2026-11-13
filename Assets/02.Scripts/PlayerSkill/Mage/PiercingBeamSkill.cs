using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 메이지 R 관통 광선: Windup 뒤 최대 Duration 동안 길이 Range·폭 Width의 광선을 쏜다.
/// 광선은 벽에 닿기 전까지 경로의 적을 모두 관통하고, TickInterval마다 TickDamage를 최대 MaxTicks번 준다.
/// 방향은 커서를 초당 TurnSpeed도까지 따라가고, 시전 중에는 MoveSpeedMul 속도로 움직인다.
/// 커서는 PlayerAim이 있으면 매 프레임 읽고, 없으면(동료) 시전할 때의 조준 지점을 쓴다.
/// </summary>
public class PiercingBeamSkill : SkillBehaviour
{
    private const float BeamHeight = 1f;
    // 광선 판정 상자의 위아래 반높이 (키 큰 적과 작은 적을 모두 맞히도록 넉넉하게)
    private const float BeamHalfHeight = 1f;
    // 광선 이펙트의 기준 길이 (프리팹의 선·불꽃 범위가 이 길이에 맞춰져 있다)
    private const float EffectLength = 10f;

    [SerializeField] private GameObject _beamPrefab;

    private readonly List<IDamageable> _targets = new();
    private PlayerAim _aim;
    private GameObject _beam;
    private LineRenderer _beamLine;
    private Transform _beamSparks;
    private SpellPreparation _preparation;

    // 마법 준비가 있으면 발사 모션은 준비를 마친 뒤에 재생한다
    protected override bool DeferMotion => _preparation != null;

    protected override void Awake()
    {
        base.Awake();
        _aim = GetComponent<PlayerAim>();
        _preparation = GetComponent<SpellPreparation>();
    }

    // 준비 모션을 따로 보여 주면 발사 모션은 광선 시간에만 맞춘다
    protected override float GetMotionDuration(in SkillCastContext context)
    {
        float duration = context.Value(SkillKeys.Duration);
        return _preparation != null ? duration : context.Value(SkillKeys.Windup) + duration;
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        SetMoveSpeedScale(context.Value(SkillKeys.MoveSpeedMul, 1f));

        yield return SpellPreparation.Wait(_preparation, this, context.Value(SkillKeys.Windup),
                                           () => PlayCastMotion(context));

        Vector3 direction = Flatten(context.AimPoint - transform.position, transform.forward);
        SpawnBeam();

        float duration = context.Value(SkillKeys.Duration);
        float interval = Mathf.Max(0.05f, context.Value(SkillKeys.TickInterval));
        int maxTicks = Mathf.RoundToInt(context.Value(SkillKeys.MaxTicks));
        float turnRadians = context.Value(SkillKeys.TurnSpeed) * Mathf.Deg2Rad;
        float nextTickTime = 0f;
        int ticks = 0;

        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            Vector3 aimPoint = _aim != null ? _aim.AimPoint : context.AimPoint;
            Vector3 desired = Flatten(aimPoint - transform.position, direction);
            direction = Vector3.RotateTowards(direction, desired, turnRadians * Time.deltaTime, 0f);

            Vector3 origin = transform.position + Vector3.up * BeamHeight;
            float length = SkillTargeting.GetBlockedDistance(gameObject, origin, direction, context.Value(SkillKeys.Range));
            PlaceBeam(origin, direction, length);

            if (elapsed >= nextTickTime && (maxTicks <= 0 || ticks < maxTicks))
            {
                Tick(context, origin, direction, length);
                ticks++;
                nextTickTime += interval;
            }

            yield return null;
        }
    }

    protected override void OnFinished()
    {
        if (_preparation != null)
        {
            _preparation.Abort();
        }

        if (_beam != null)
        {
            Destroy(_beam);
            _beam = null;
        }
    }

    private void Tick(in SkillCastContext context, Vector3 origin, Vector3 direction, float length)
    {
        var halfExtents = new Vector3(context.Value(SkillKeys.Width) * 0.5f, BeamHalfHeight, length * 0.5f);
        SkillTargeting.FindEnemiesInBox(gameObject, origin + direction * (length * 0.5f), halfExtents,
                                        Quaternion.LookRotation(direction), _targets);

        float damage = context.Value(SkillKeys.TickDamage);
        foreach (IDamageable target in _targets)
        {
            SkillDamage.Deal(context, target, damage, DamageKind.SkillTick);
        }
    }

    private void SpawnBeam()
    {
        if (_beamPrefab == null)
        {
            return;
        }

        _beam = Instantiate(_beamPrefab);
        _beamLine = _beam.GetComponentInChildren<LineRenderer>();
        _beamSparks = _beam.transform.Find("BeamSparks");
    }

    // 이펙트를 광선 시작점·방향에 맞추고, 벽에 막혀 짧아지면 선과 불꽃 범위도 그 길이로 줄인다
    private void PlaceBeam(Vector3 origin, Vector3 direction, float length)
    {
        if (_beam == null)
        {
            return;
        }

        _beam.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(direction));
        if (_beamLine != null && _beamLine.positionCount >= 2)
        {
            _beamLine.SetPosition(_beamLine.positionCount - 1, Vector3.forward * length);
        }

        if (_beamSparks != null)
        {
            _beamSparks.localPosition = Vector3.forward * (length * 0.5f);
            _beamSparks.localScale = new Vector3(1f, 1f, length / EffectLength);
        }
    }

    private static Vector3 Flatten(Vector3 vector, Vector3 fallback)
    {
        vector.y = 0f;
        return vector.sqrMagnitude > 0.0001f ? vector.normalized : fallback;
    }
}
