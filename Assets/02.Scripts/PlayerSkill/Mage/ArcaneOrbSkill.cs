using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 메이지 R 마력 구체(궁극기, 마법 구슬 3개): Windup 뒤 마법사 둘레의 구슬 3개가 모두 손앞으로 날아와 하나로 모이고,
/// 그 자리에서 블랙홀 같은 구체가 조준 방향으로 날아간다. 조준은 방향만 정한다: ProjectileSpeed로 느리게 Range까지 직선으로 날아가며(늘 같은 시간)
/// 적은 관통하고, 벽에 막혀 더 못 갈 때만 일찍 멈춰 그 자리에서 폭발한다. 경사로에서는 지면에서 같은 높이를 지키며 경사를 타고 오르내리고,
/// 원반·렌즈와 폭발도 그 경사면과 나란히 눕는다 (SkillProjectile.FollowGround, BlackHoleVfx.GroundNormal). 날아가는 동안 PullRadius 안의 적을 최대 PullSpeed로 구체 쪽으로 끌어당긴다(GravityPull),
/// 그동안 TickInterval마다 TickDamage의 약한 지속 피해를 준다. 마무리 피해는 폭발 한 번이다.
/// 조작 중인 캐릭터가 쏘면 카메라가 구체를 따라가다가, 폭발을 잠깐 보여 준 뒤 캐릭터에게 돌아온다(CameraFocus).
/// 궁극기라서 시전(캐스팅)이 준비 → 구체 비행 → 폭발 뒤 잠깐까지 이어진다: 그동안 마법사는 움직이지 못하고 회피·다른 마법도 쓸 수 없다.
/// 준비 중에 피해를 받으면 끊기고 구슬 3개를 돌려받는다 (SpellPreparation). 쏜 뒤에는 피해를 받아도 끊기지 않는다.
/// 실제 비행 거리가 MinDistance 이하면 MinDamage·MinRadius, MaxDistance 이상이면 MaxDamage·MaxRadius이고 그 사이는 거리에 비례한다.
/// 폭발 피해는 한 번만 준다. 구체는 손앞의 작은 점에서 날아가며 빠르게 부풀어 오른다 (연출).
/// </summary>
public class ArcaneOrbSkill : SkillBehaviour
{
    private const float OrbRadius = 0.3f;
    private const float MuzzleHeight = 1f;
    private const float MuzzleForward = 0.6f;
    // 구체 크기 연출: 손앞의 작은 점(StartOrbScale)에서 GrowDistance만큼 날아가는 동안 MaxOrbScale까지 빠르게 부푼다
    private const float StartOrbScale = 0.25f;
    private const float MaxOrbScale = 2.4f;
    private const float GrowDistance = 3f;
    // 폭발 프리팹은 루트가 바닥 위 0.6m에 있다
    private const float ExplosionHeight = 0.6f;
    // 구체가 터진 뒤 카메라가 그 자리에 머무는 시간 (연출)
    private const float CameraHoldSeconds = 0.4f;
    // 사거리 끝에서 터진 구체의 비행 거리가 스텝 오차로 조금 모자라도 최대 거리로 본다 (판정 여유값)
    private const float ShakeDistanceMargin = 0.05f;
    // 구체가 사거리 끝까지 날아갈 시간보다 이만큼 더 기다려도 터지지 않으면 시전을 끝낸다 (판정 여유값)
    private const float FlightTimeoutMargin = 1f;
    // 시전 중 조준 방향 유지를 매 프레임 이만큼 앞으로 늘린다 (끝나면 곧 풀린다)
    private const float FacingHoldRefresh = 0.1f;
    // 가속 왜곡 띠가 다 자란 구체 중심에서 양옆으로 벌어지는 거리(m). 밝은 원반(반지름 약 4m)의 가장자리에 걸친다 (연출 파라미터)
    private const float SwiftWakeSideOffset = 3.8f;

    [SerializeField] private GameObject _orbPrefab;
    [SerializeField] private GameObject _explosionPrefab;
    [Tooltip("특성 \"가속하는 특이점\"처럼 구체가 기본보다 빠를 때 원반 양옆에 한 줄씩 붙이는 투명 왜곡 띠 (TrailRenderer, 뒤 화면을 휘게 그린다). 비우면 없다")]
    [SerializeField] private TrailRenderer _swiftWake;

    private readonly List<IDamageable> _targets = new();
    private SpellPreparation _preparation;
    private PlayerAim _aim;
    private MageOrbMana _mana;
    // 마법사 둘레의 구슬 3개를 손앞으로 날려 보내 구체로 모은다 (없으면 구체가 바로 생긴다)
    private MageOrbLaunch _orbLaunch;
    private readonly List<MageOrbLaunch.Launch> _gathering = new();
    private readonly List<Coroutine> _gatherFlights = new();
    // 카메라가 따라가는 구체. 시전이 끝나거나 끊기면(사망·붙잡힘·비활성화) OnFinished가 캐릭터에게 돌려준다
    private Transform _cameraOrb;

    // 마법 준비가 있으면 발사 모션은 준비를 마친 뒤에 재생한다
    protected override bool DeferMotion => _preparation != null;

    // 궁극기는 시전이 끝날 때까지(구체가 터질 때까지) 회피로 끊을 수 없다
    public override bool BlocksDodge => IsCasting;

    protected override void Awake()
    {
        base.Awake();
        _preparation = GetComponent<SpellPreparation>();
        _aim = GetComponent<PlayerAim>();
        _mana = GetComponent<MageOrbMana>();
        _orbLaunch = GetComponent<MageOrbLaunch>();
    }

    protected override void OnFinished()
    {
        if (_preparation != null)
        {
            _preparation.Abort();
        }

        // 구슬을 모으던 중에 끊기면 날던 구슬을 지우고, 이미 꺼낸 구슬도 돌려준다
        AbortGathering();

        // 구체를 쏘기 전에 끊기면(준비 중 피격 등) 잡아 둔 구슬을 돌려준다
        if (_mana != null)
        {
            _mana.RefundReserved();
        }

        // 정상 종료(폭발을 보여 준 뒤)든 끊김(사망·붙잡힘)이든 카메라를 캐릭터에게 돌려준다
        if (_cameraOrb != null)
        {
            CameraFocus.Release(_cameraOrb);
            _cameraOrb = null;
        }
    }

    private void AbortGathering()
    {
        foreach (Coroutine flight in _gatherFlights)
        {
            if (flight != null)
            {
                StopCoroutine(flight);
            }
        }

        _gatherFlights.Clear();
        foreach (MageOrbLaunch.Launch launch in _gathering)
        {
            if (_orbLaunch != null)
            {
                _orbLaunch.Abort(launch);
            }

            if (launch.Flyer != null)
            {
                Destroy(launch.Flyer);
            }

            if (_mana != null && launch.Source != null)
            {
                _mana.Refund(launch.Source);
            }
        }

        _gathering.Clear();
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        // 준비부터 구체가 터지고 카메라가 돌아올 때까지 제자리에 선다
        SetMoveSpeedScale(0f);
        // 구체를 쏠 방향으로 몸을 돌리고, 준비하는 동안 그 방향을 유지한다
        SkillFacing.FaceAim(_aim, transform.position, context.AimPoint, context.Value(SkillKeys.Windup));

        yield return SpellPreparation.Wait(_preparation, this, context.Value(SkillKeys.Windup),
                                           () => PlayCastMotion(context));

        // 조준은 방향만 정한다: 구체는 늘 같은 속도로 Range까지(같은 시간 동안) 날아가고, 벽에 막혀야만 일찍 멈춘다
        Vector3 direction = context.AimPoint - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
        {
            direction = transform.forward;
        }

        direction.Normalize();
        SkillCastContext cast = context;
        Vector3 muzzle = transform.position + Vector3.up * MuzzleHeight + direction * MuzzleForward;

        // 준비 뒤에도 시전이 끝날 때까지 쏜 방향을 바라본다 (이동 입력으로 제자리에서 돌지 않게)
        SkillFacing.FaceAim(_aim, transform.position, transform.position + direction, FacingHoldRefresh);

        // 궁극기는 마법 구슬 3개를 모두 손앞으로 날려 보내 하나의 마력 구체로 모은다
        yield return GatherOrbs(muzzle);

        var orb = SkillProjectile.Spawn(_orbPrefab, muzzle);
        orb.PierceEnemies = true;
        // 특성(거대한 특이점 등)으로 끌어당김 반경이 바뀌면 구체·원반을 같은 비율로 키워 보이는 범위를 판정에 맞춘다
        float pullScale = SizeRatio(cast, SkillKeys.PullRadius);
        orb.transform.localScale = Vector3.one * (StartOrbScale * pullScale);
        // 경사면을 따라 날 때 원반·렌즈도 그 면과 나란히 눕힌다
        BlackHoleVfx blackHole = orb.GetComponent<BlackHoleVfx>();
        TrailRenderer[] wakes = AttachSwiftWakes(cast, orb.transform, direction);
        float wakeWidth = wakes != null ? wakes[0].widthMultiplier : 0f;
        orb.Moved += projectile =>
        {
            projectile.transform.localScale = Vector3.one * (OrbScale(projectile.Traveled) * pullScale);
            // 왜곡 띠도 구체가 부푸는 만큼 넓어진다 (손앞의 작은 점에서 넓은 띠가 나오지 않게). 옆으로 벌어진 거리는 구체 크기를 따라간다
            if (wakes != null)
            {
                foreach (TrailRenderer wake in wakes)
                {
                    wake.widthMultiplier = wakeWidth * OrbScale(projectile.Traveled) / MaxOrbScale * pullScale;
                }
            }

            if (blackHole != null)
            {
                blackHole.GroundNormal = projectile.GroundNormal;
            }
        };

        GravityPull pull = orb.gameObject.AddComponent<GravityPull>();
        pull.Begin(gameObject, cast.Value(SkillKeys.PullRadius), cast.Value(SkillKeys.PullSpeed));
        // 빨아들이는 동안 약한 지속 피해, 마무리는 폭발 한 번
        pull.SetTickDamage(cast, cast.Value(SkillKeys.TickDamage), cast.Value(SkillKeys.TickInterval));
        // 11/28 (송재현): 빨아들이는 동안 구체를 따라가는 소리 (큐는 있었지만 부르는 곳이 없었다). 터지거나 끊기면 끈다
        SoundHandle pullSound = SoundManager.PlayLoop(SoundId.Skill_Orb_Pull, orb.gameObject, gameObject);

        // 조작 중인 캐릭터가 쏜 구체만 카메라가 따라간다 (동료가 쏜 구체는 화면을 뺏지 않는다)
        // 카메라를 돌려주는 것은 OnFinished가 맡는다 (폭발을 보여 준 뒤, 또는 사망·붙잡힘으로 끊긴 순간)
        if (TryGetComponent(out PlayerSkill caster) && caster.IsControlled)
        {
            _cameraOrb = orb.transform;
            CameraFocus.Follow(_cameraOrb);
        }

        bool arrived = false;
        float speed = cast.Value(SkillKeys.ProjectileSpeed);
        float range = cast.Value(SkillKeys.Range);
        orb.LaunchStraight(gameObject, direction, speed, range, OrbRadius,
                           (point, _) =>
                           {
                               arrived = true;
                               pull.enabled = false;
                               SoundManager.Stop(pullSound);
                               // 왜곡 띠는 구체와 함께 지워지지 않고 남은 꼬리가 마저 사라진다
                               if (wakes != null)
                               {
                                   foreach (TrailRenderer wake in wakes)
                                   {
                                       wake.transform.SetParent(null, true);
                                       wake.emitting = false;
                                       Destroy(wake.gameObject, wake.time);
                                   }
                               }

                               // 구체는 발밑 지면에서 MuzzleHeight 높이를 지키며 날았으므로 그 아래가 폭발 지점의 지면이다
                               Explode(cast, point - Vector3.up * MuzzleHeight, orb.GroundNormal, orb.Traveled);
                           });
        // 경사로에서도 지면과 나란히, 경사를 타고 오르내리며 난다
        orb.FollowGround(MuzzleHeight);
        // 사거리 끝에서 터질 시각을 알려 둔다: 그 직전에는 새로 끌어당기지 않아 폭발 순간 적의 피격 모션이 보인다 (벽에 막혀 일찍 터지면 끌림 모션이 남을 수 있다)
        if (speed > 0f)
        {
            pull.SetEndTime(Time.time + range / speed);
        }

        // 시전은 구체가 터지고 폭발을 보여 준 뒤에 끝난다 (그동안 이동·다른 스킬 불가).
        // 구체가 밖에서 지워졌거나 속도 값이 잘못돼 사거리 끝까지 갈 시간이 지나도 터지지 않으면 시전을 끝낸다 (이동·회피가 영영 잠기지 않게)
        float timeout = speed > 0f ? range / speed + FlightTimeoutMargin : FlightTimeoutMargin;
        float elapsed = 0f;
        while (!arrived && orb != null && elapsed < timeout)
        {
            if (_aim != null)
            {
                _aim.Hold(FacingHoldRefresh);
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        // 터지지 않고 끝났을 때(시간 초과·구체가 밖에서 지워짐)도 끌어당기는 소리를 끈다
        SoundManager.Stop(pullSound);

        if (!arrived)
        {
            Debug.LogWarning($"[ArcaneOrbSkill] {name}: 마력 구체가 {timeout:0.##}초 안에 터지지 않아 시전을 끝냅니다.", this);
            if (orb != null)
            {
                Destroy(orb.gameObject);
            }

            yield break;
        }

        yield return new WaitForSeconds(CameraHoldSeconds);
    }

    // 잡아 둔 구슬을 모두 동시에 point로 날려 보내고, 다 모일 때까지 기다린다 (구슬 발사가 없으면 그냥 쓴다)
    private IEnumerator GatherOrbs(Vector3 point)
    {
        if (_mana == null)
        {
            yield break;
        }

        if (_orbLaunch != null)
        {
            // 날아가는 구슬은 끊기면 OnFinished(AbortGathering)가 지우고 돌려준다. 다 모인 뒤에 목록을 비워 돌려주지 않게 한다
            _gathering.Clear();
            _gatherFlights.Clear();
            int count = _mana.ReservedCount;
            for (int i = 0; i < count; i++)
            {
                var launch = new MageOrbLaunch.Launch();
                _gathering.Add(launch);
                _gatherFlights.Add(StartCoroutine(_orbLaunch.Fly(point, StartOrbScale, false, launch)));
            }

            foreach (MageOrbLaunch.Launch launch in _gathering)
            {
                while (launch.Source != null && !launch.Arrived)
                {
                    if (_aim != null)
                    {
                        _aim.Hold(FacingHoldRefresh);
                    }

                    yield return null;
                }
            }

            _gathering.Clear();
            _gatherFlights.Clear();
        }

        // 날려 보내지 못하고 남은 구슬이 있으면 여기서 쓴다
        _mana.ConsumeReserved();
    }

    // 특성 "가속하는 특이점": 구체가 기본 속도보다 빠르면 원반 양옆 가장자리에서 공기가 뒤로 휘는 왜곡 띠 두 줄을 붙인다.
    // 띠는 원반 아래에 그려지므로(화면 사본을 쓰는 굴곡은 반투명보다 먼저 그린다) 원반 밖으로 벌려 둔다. 빨라진 비율만큼 띠가 길게 늘어진다
    private TrailRenderer[] AttachSwiftWakes(in SkillCastContext context, Transform orb, Vector3 direction)
    {
        float speed = context.Value(SkillKeys.ProjectileSpeed);
        float baseSpeed = context.Skill != null ? context.Skill.Get(SkillKeys.ProjectileSpeed, context.Rank, speed) : speed;
        if (_swiftWake == null || baseSpeed <= 0f || speed <= baseSpeed * 1.01f)
        {
            return null;
        }

        // 구체의 자식이라 옆 거리가 구체 크기를 따라간다: 다 자란 크기(MaxOrbScale)에서 SwiftWakeSideOffset만큼 벌어진다
        Vector3 side = orb.InverseTransformDirection(Vector3.Cross(Vector3.up, direction)).normalized * (SwiftWakeSideOffset / MaxOrbScale);
        var wakes = new TrailRenderer[2];
        for (int i = 0; i < wakes.Length; i++)
        {
            TrailRenderer wake = Instantiate(_swiftWake, orb);
            wake.transform.localPosition = i == 0 ? side : -side;
            wake.time *= speed / baseSpeed;
            wake.Clear();
            wakes[i] = wake;
        }

        return wakes;
    }

    // 처음엔 빠르게, 다 커 갈수록 천천히 부푼다
    private static float OrbScale(float traveled)
    {
        float t = Mathf.Clamp01(traveled / GrowDistance);
        float eased = 1f - (1f - t) * (1f - t) * (1f - t);
        return Mathf.Lerp(StartOrbScale, MaxOrbScale, eased);
    }

    // 이번 시전 값 ÷ 기본 값 (특성이 바꾼 비율). 기본 값이 없으면 1
    private static float SizeRatio(in SkillCastContext context, string key)
    {
        float baseValue = context.Skill != null ? context.Skill.Get(key, context.Rank) : 0f;
        return baseValue > 0f ? Mathf.Clamp(context.Value(key) / baseValue, 0.5f, 2f) : 1f;
    }

    private void Explode(in SkillCastContext context, Vector3 center, Vector3 groundNormal, float traveled)
    {
        float power = Power(context, traveled);
        float damage = Mathf.Lerp(context.Value(SkillKeys.MinDamage), context.Value(SkillKeys.MaxDamage), power);
        // 11/28 (송재현): 폭발 소리 (큐는 있었지만 부르는 곳이 없었다)
        SoundManager.Play(SoundId.Skill_Orb_Explode, center, context.Caster);
        float radius = Mathf.Lerp(context.Value(SkillKeys.MinRadius), context.Value(SkillKeys.MaxRadius), power);

        if (_explosionPrefab != null)
        {
            // 경사면에서 터지면 폭발도 그 면과 나란히 눕힌다
            var ground = Quaternion.FromToRotation(Vector3.up, groundNormal);
            GameObject explosion = Instantiate(_explosionPrefab, center + groundNormal * ExplosionHeight, ground);
            // 폭발 프리팹은 기본 최대 반경 크기로 만들어 두었다. 특성으로 반경이 커지면 그만큼 더 크게 터진다
            float baseMax = context.Skill != null ? context.Skill.Get(SkillKeys.MaxRadius, context.Rank, radius) : radius;
            explosion.transform.localScale = Vector3.one * (radius / Mathf.Max(0.01f, baseMax));
        }

        SkillTargeting.FindEnemies(context.Caster, center, radius, _targets);
        bool hit = false;
        foreach (IDamageable target in _targets)
        {
            hit |= SkillDamage.Deal(context, target, damage, DamageKind.Skill).Accepted;
        }

        // 최대 강화 거리(MaxDistance)까지 날아간 구체가 적중했을 때만 카메라를 흔든다
        if (hit && traveled >= context.Value(SkillKeys.MaxDistance) - ShakeDistanceMargin)
        {
            Vector3 flight = context.Caster != null ? center - context.Caster.transform.position : Vector3.zero;
            flight.y = 0f;
            CameraShake.Play(ShakeKind.ArcaneOrb, context.Caster, center, flight);
        }
    }

    // 비행 거리를 0(가까움)~1(멀리) 강화 비율로 바꾼다
    private static float Power(in SkillCastContext context, float traveled)
    {
        return Mathf.InverseLerp(context.Value(SkillKeys.MinDistance), context.Value(SkillKeys.MaxDistance), traveled);
    }
}
