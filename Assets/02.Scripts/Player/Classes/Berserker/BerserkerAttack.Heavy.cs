using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 우클릭 대지 베기(MG13): 쿨타임, 본 타격과 충격파 판정, 특성이 바꾸는 수치(HeavyStat), 지면 연출 호출. 공통 상태·입력·취소는 BerserkerAttack.cs.
/// 모션은 점프 없이 제자리에서 두 손으로 내려찍는다(Berserker_HeavyChop). 내려찍는 동안 굵은 궤적과 달아오르는 도끼 빛(BerserkerAxeGlow)을 남긴다.
/// </summary>
public partial class BerserkerAttack
{
    private SkillData _heavy;
    private bool _heavyRequested; // 우클릭이 방향을 돌고 있는 중에는 좌클릭 요청이 그것을 덮어쓰지 않게 한다
    private float _heavyMoveScale;
    private float _heavySpeed;
    private float _heavyWindup;
    private float _heavyRecovery;
    private float _heavyCooldown;
    private float _nextHeavyTime;
    private bool _isHeavy;
    private BerserkerHeavyGroundFx _groundFx;

    // 좌클·우클 연계의 모션 연결 (연출 파라미터): 평타에서 내려찍기로 섞는 시간, 내려찍기에서 평타로 걷어 내는 시간,
    // 그리고 내려찍은 뒤 복귀 동작의 어느 지점부터 평타로 끊고 이어 칠 수 있는지 (복귀 시간 대비 비율)
    private const float BasicToHeavyBlend = 0.18f;
    private const float HeavyToBasicBlend = 0.2f;
    private const float HeavyChainRatio = 0.45f;

    private float _heavyChainTime;   // 이 시각부터 평타로 이어 칠 수 있다 (내려찍기 복귀 동작 중간)
    private float _heavyQueuedUntil; // 평타 중에 누른 우클릭을 이 시각까지 기억한다 (0이면 없음)

    // 평타를 시작할 수 있는 시각: 내려찍기 뒤에는 복귀 동작 중간부터, 평타 뒤에는 그 타 모션의 70% 지점부터 이어 칠 수 있다
    private float BasicReadyTime => _isHeavy ? Mathf.Min(_heavyChainTime, _actionEndTime) : Mathf.Min(_nextBasicTime, _actionEndTime);

    // 우클릭을 쓸 수 있는가: SkillCooldowns가 있으면 그 충전을, 없으면 직접 센 시각을 본다
    private bool HeavyReady => _cooldowns != null ? _cooldowns.GetCharges(SkillSlot.Heavy) > 0 : Time.time >= _nextHeavyTime;

    /// <summary>
    /// 대지 베기 판정이 발생할 때마다(적을 맞혔는지와 상관없이, 피해를 주기 직전) 그 시전의 CastId와 함께 올라온다.
    /// "N번째 시전마다" 같은 특성이 빗나간 시전도 세는 데 쓴다.
    /// </summary>
    public event System.Action<int> HeavyStruck;

    /// <summary>지금(켜 둔 특성 반영) 대지 베기 충격파가 닿는 거리: 사거리 + 충격 거리. 확인 화면이 읽는다.</summary>
    public float HeavyReach => HeavyRange() + HeavyStat("ShockDistance");

    /// <summary>가장 최근 대지 베기의 사거리와 충격파가 닿은 거리(m). 아직 안 썼으면 0. 확인 화면이 읽는다.</summary>
    public float LastHeavyRange { get; private set; }

    public float LastHeavyReach { get; private set; }

    private void StartHeavy()
    {
        // 진행 중인 평타는 끊고 콤보를 처음으로 돌린다
        _heavyRequested = false;
        if (_animator.IsCastingSkill)   // 방향을 도는 사이에 스킬이 시작됐으면 버린다
            return;

        // 평타 동작 중에 이어 치면 자세가 튀지 않게 길게 섞는다 (좌클 → 우클 연계)
        bool fromBasic = !_isHeavy && Time.time < _actionEndTime;
        _comboIndex = 0;
        _isHeavy = true;
        if (fromBasic)
            _animator.PlayHeavyBlended(_heavySpeed, BasicToHeavyBlend);
        else
            _animator.PlayHeavy(_heavySpeed);

        _pendingHit = PendingHit.Heavy;
        _hitTime = Time.time + _heavyWindup;
        _actionEndTime = _hitTime + _heavyRecovery;
        _heavyChainTime = _hitTime + _heavyRecovery * HeavyChainRatio;
        // 준비·도끼를 회수하는 구간은 빼고, 내려찍는 순간에만 한 장의 궤적을 남긴다.
        // 휘두름 윈도우도 모션처럼 배속만큼 짧아진다 (구운 궤적은 같은 배율로 빠르게 재생한다)
        _swingTrail.Begin(Mathf.Max(Time.time, _hitTime - BerserkerSwingTrail.HeavyLead / _heavySpeed), _hitTime,
            _hitTime + BerserkerSwingTrail.HeavyTail / _heavySpeed, heavy: true, swingIndex: 0, _heavySpeed);
        // 들어 올리는 동안 도끼가 달아오르고 내려찍는 순간 번쩍인다
        if (_axeGlow != null) _axeGlow.Play(_hitTime);
        // 쿨타임은 시전을 시작한 순간부터 센다
        if (_cooldowns != null)
            _cooldowns.StartCooldown(SkillSlot.Heavy);
        else
            _nextHeavyTime = Time.time + _heavyCooldown;
        SetSlowed(true, _heavyMoveScale);
        _aim.Hold(_heavyWindup + _heavyRecovery);
    }

    // 도끼날 중심을 땅(발 높이)에 내린 지점. 날 TrailRenderer가 없으면 내 위치.
    private Vector3 HeavyImpactPoint()
    {
        if (!_swingTrail.TryGetBladeCenter(out Vector3 point))
            return transform.position;

        point.y = transform.position.y;
        return point;
    }

    // 충격파가 내려친 지점에서 퍼져 나가는 거리: 사거리 + 충격 거리에서 내가 지점까지 이미 간 만큼을 뺀다
    private float WaveDistance(Vector3 impact)
    {
        return Mathf.Max(0f, HeavyRange() + HeavyStat("ShockDistance")
            - Vector3.Dot(impact - transform.position, FlatForward()));
    }

    // 우클릭 범위: 투지 최대 중첩이면 늘어난다
    private float HeavyRange()
    {
        return HeavyStat(Stat.Range) * (_fury != null ? _fury.HeavyRangeMultiplier : 1f);
    }

    // 우클릭 수치. 켜 둔 특성이 바꾼 값(StatModifier)을 반영한다. 판정 순간에 읽으므로 그 시전에는 그 값이 쓰인다
    private float HeavyStat(string key)
    {
        float value = _heavy.Get(key, 1);
        return _traits != null ? _traits.Stats.Resolve(SkillSlot.Heavy, key, value) : value;
    }

    private void StrikeHeavy()
    {
        SoundManager.Play(SoundId.Player_HeavySwing, transform.position, gameObject);
        float damage = HeavyStat(Stat.Damage);
        float shockDamage = HeavyStat("ShockDamage");
        float range = HeavyRange();
        float angle = HeavyStat(Stat.Angle);
        float shockAngle = HeavyStat("ShockAngle");
        LastHeavyRange = range;
        LastHeavyReach = HeavyReach;

        Vector3 origin = transform.position;
        Vector3 forward = FlatForward();
        Vector3 impactPoint = HeavyImpactPoint();
        float waveDistance = WaveDistance(impactPoint);
        _groundFx.PlayImpact(forward, impactPoint, waveDistance, shockAngle);

        // 시전 하나에 판정 둘(본 타격, 충격파)이다
        int castId = AttackIds.Next();
        int mainAttackId = AttackIds.Next();
        int shockAttackId = AttackIds.Next();
        HeavyStruck?.Invoke(castId);

        int count = _fan.Gather(origin, Mathf.Max(range, Vector3.Distance(origin, impactPoint) + waveDistance));

        // 본 타격을 먼저 처리해야 한 적이 두 번 맞지 않는다 (둘 다 닿으면 피해가 큰 본 타격만)
        for (int i = 0; i < count; i++)
        {
            if (_fan.TryGetTarget(i, origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint)
                && MeleeFanQuery.IsInFan(toTarget, forward, range, angle) && !_fan.IsBehindWall(origin, hitPoint) && _fan.TryMarkHit(target))
            {
                Deal(target, damage, hitPoint, DamageKind.Heavy, SkillSlot.Heavy, mainAttackId, castId);
            }
        }

        for (int i = 0; i < count; i++)
        {
            if (!_fan.TryGetTarget(i, origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint))
                continue;

            // 본 타격에 맞은 대상은 중복 제외하고, 찍은 지점에서 퍼지는 부채꼴을 검사한다.
            Vector3 fromImpact = hitPoint - impactPoint;
            fromImpact.y = 0f;
            bool inShock = MeleeFanQuery.IsInFan(fromImpact, forward, waveDistance, shockAngle);
            if (inShock && !_fan.IsBehindWall(origin, hitPoint) && _fan.TryMarkHit(target))
                Deal(target, shockDamage, hitPoint, DamageKind.Heavy, SkillSlot.Heavy, shockAttackId, castId);
        }
    }
}
