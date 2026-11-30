using BoneBreaker;
using UnityEngine;

/// <summary>
/// 쌍석궁 우클릭 다발 사격: 입력 순간 고정한 방향의 부채꼴 판정 한 번과 연출 볼트. 공통 상태·입력·취소는 RogueAttack.cs.
/// </summary>
public partial class RogueAttack
{
    // 다발 사격 연출: 한쪽 석궁이 쏘는 볼트 수 (양쪽 합쳐 2배)
    private const int VisualBoltsPerSide = 10;

    // 다발 사격 연출의 고저: 볼트를 바깥쪽부터 차례로 이 높이만큼(m) 올리고 내려서 쏜다. 방향은 수평 그대로라 적에게 맞는 연출은 유지된다.
    // 볼트 높이가 가슴 근처(0.85m)에서 ±0.3m 안이라 바닥에 닿거나 적 머리 위로 지나가지 않는다.
    private static readonly float[] VisualHeights = { 0.3f, -0.15f, 0.15f, -0.3f };

    private float _heavyPitch;
    private float _heavyWindup;
    private float _heavyRecovery;
    private float _heavyCooldown;
    private float _heavyMoveScale;
    private float _nextHeavyTime;
    private bool _heavyRequested;   // 우클릭이 방향을 돌고 있는 중에는 좌클릭 요청이 그것을 덮어쓰지 않게 한다
    private bool _hasPendingHeavy;
    private float _heavyHitTime;
    private Vector3 _heavyDirection;

    private bool HeavyReady => _cooldowns != null ? _cooldowns.GetCharges(SkillSlot.Heavy) > 0 : Time.time >= _nextHeavyTime;

    private void StartHeavy()
    {
        _heavyRequested = false;
        if (_animator.IsCastingSkill)   // 방향을 도는 사이에 스킬이 시작됐으면 버린다
            return;

        // 우클릭이 아직 나가지 않은 평타 볼트를 끊는다 (이미 나간 볼트는 이어진다)
        _hasPendingBolt = false;

        _animator.PlayHeavy();
        if (_arms != null)
            _arms.StartFan(Time.time);

        _hasPendingHeavy = true;
        _heavyHitTime = Time.time + _heavyWindup;
        _actionEndTime = _heavyHitTime + _heavyRecovery;
        if (_cooldowns != null)
            _cooldowns.StartCooldown(SkillSlot.Heavy);
        else
            _nextHeavyTime = Time.time + _heavyCooldown;
        _aim.Hold(_heavyWindup + _heavyRecovery);
        SetSlowed(true, _heavyMoveScale);
    }

    // 부채꼴 판정은 한 번이고, 볼트 여러 발은 연출이다
    private void StrikeHeavy()
    {
        SoundManager.Play(SoundId.Player_HeavySwing, transform.position, gameObject);
        float damage = _heavy.Get(Stat.Damage, 1);
        float range = _heavy.Get(Stat.Range, 1);
        float angle = _heavy.Get(Stat.Angle, 1);

        int castId = AttackIds.Next();
        int attackId = AttackIds.Next();

        Vector3 origin = transform.position;
        Vector3 forward = _heavyDirection;
        int count = _fan.Gather(origin, range);
        for (int i = 0; i < count; i++)
        {
            // 바닥·벽처럼 피해를 받지 않는 콜라이더는 TryGetTarget이, 같은 편·이미 죽은 대상은 여기서 거른다
            if (!_fan.TryGetTarget(i, origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint)
                || target.Team == Team.Player || !target.IsAlive)
            {
                continue;
            }

            if (!MeleeFanQuery.IsInFan(toTarget, forward, range, angle) || !_fan.TryMarkHit(target))
                continue;

            var info = new DamageInfo(damage, gameObject, Team.Player, hitPoint, DamageKind.Heavy, SkillSlot.Heavy, attackId, castId);
            _combatEvents.Deal(target, in info);
        }

        FireFanVisuals(forward, angle, range);
    }

    // 피해 없는 연출용 볼트를 판정 부채꼴(angle) 전체에 같은 간격으로 쏜다. 끝(±half)까지 덮고 중앙에 빈 각도가 없다.
    // 두 석궁이 번갈아(홀수·짝수번째) 호 전체를 쏜다: 한쪽이 한쪽 절반만 맡으면 안쪽 볼트가 바깥 석궁에서 비껴 나가 중앙이 크게 빈다.
    // 발사 높이는 VisualHeights를 돌려 가며 위아래로 어긋나게 한다.
    private void FireFanVisuals(Vector3 forward, float angle, float range)
    {
        int total = 2 * VisualBoltsPerSide;
        float half = angle * 0.5f;
        float step = angle / (total - 1);
        for (int k = 0; k < total; k++)
        {
            float yaw = -half + k * step;
            Vector3 origin = MuzzlePosition(k % 2 == 0 ? _rightMuzzle : _leftMuzzle) + Vector3.up * VisualHeights[k % VisualHeights.Length];
            Vector3 direction = _aim.WithPitch(Quaternion.AngleAxis(yaw, Vector3.up) * forward, _heavyPitch);
            CrossbowBolt bolt = Instantiate(_boltPrefab, origin, Quaternion.LookRotation(direction));
            bolt.Launch(_combatEvents, gameObject, direction, _boltSpeed, range / Mathf.Cos(_heavyPitch * Mathf.Deg2Rad), 0f, 0, 0, false);
        }

        // 총구 섬광은 각 석궁이 맡은 절반의 바깥쪽 끝을 향한다
        if (_muzzleFlashPrefab != null)
        {
            Instantiate(_muzzleFlashPrefab, MuzzlePosition(_rightMuzzle), Quaternion.LookRotation(Quaternion.AngleAxis(half, Vector3.up) * forward));
            Instantiate(_muzzleFlashPrefab, MuzzlePosition(_leftMuzzle), Quaternion.LookRotation(Quaternion.AngleAxis(-half, Vector3.up) * forward));
        }
    }
}
