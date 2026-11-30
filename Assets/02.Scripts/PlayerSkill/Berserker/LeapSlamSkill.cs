using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 Q 도약 강타: 선딜 후 조준 지점(최대 Range)으로 LeapTime 동안 최고 높이 LeapHeight로 뛰어올라
/// (LeapApexRatio 시점에 정점, 오르기는 느리게·떨어지기는 빠르게),
/// 착지 지점 Radius 안의 적에게 피해와 경직을 준다.
/// 몸을 옮기는 일(착지 지점 고르기, 벽 넘기 막기, 경로)은 PlayerMovement.ArcLeap이 맡고, 이 스킬은 수치·연출·피해만 다룬다.
/// </summary>
public class LeapSlamSkill : SkillBehaviour
{
    [Header("착지 이펙트 (재생이 끝나면 스스로 사라진다)")]
    [Tooltip("떨어지기 시작할 때(정점) 착지 지점에 재생하는 전조: 커지는 그림자, 떨리는 자갈, 밀려나는 먼지")]
    [SerializeField] private GameObject _landingAnticipation;
    [SerializeField] private GameObject _landingShockwave;
    [SerializeField] private GameObject _landingRocks;
    [Tooltip("특성 \"착지 분화구\"의 둔화 지대 바닥 표시. 비어 있으면 지대만 생기고 보이지 않는다")]
    [SerializeField] private GameObject _craterZone;
    [Tooltip("특성 \"착지 분화구\" 지대 안의 적에게 거는 둔화 효과 (발밑 균열·불씨 연출). 비어 있으면 공용 둔화로 건다")]
    [SerializeField] private StatusDef _craterSlowStatus;
    [Tooltip("특성 \"묵직한 착지\"처럼 경직 시간이 기본보다 길 때 착지 지점에 더 띄우는 풍성한 먼지 (경직이 길어진 비율만큼 키운다)")]
    [SerializeField] private GameObject _heavyLandingDust;

    private readonly List<IDamageable> _targets = new();
    private GameObject _anticipation;
    private PlayerAim _aim;

    protected override void Awake()
    {
        base.Awake();
        _aim = GetComponent<PlayerAim>();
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

        // 11/29 (송재현): 뛰어오르는 소리는 선딜이 끝나 몸이 뜨는 순간에 낸다 (착지 소리는 Slam)
        SoundManager.Play(SoundId.Skill_LeapSlam_Jump, transform.position, gameObject);
        float leapTime = context.Value(SkillKeys.LeapTime);
        float apex = Mathf.Clamp(context.Value(SkillKeys.LeapApexRatio), 0.05f, 0.95f);
        // PlayerMovement가 없는 몸이면 제자리에서 내려찍는다
        Vector3 end = Movement != null
            ? Movement.ArcLeap(context.AimPoint, context.Value(SkillKeys.Range), leapTime, context.Value(SkillKeys.LeapHeight), apex)
            : transform.position;

        // 정점에서 착지 지점에 전조 이펙트를 띄운다. 착지 전에 스스로 사라져도 다시 만들지 않는다
        bool anticipated = false;
        for (float elapsed = 0f; elapsed < leapTime; elapsed += Time.deltaTime)
        {
            if (!anticipated && elapsed >= leapTime * apex)
            {
                anticipated = true;
                _anticipation = SpawnEffect(_landingAnticipation, end);
            }

            yield return null;
        }

        // 몸은 물리 프레임에 맞춰 움직이므로 실제로 착지할 때까지 기다린다
        while (Movement != null && Movement.IsArcLeaping)
        {
            yield return null;
        }

        _anticipation = null;   // landed: let it finish on its own
        SpawnEffect(_landingShockwave, end);
        SpawnEffect(_landingRocks, end);
        SpawnHeavyDust(context, end);
        Slam(context, end);

        yield return new WaitForSeconds(context.Value(SkillKeys.Recovery));
    }

    // 공중에서 사망·붙잡힘 등으로 끊기면 착지하지 않으므로 도약을 멈추고 전조 이펙트를 지운다 (시전 중에는 회피가 막혀 있다)
    // 방향 유지도 풀어, 끊긴 뒤 회피·이동 방향으로 바로 돌 수 있게 한다
    protected override void OnFinished()
    {
        if (Movement != null)
        {
            Movement.CancelArcLeap();
        }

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

    // 특성 "묵직한 착지": 경직이 기본보다 길면 착지 먼지를 더 풍성하게 띄운다 (길어진 비율만큼 크게, 최대 2배)
    private void SpawnHeavyDust(in SkillCastContext context, Vector3 position)
    {
        float stagger = context.Value(SkillKeys.StaggerTime);
        float baseStagger = context.Skill != null ? context.Skill.Get(SkillKeys.StaggerTime, context.Rank, stagger) : stagger;
        if (_heavyLandingDust == null || baseStagger <= 0f || stagger <= baseStagger + 0.01f)
        {
            return;
        }

        GameObject dust = SpawnEffect(_heavyLandingDust, position);
        dust.transform.localScale *= Mathf.Clamp(stagger / baseStagger, 1f, 2f);
    }

    private static GameObject SpawnEffect(GameObject prefab, Vector3 position)
    {
        return prefab != null ? Instantiate(prefab, position, Quaternion.identity) : null;
    }

    private void Slam(in SkillCastContext context, Vector3 center)
    {
        // 11/28 (송재현): 착지 소리 (큐는 있었지만 부르는 곳이 없었다)
        // 11/29: 착지 소리는 우클릭 강타와 똑같이 낸다 (휘두름 + 강타 맞는 소리, StrikeHeavy와 같은 조합)
        SoundManager.Play(SoundId.Player_HeavySwing, center, gameObject);
        SoundManager.Play(SoundId.Player_HeavyHit, center, gameObject);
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
                       context.Value(SkillKeys.CraterDuration), context.Value(SkillKeys.CraterSlow), _craterZone, _craterSlowStatus);

        // 적중했을 때만 카메라가 아래로 쿵 내려앉는다
        if (hit)
        {
            CameraShake.Play(ShakeKind.LeapSlam, gameObject, center, Vector3.down);
        }
    }
}
