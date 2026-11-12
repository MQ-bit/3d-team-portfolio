using BoneBreaker;
using UnityEngine;

/// <summary>
/// 쌍석궁 R 난사: Duration 동안 TickInterval마다 Range 안의 가장 가까운 적에게 볼트를 자동으로 쏜다 (발당 Damage).
/// 시전 중에도 MoveSpeedMul 속도로 움직일 수 있다. 주변에 적이 없어도 지속시간은 흐른다.
/// 볼트는 양손에서 번갈아 나간다.
/// TODO: 기획서의 특수 몬스터 우선 조준은 특수 몬스터 구분이 생기면 추가한다 (지금은 가장 가까운 적).
/// </summary>
public class StrafeSkill : ChannelSkillBehaviour
{
    private const float DefaultSpeed = 30f;
    private const float MuzzleHeight = 1f;
    private const float HandOffset = 0.3f;

    [Tooltip("시전 내내 캐릭터에 붙어 재생하는 난사 이펙트")]
    [SerializeField] private GameObject _strafePrefab;
    [SerializeField] private GameObject _boltPrefab;
    [SerializeField] private GameObject _hitPrefab;

    private GameObject _strafeEffect;

    protected override void OnChannelStarted(in SkillCastContext context)
    {
        if (_strafePrefab != null)
        {
            _strafeEffect = Instantiate(_strafePrefab, transform);
            _strafeEffect.transform.localPosition = Vector3.up * MuzzleHeight;
        }
    }

    protected override void OnTick(in SkillCastContext context, int tickIndex)
    {
        IDamageable target = SkillTargeting.FindNearestEnemy(gameObject, transform.position, context.Value(SkillKeys.Range));
        if (target == null)
        {
            return;
        }

        float side = tickIndex % 2 == 0 ? 1f : -1f;
        Vector3 muzzle = transform.position + Vector3.up * MuzzleHeight + transform.right * (HandOffset * side);
        SkillCastContext cast = context;

        var bolt = SkillProjectile.Spawn(_boltPrefab, muzzle);
        bolt.LaunchHoming(gameObject, target, context.Value(SkillKeys.ProjectileSpeed, DefaultSpeed), (point, hit) =>
        {
            if (hit == null)
            {
                return;
            }

            SkillDamage.Deal(cast, hit, cast.Value(SkillKeys.Damage), DamageKind.SkillTick);
            if (_hitPrefab != null)
            {
                Instantiate(_hitPrefab, point, Quaternion.identity);
            }
        });
    }

    protected override void OnFinished()
    {
        if (_strafeEffect != null)
        {
            Destroy(_strafeEffect);
            _strafeEffect = null;
        }
    }
}
