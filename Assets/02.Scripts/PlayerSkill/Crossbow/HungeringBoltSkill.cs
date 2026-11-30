using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 쌍석궁 Q 굶주린 볼트: 캐릭터 기준 Range 안의 적 중에서 마우스(조준점)에 가장 가까운 적에게 유도 화살을 쏴 FirstHitDamage를 준다 (1웨이브).
/// 쏘기 전 Windup 동안 기를 모은다: 그 자리에 멈춰(이동 불가) 노린 적을 계속 바라보고, 쏘는 석궁(_chargeSide)을 든 팔을 뻗어 겨누며
/// 그 석궁 끝에 화살 빛과 같은 색의 빛이 모인다(_chargePrefab). 다 모이면 그 석궁 끝에서 화살이 나간다.
/// 화살이 맞은 자리를 기점으로 SplitRadius 안의 다른 적마다 작은 유도 화살이 하나씩 갈라져 날아가 SplitDamage를 준다 (2웨이브).
/// 2웨이브 화살이 맞으면 그 자리에서 다시 갈라져 Waves웨이브까지 연쇄한다. 웨이브마다 화살이 조금 더 작아진다.
/// 한 번의 시전에서 이미 노린 적은 다시 노리지 않는다 (연쇄가 같은 적 사이를 오가지 않게).
/// 사거리 안에 적이 없으면 조준 방향으로 직진하고, 날아가다 처음 닿는 적을 맞힌다 (그 자리에서 똑같이 갈라진다).
/// 화살은 발사된 뒤 스스로 날아가고, 피해는 쏠 때 담아 둔 값을 맞힌 순간 화살이 전달한다 (ArrowProjectile).
/// 팔 자세는 StrafeArmAim(난사와 같은 팔 IK 보정)으로 잡는다. 없으면 클립 자세 그대로 모으고 쏜다.
/// LateUpdate에서 빛 위치를 석궁 끝에 맞추므로 팔 보정(StrafeArmAim, 실행 순서 200)보다 뒤에 돈다.
/// TODO: 기획서의 특수 몬스터 우선 추적은 특수 몬스터 구분이 생기면 추가한다 (지금은 마우스에 가장 가까운 적).
/// </summary>
[DefaultExecutionOrder(210)]
public class HungeringBoltSkill : SkillBehaviour
{
    // 석궁 모델을 못 찾았을 때 쓰는 발사 위치 (연출)
    private const float MuzzleHeight = 1f;
    private const float MuzzleForward = 0.5f;
    // 갈라지는 화살은 맞은 자리에서 조금 위로 튀어 오르며 출발한다
    private const float SplitLift = 0.6f;
    private const float SplitLaunchUp = 0.8f;
    // 다 모은 뒤 쏜 팔을 뻗은 채로 머무는 시간과, 빛이 사그라드는 시간 (연출)
    private const float ReleaseHoldSeconds = 0.15f;
    private const float ChargeFadeSeconds = 0.3f;
    // 기를 모으는 동안 쏘는 팔이 굽은 상태에서 펴지는 정도, 끝으로 갈수록 떨리는 각도(도) (연출)
    private const float ChargeStraightenStart = 0.4f;
    private const float ChargeTrembleDegrees = 1.5f;
    // 쏘지 않는 팔은 바깥·아래로 비켜 둔다 (연출, 도)
    private const float RestArmYaw = 30f;
    private const float RestArmPitch = -10f;

    [SerializeField] private ArrowProjectile _arrowPrefab;
    [Tooltip("갈라지는 화살의 크기 배율 (웨이브마다 한 번 더 곱한다: 2웨이브 0.6, 3웨이브 0.36)")]
    [SerializeField, Range(0.2f, 1f)] private float _splitScale = 0.6f;

    [Header("기 모으기 (Windup 동안)")]
    [Tooltip("쏘는 석궁 끝에 모이는 빛 (Windup 동안 재생, 쏘면 사그라든다). 비우면 빛만 빠진다")]
    [SerializeField] private GameObject _chargePrefab;
    [Tooltip("기를 모으고 쏘는 쪽 (0 오른손, 1 왼손)")]
    [SerializeField, Range(0, 1)] private int _chargeSide = StrafeArmAim.Right;
    [Tooltip("손에 든 석궁 모델 이름 (오른손, 왼손 순서). 모델 아래에서 찾는다")]
    [SerializeField] private string[] _crossbowNames = { "Crossbow_R", "Crossbow_L" };

    private readonly List<IDamageable> _targets = new();
    private PlayerAim _aim;
    private StrafeArmAim _armAim;
    private Transform _crossbow;
    private Bounds _crossbowBounds;
    private GameObject _charge;
    private Vector3 _chargeAim;

    protected override void Awake()
    {
        base.Awake();
        _aim = GetComponent<PlayerAim>();
        _armAim = GetComponent<StrafeArmAim>();
        string crossbowName = _chargeSide < _crossbowNames.Length ? _crossbowNames[_chargeSide] : null;
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            if (child.name == crossbowName && child.TryGetComponent(out MeshFilter mesh) && mesh.sharedMesh != null)
            {
                _crossbow = child;
                _crossbowBounds = mesh.sharedMesh.bounds;
                break;
            }
        }
    }

    // 스킬 슬롯 모션 대신 기 모으기 자세(팔 보정)와 평타 발사 모션을 쓴다
    protected override bool DeferMotion => true;

    protected override IEnumerator Run(SkillCastContext context)
    {
        if (_arrowPrefab == null)
        {
            yield break;
        }

        float windup = context.Value(SkillKeys.Windup);
        IDamageable target = FindNearestToAim(context.AimPoint, context.Value(SkillKeys.Range));
        Vector3 direction = AimDirection(target, context.AimPoint, transform.forward);
        Face(direction, windup);

        // 기를 모으는 동안 그 자리에 멈춘다
        SetMoveSpeedScale(0f);
        BeginCharge(direction);

        for (float elapsed = 0f; elapsed < windup; elapsed += Time.deltaTime)
        {
            // 모으는 사이 적이 움직이면 계속 그쪽을 본다 (죽으면 마지막 방향 그대로)
            if (target != null && target.IsAlive)
            {
                direction = AimDirection(target, context.AimPoint, direction);
                Face(direction, windup - elapsed);
            }

            _chargeAim = direction;
            PoseCharge(windup > 0f ? elapsed / windup : 1f);
            yield return null;
        }

        Vector3 muzzle = CrossbowTip(direction);
        EndCharge();
        // 11/29 (송재현): 발사음은 기를 다 모아 화살이 나가는 순간에 낸다 (시전 시작에는 모으는 소리, SkillSoundMap)
        SoundManager.Play(SoundId.Skill_HungeringBolt_Fire, muzzle, gameObject);
        SetMoveSpeedScale(1f);
        if (_armAim != null)
        {
            _armAim.Recoil(_chargeSide);
        }

        if (Animator != null)
        {
            Animator.PlayAttack(_chargeSide);
        }

        SkillCastContext cast = context;
        var claimed = new HashSet<IDamageable>();
        if (target != null)
        {
            claimed.Add(target);
        }

        float firstHit = cast.Value(SkillKeys.FirstHitDamage);
        // 특성(꿰뚫는 첫발 등)으로 첫 타격 피해가 기본보다 크면, 첫 타격이 맞는 순간 강화 섬광을 함께 띄운다
        float baseFirstHit = cast.Skill != null ? cast.Skill.Get(SkillKeys.FirstHitDamage, cast.Rank, firstHit) : firstHit;
        bool empowered = firstHit > baseFirstHit + 0.01f;
        DamageInfo damage = MakeDamage(cast, firstHit, muzzle);
        ArrowProjectile.Fire(_arrowPrefab, muzzle, direction, damage, target, cast.Value(SkillKeys.ProjectileSpeed),
                             cast.Value(SkillKeys.MaxDistance), 1f, (hit, point) =>
                             {
                                 if (empowered)
                                 {
                                     TraitFeedback.Proc(gameObject, point);
                                 }

                                 Split(cast, hit, point, 2, _splitScale, claimed);
                             });

        yield return new WaitForSeconds(ReleaseHoldSeconds);
    }

    protected override void OnFinished()
    {
        EndCharge();
        if (_armAim != null)
        {
            _armAim.End();
        }
    }

    // 팔 보정이 끝난 자세 기준으로 빛을 석궁 끝에 붙인다
    private void LateUpdate()
    {
        if (_charge != null)
        {
            _charge.transform.SetPositionAndRotation(CrossbowTip(_chargeAim), Quaternion.LookRotation(_chargeAim));
        }
    }

    // 쏘는 팔을 뻗어 겨누기 시작하고, 쏘지 않는 팔은 비켜 둔다. 석궁 끝에 빛을 띄운다.
    private void BeginCharge(Vector3 direction)
    {
        _chargeAim = direction;
        if (_armAim != null)
        {
            float outward = _chargeSide == StrafeArmAim.Right ? 1f : -1f;
            _armAim.SetAim(_chargeSide, 0f, 0f, ChargeStraightenStart);
            _armAim.SetAim(1 - _chargeSide, -outward * RestArmYaw, RestArmPitch, 0.3f);
            _armAim.Begin();
        }

        if (_chargePrefab != null)
        {
            _charge = Instantiate(_chargePrefab, CrossbowTip(direction), Quaternion.LookRotation(direction));
        }
    }

    // 모을수록 팔이 곧게 펴지고 조금씩 떨린다 (progress 0~1)
    private void PoseCharge(float progress)
    {
        if (_armAim == null)
        {
            return;
        }

        float tremble = ChargeTrembleDegrees * progress;
        _armAim.SetAim(_chargeSide, Random.Range(-tremble, tremble), Random.Range(-tremble, tremble),
                       Mathf.Lerp(ChargeStraightenStart, 1f, progress));
    }

    // 빛 방출을 멈추고 남은 입자가 사그라든 뒤 지운다
    private void EndCharge()
    {
        if (_charge == null)
        {
            return;
        }

        foreach (ParticleSystem system in _charge.GetComponentsInChildren<ParticleSystem>())
        {
            system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        // 빛은 석궁 끝을 따라가지 않으니 남은 입자가 사그라드는 동안 조명은 바로 끈다
        foreach (Light glow in _charge.GetComponentsInChildren<Light>())
        {
            glow.enabled = false;
        }

        Destroy(_charge, ChargeFadeSeconds);
        _charge = null;
    }

    // 쏘는 석궁 모델의 앞 끝: 모델의 가장 긴 축 양 끝 중 조준 방향 쪽. 모델이 없으면 몸 기준 자리
    private Vector3 CrossbowTip(Vector3 direction)
    {
        if (_crossbow == null)
        {
            return transform.position + Vector3.up * MuzzleHeight + direction * MuzzleForward;
        }

        Vector3 extents = _crossbowBounds.extents;
        Vector3 axis = extents.x >= extents.y && extents.x >= extents.z ? new Vector3(extents.x, 0f, 0f)
                     : extents.y >= extents.z ? new Vector3(0f, extents.y, 0f)
                     : new Vector3(0f, 0f, extents.z);
        Vector3 front = _crossbow.TransformPoint(_crossbowBounds.center + axis);
        Vector3 back = _crossbow.TransformPoint(_crossbowBounds.center - axis);
        return Vector3.Dot(front - back, direction) >= 0f ? front : back;
    }

    // 노린 적(없으면 조준점) 쪽 수평 방향. 너무 가까워 방향이 없으면 fallback
    private Vector3 AimDirection(IDamageable target, Vector3 aimPoint, Vector3 fallback)
    {
        Vector3 direction = (target != null ? SkillTargeting.GetCenter(target) : aimPoint) - transform.position;
        direction.y = 0f;
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : fallback;
    }

    // 사거리(range) 안의 적 중에서 마우스(조준점)에 가장 가까운 적. 없으면 null
    private IDamageable FindNearestToAim(Vector3 aimPoint, float range)
    {
        SkillTargeting.FindEnemies(gameObject, transform.position, range, _targets);
        IDamageable nearest = null;
        float nearestSqr = float.MaxValue;
        foreach (IDamageable candidate in _targets)
        {
            Vector3 offset = SkillTargeting.GetCenter(candidate) - aimPoint;
            offset.y = 0f;
            if (offset.sqrMagnitude < nearestSqr)
            {
                nearestSqr = offset.sqrMagnitude;
                nearest = candidate;
            }
        }

        return nearest;
    }

    // 맞은 자리 주변에서 아직 노리지 않은 적마다 작은 화살을 하나씩 쏜다. 그 화살이 맞으면 다음 웨이브로 이어진다.
    private void Split(SkillCastContext context, IDamageable hit, Vector3 point, int wave, float scale,
                       HashSet<IDamageable> claimed)
    {
        claimed.Add(hit);
        if (_arrowPrefab == null || wave > Mathf.RoundToInt(context.Value(SkillKeys.Waves)))
        {
            return;
        }

        SkillTargeting.FindEnemies(context.Caster, point, context.Value(SkillKeys.SplitRadius), _targets);
        float splitDamage = context.Value(SkillKeys.SplitDamage);
        float speed = context.Value(SkillKeys.ProjectileSpeed);
        float maxDistance = context.Value(SkillKeys.MaxDistance);
        Vector3 origin = point + Vector3.up * SplitLift;
        foreach (IDamageable target in _targets)
        {
            if (!claimed.Add(target))
            {
                continue;
            }

            Vector3 outward = SkillTargeting.GetCenter(target) - point;
            outward.y = 0f;
            Vector3 direction = outward.normalized + Vector3.up * SplitLaunchUp;
            // 노린 적이 날아가는 중에 죽어 직진하게 되면, 이미 다른 분열 화살이 노렸거나 맞힌 적은 통과한다 (같은 적을 다시 때리고 또 갈라지지 않게)
            IDamageable aimed = target;
            ArrowProjectile.Fire(_arrowPrefab, origin, direction, MakeDamage(context, splitDamage, origin), target, speed,
                                 maxDistance, scale, (next, nextPoint) => Split(context, next, nextPoint, wave + 1, scale * _splitScale, claimed),
                                 candidate => candidate == aimed || !claimed.Contains(candidate));
        }
    }

    // 화살에 담을 피해: 시전자·팀·판정 ID를 쏘는 순간 정한다 (화살마다 판정 하나)
    private static DamageInfo MakeDamage(in SkillCastContext context, float amount, Vector3 origin)
    {
        return new DamageInfo(amount * context.DamageScale, context.Caster, SkillTargeting.GetTeam(context.Caster), origin,
                              DamageKind.Skill, context.Slot, AttackIds.Next(), context.CastId);
    }

    // 쏘는 쪽으로 돌아선다 (PlayerAim이 없는 캐릭터는 바로 돈다)
    private void Face(Vector3 direction, float holdSeconds)
    {
        if (_aim != null)
        {
            _aim.Face(direction);
            _aim.Hold(holdSeconds + 0.2f);
            return;
        }

        transform.rotation = Quaternion.LookRotation(direction);
    }
}
