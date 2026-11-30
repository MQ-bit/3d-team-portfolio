using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 쌍석궁 E 복수의 화살비: 마우스 방향으로 돌아서 Windup 동안 팔을 들어 하늘로 겨눈 뒤 쏘면,
/// 캐릭터 바로 앞에서 Range(m)까지 이어지는 정면의 직사각형 구역(길이 Range, 폭 Radius × 2)에
/// FallDelay초 뒤부터 가까운 줄에서 먼 줄까지 RowInterval 간격으로 화살이 떨어진다 (줄 수 Rows).
/// 줄이 착탄할 때 그 줄의 띠 안에 있는 적에게 Damage와 StaggerTime 경직을 준다. 한 번의 시전에서 같은 적은 한 번만 맞는다.
/// 조준 거리와 상관없이 구역 위치는 고정이고, 방향만 조준점을 따른다.
/// 화살은 판정 없는 파티클 연출(ArrowRainVfx)이고, 피해는 여기서 같은 시각표로 준다.
/// 쏜 뒤에는 시전이 끝나 움직일 수 있고, 화살비는 그대로 이어진다 (회피로 끊겨도 이미 쏜 화살비는 떨어진다).
/// 팔 들기는 애니메이션이 끝난 뒤(LateUpdate) 양 위팔을 캐릭터의 오른쪽 축으로 돌려 얹는다 (BodyIK가 척추를 숙이는 것과 같은 방식).
/// </summary>
public class RainOfVengeanceSkill : SkillBehaviour
{
    // 발사 높이·판정 상자 높이 (연출·판정 여유값)
    private const float MuzzleHeight = 1.6f;
    private const float BoxHalfHeight = 2f;
    private const float ArmBlendSeconds = 0.12f;

    [Tooltip("화살비 연출 프리팹 (ArrowRainVfx)")]
    [SerializeField] private ArrowRainVfx _rainPrefab;
    [Tooltip("겨눌 때 팔을 들어 올리는 각도(도)")]
    [SerializeField] private float _armRaiseDegrees = 70f;
    [Tooltip("들어 올릴 팔 본 이름 (모델 아래에서 찾는다)")]
    [SerializeField] private string[] _armBoneNames = { "upperarm.l", "upperarm.r" };

    private readonly List<IDamageable> _targets = new();
    private readonly List<Transform> _armBones = new();
    private PlayerAim _aim;
    private float _armWeight;
    private bool _armsUp;

    protected override void Awake()
    {
        base.Awake();
        _aim = GetComponent<PlayerAim>();
        foreach (Transform bone in GetComponentsInChildren<Transform>())
        {
            if (System.Array.IndexOf(_armBoneNames, bone.name) >= 0)
            {
                _armBones.Add(bone);
            }
        }
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        // 방향만 마우스(조준점)로 정하고, 구역은 캐릭터 바로 앞에서 Range(끝점)까지다
        float halfLength = context.Value(SkillKeys.Range) * 0.5f;
        float halfWidth = context.Value(SkillKeys.Radius);
        Vector3 forward = context.AimPoint - transform.position;
        forward.y = 0f;
        forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : transform.forward;
        Vector3 center = transform.position + forward * halfLength;
        // 화살이 꽂히는 높이는 캐릭터 발이 아니라 구역의 실제 바닥이다
        if (_aim != null && _aim.TryGroundHeight(center, out float groundY))
        {
            center.y = groundY;
        }

        float windup = context.Value(SkillKeys.Windup);
        // 쏜 뒤 팔을 든 채로 제자리에 머무는 시간 (SkillData Recovery, 가안 0.2 — 기존 코드 값)
        float recovery = context.Value(SkillKeys.Recovery);
        Face(forward, windup + recovery);
        SetMoveSpeedScale(0f);
        _armsUp = true;

        yield return new WaitForSeconds(windup);

        // 11/29 (송재현): 쏘는 순간 여러 발이 한꺼번에 나가는 소리, 떨어지는 동안 휘파람 소리, 줄마다 꽂히는 소리(RainDamage)
        SoundManager.Play(SoundId.Skill_ArrowRain_Launch, transform.position, gameObject);
        SoundManager.Play(SoundId.Skill_ArrowRain_Whistle, center, gameObject);
        int rows = Mathf.Max(1, Mathf.RoundToInt(context.Value(SkillKeys.Rows)));
        float fallDelay = context.Value(SkillKeys.FallDelay);
        float rowInterval = context.Value(SkillKeys.RowInterval);
        if (_rainPrefab != null)
        {
            ArrowRainVfx rain = Instantiate(_rainPrefab, center, Quaternion.LookRotation(forward));
            // 연출이 실제로 착탄하는 시각에 피해도 맞춘다 (FallDelay가 낙하 시간보다 짧으면 연출이 늦게 닿는다)
            fallDelay = rain.Play(transform.position + Vector3.up * MuzzleHeight, center, forward, halfWidth, halfLength, rows, fallDelay,
                      rowInterval);
        }

        // 판정은 시전(Run)과 따로 돈다: 쏜 뒤에는 회피·이동으로 시전이 끝나도 화살비는 떨어진다
        StartCoroutine(RainDamage(context, center, forward, halfWidth, halfLength, rows, fallDelay, rowInterval));

        yield return new WaitForSeconds(recovery);
    }

    protected override void OnFinished()
    {
        _armsUp = false;
    }

    // 애니메이션 포즈 위에 팔 들기를 얹는다. 시전이 끝나면 부드럽게 내린다.
    private void LateUpdate()
    {
        _armWeight = Mathf.MoveTowards(_armWeight, _armsUp ? 1f : 0f, Time.deltaTime / ArmBlendSeconds);
        if (_armWeight <= 0f)
        {
            return;
        }

        var raise = Quaternion.AngleAxis(-_armRaiseDegrees * _armWeight, transform.right);
        foreach (Transform bone in _armBones)
        {
            bone.rotation = raise * bone.rotation;
        }
    }

    // 가까운 줄부터 착탄 시각에 그 줄의 띠 안 적을 때린다
    private IEnumerator RainDamage(SkillCastContext context, Vector3 center, Vector3 forward, float halfWidth,
                                   float halfLength, int rows, float fallDelay, float rowInterval)
    {
        float damage = context.Value(SkillKeys.Damage);
        float staggerTime = context.Value(SkillKeys.StaggerTime);
        float depth = halfLength * 2f / rows;
        var rotation = Quaternion.LookRotation(forward);
        var halfExtents = new Vector3(halfWidth, BoxHalfHeight, depth * 0.5f);
        var hitList = new HashSet<IDamageable>();

        yield return new WaitForSeconds(fallDelay);

        for (int row = 0; row < rows; row++)
        {
            Vector3 stripCenter = center + forward * (-halfLength + depth * (row + 0.5f)) + Vector3.up * BoxHalfHeight * 0.5f;
            SoundManager.Play(SoundId.Skill_ArrowRain_Impact, stripCenter, context.Caster);
            SkillTargeting.FindEnemiesInBox(context.Caster, stripCenter, halfExtents, rotation, _targets);
            foreach (IDamageable target in _targets)
            {
                if (!hitList.Add(target))
                {
                    continue;
                }

                SkillDamage.Deal(context, target, damage, DamageKind.Skill);
                SkillDamage.ApplyStagger(context, target, staggerTime);
            }

            if (row < rows - 1)
            {
                yield return new WaitForSeconds(rowInterval);
            }
        }
    }

    // 쏘는 쪽으로 돌아선다 (PlayerAim이 없는 캐릭터는 바로 돈다)
    private void Face(Vector3 direction, float holdSeconds)
    {
        if (_aim != null)
        {
            _aim.Face(direction);
            _aim.Hold(holdSeconds);
            return;
        }

        transform.rotation = Quaternion.LookRotation(direction);
    }
}
