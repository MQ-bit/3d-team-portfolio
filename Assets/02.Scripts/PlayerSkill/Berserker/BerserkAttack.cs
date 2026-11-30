using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 R 광폭화 동안의 좌클릭 연속 베기와 우클릭 내려찍기. 기본 공격(BerserkerAttack, 플레이어 파트)과 따로 돈다:
/// BerserkSkill이 광폭화 동안 기본 공격을 끄고 이 컴포넌트를 켜며, 끝나면 되돌린다.
/// 커진 몸과 팔 길이에 맞춰 사거리·각도가 넓은 범위 공격이다. 수치는 광폭화 공격 데이터(_data, SkillData)에서 읽는다:
/// - 평타: Damage·Range·Angle·Interval을 타수(1~3)별로, AttackSpeedMul·MoveSpeedMul·ComboResetTime은 1번 값.
/// - 우클릭: HeavyDamage·HeavyRange·HeavyAngle·HeavyWindup·HeavyRecovery·HeavyAttackSpeedMul·HeavyMoveSpeedMul.
///   내려찍은 지점에서 HeavyShockDistance·HeavyShockAngle 부채꼴로 충격파(HeavyShockDamage)가 퍼진다. 쿨타임은 기본 우클릭과 같은 Heavy 슬롯을 쓴다.
/// 모션은 큰 모델 Override의 평타·강공격 자리에 끼운 클립을 그대로 쓴다 (그 클립들은 이 타이밍에 맞춰 만들었다).
/// 입력은 조종 의도(Intent)에서 읽어 플레이어든 동료 AI든 같은 경로로 쓴다.
/// </summary>
[RequireComponent(typeof(PlayerAnimator), typeof(PlayerMovement), typeof(PlayerAim))]
public class BerserkAttack : MonoBehaviour, IInterruptible
{
    private const int ComboCount = 3;
    // 타마다 맞는 시점(간격 대비 비율)과 큰 모델 평타 클립 길이(초, 배속 1). 클립을 이 시점에 맞춰 만들었다 (애니메이션 클립 길이)
    private static readonly float[] HitRatios = { 0.45f, 0.45f, 0.50f };
    private static readonly float[] ClipSeconds = { 1.00f, 1.63f, 2.40f };
    private static readonly string[] SwingSounds = { SoundId.Player_BasicSwing, SoundId.Player_BasicSwing2, SoundId.Player_BasicSwing3 };

    // 콤보·연계 흐름은 기본 공격(BerserkerAttack)과 같은 값을 쓴다 (연출 파라미터):
    // 다음 타는 지금 타의 이 비율 지점부터 이어 친다 (끝까지 기다리면 타 사이에 대기 자세가 잠깐 끼어든다)
    private const float ComboAdvanceRatio = 0.7f;
    // 평타 중에 이어 친 우클릭은 이 시간 동안 섞으며 시작한다 (자세가 튀지 않게)
    private const float BasicToHeavyBlend = 0.18f;
    // 우클릭 회수 동작의 이 비율 지점부터 평타로 이어 치고, 그때 내려찍기 모션을 이 시간 동안 걷어 낸다
    private const float HeavyChainRatio = 0.45f;
    private const float HeavyToBasicBlend = 0.2f;

    private const string IntervalKey = "Interval";
    private const string AttackSpeedMulKey = "AttackSpeedMul";
    private const string ComboResetKey = "ComboResetTime";
    private const string HeavyDamageKey = "HeavyDamage";
    private const string HeavyRangeKey = "HeavyRange";
    private const string HeavyAngleKey = "HeavyAngle";
    private const string HeavyWindupKey = "HeavyWindup";
    private const string HeavyRecoveryKey = "HeavyRecovery";
    private const string HeavyAttackSpeedMulKey = "HeavyAttackSpeedMul";
    private const string HeavyMoveSpeedMulKey = "HeavyMoveSpeedMul";
    private const string HeavyShockDamageKey = "HeavyShockDamage";
    private const string HeavyShockDistanceKey = "HeavyShockDistance";
    private const string HeavyShockAngleKey = "HeavyShockAngle";

    private enum PendingHit { None, Basic, Heavy }

    [Tooltip("광폭화 공격 수치 (평타 타수별 Damage·Range·Angle·Interval, 우클릭 Heavy*)")]
    [SerializeField] private SkillData _data;
    [Tooltip("우클릭이 땅을 내려친 지점에 띄우는 균열·파편 (비우면 판정만 한다). 사거리에 맞춰 크기를 키운다")]
    [SerializeField] private GameObject _heavyImpactEffect;
    [Tooltip("이펙트 프리팹이 원래 맞춰진 사거리(m). 실제 사거리 / 이 값만큼 키운다")]
    [SerializeField, Min(0.1f)] private float _impactEffectBaseRange = 4.2f;

    private PlayerAnimator _animator;
    private PlayerMovement _movement;
    private PlayerAim _aim;
    private ICombatEvents _combat;
    private CharacterControl _control;
    private SkillCooldowns _cooldowns;
    private MeleeFanQuery _fan;

    private PendingHit _pendingHit;
    private float _hitTime;
    private float _actionEndTime;
    private int _comboIndex;
    private int _swingIndex;
    private bool _isHeavy;
    private bool _heavyRequested;
    private bool _isSlowed;
    private float _nextBasicTime;     // 이 시각부터 다음 평타를 시작할 수 있다
    private float _heavyQueuedUntil;  // 평타 중에 누른 우클릭을 이 시각까지 기억한다 (0이면 없음)

    private void Awake()
    {
        _animator = GetComponent<PlayerAnimator>();
        _movement = GetComponent<PlayerMovement>();
        _aim = GetComponent<PlayerAim>();
        _combat = GetComponent<ICombatEvents>();
        _control = GetComponent<CharacterControl>();
        TryGetComponent(out _cooldowns);
        _fan = new MeleeFanQuery(transform, GameLayers.TerrainMask);
    }

    private void OnDisable()
    {
        CancelActions();
    }

    /// <summary>예약된 타격·방향 요청·이동 감속을 정리한다 (조종이 바뀌거나 꺼질 때).</summary>
    public void CancelActions()
    {
        if (_aim != null)
        {
            _aim.CancelFacing();
        }

        _pendingHit = PendingHit.None;
        _heavyRequested = false;
        _heavyQueuedUntil = 0f;
        if (_isSlowed)
        {
            SetSlowed(false, 1f);
        }
    }

    private void Update()
    {
        if (_data == null || _control == null)
        {
            return;
        }

        if (_aim.IsStopped || _animator.IsDodging || _movement.IsLeaping)
        {
            CancelActions();
            return;
        }

        if (!_aim.IsTurning)
        {
            _heavyRequested = false;
        }

        bool hitDue = _pendingHit != PendingHit.None && Time.time >= _hitTime;
        if (!_animator.IsCastingSkill && !hitDue)
        {
            bool heavyPressed = _control.Intent.HeavyPressed;
            bool heavyBusy = _isHeavy && Time.time < _actionEndTime;
            // 평타가 베기 전에 누른 우클릭은 버리지 않고 기억했다가, 그 평타가 벤 직후 이어서 내려찍는다 (좌클 → 우클 연계, 기본 공격과 같다)
            bool basicSwinging = !_isHeavy && _pendingHit == PendingHit.Basic;
            if (heavyPressed && basicSwinging && HeavyReady)
            {
                _heavyQueuedUntil = _actionEndTime;
                heavyPressed = false;
            }

            if (_heavyQueuedUntil > 0f && Time.time > _heavyQueuedUntil)
            {
                _heavyQueuedUntil = 0f;
            }

            bool queuedHeavy = _heavyQueuedUntil > 0f && !basicSwinging;
            if ((heavyPressed || queuedHeavy) && !heavyBusy && HeavyReady)
            {
                _heavyQueuedUntil = 0f;
                _heavyRequested = true;
                _aim.Face(_aim.AttackDirection, StartHeavy);
            }
            else if (!_heavyRequested && !_aim.IsTurning && _control.Intent.BasicHeld && Time.time >= _nextBasicTime)
            {
                _aim.Face(_aim.AttackDirection, StartBasic);
            }
        }

        if (_isSlowed && Time.time >= _actionEndTime)
        {
            SetSlowed(false, 1f);
        }
    }

    // 모션이 이번 프레임 자세를 잡은 뒤 판정한다
    private void LateUpdate()
    {
        if (_pendingHit == PendingHit.None || Time.time < _hitTime)
        {
            return;
        }

        PendingHit hit = _pendingHit;
        _pendingHit = PendingHit.None;
        if (hit == PendingHit.Basic)
        {
            StrikeBasic();
        }
        else
        {
            StrikeHeavy();
        }
    }

    private bool HeavyReady => _cooldowns == null || _cooldowns.GetCharges(SkillSlot.Heavy) > 0;

    // ---------------------------------------------------------------- 평타

    private void StartBasic()
    {
        if (_animator.IsCastingSkill)
        {
            return;
        }

        if (Time.time - _actionEndTime > _data.Get(ComboResetKey, 1, 0.8f))
        {
            _comboIndex = 0;
        }

        // 내려찍기가 끝나기 전에 이어 치면, FullBody에서 돌던 내려찍기 모션을 걷어 내며 평타가 드러나게 한다
        if (_isHeavy && Time.time < _actionEndTime)
        {
            _animator.FadeOutFullBodyAttack(HeavyToBasicBlend);
        }

        _isHeavy = false;
        _swingIndex = _comboIndex;
        int rank = _swingIndex + 1;
        float interval = _data.Get(IntervalKey, rank) / Mathf.Max(_data.Get(AttackSpeedMulKey, 1, 1f), 0.01f);
        _animator.PlayAttack(_swingIndex, ClipSeconds[_swingIndex] / Mathf.Max(interval, 0.01f));

        _pendingHit = PendingHit.Basic;
        _hitTime = Time.time + interval * HitRatios[_swingIndex];
        _actionEndTime = Time.time + interval;
        _nextBasicTime = Time.time + interval * ComboAdvanceRatio;
        float swingAt = _hitTime - interval * (_swingIndex < 2 ? 0.16f : 0.22f);
        SoundManager.PlayTuned(SwingSounds[_swingIndex], transform.position, gameObject, 0.9f, 1f, Mathf.Max(0f, swingAt - Time.time));
        _comboIndex = (_comboIndex + 1) % ComboCount;
        SetSlowed(true, _data.Get(Stat.MoveSpeedMul, 1, 1f));
        _aim.Hold(interval);
    }

    private void StrikeBasic()
    {
        int rank = _swingIndex + 1;
        float damage = _data.Get(Stat.Damage, rank) * FuryMultiplier();
        float range = _data.Get(Stat.Range, rank);
        float angle = _data.Get(Stat.Angle, rank);
        int castId = AttackIds.Next();
        int attackId = AttackIds.Next();

        Vector3 origin = transform.position;
        Vector3 forward = FlatForward();
        // 큰 몸이 휘두를 때마다 아주 약하게 흔들린다 (맞힌 자리의 부스러기는 BerserkSkill이 맡는다)
        CameraShake.Play(ShakeKind.BerserkAction, gameObject, origin + forward * (range * 0.5f), forward);
        int count = _fan.Gather(origin, range);
        for (int i = 0; i < count; i++)
        {
            if (_fan.TryGetTarget(i, origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint)
                && MeleeFanQuery.IsInFan(toTarget, forward, range, angle) && _fan.TryMarkHit(target))
            {
                Deal(target, damage, hitPoint, DamageKind.Basic, SkillSlot.Basic, attackId, castId);
            }
        }
    }

    // ---------------------------------------------------------------- 우클릭

    private void StartHeavy()
    {
        _heavyRequested = false;
        if (_animator.IsCastingSkill)
        {
            return;
        }

        float speed = Mathf.Max(_data.Get(HeavyAttackSpeedMulKey, 1, 1f), 0.01f);
        float windup = _data.Get(HeavyWindupKey, 1) / speed;
        float recovery = _data.Get(HeavyRecoveryKey, 1) / speed;
        // 평타 동작 중에 이어 치면 자세가 튀지 않게 섞으며 시작한다 (좌클 → 우클 연계)
        bool fromBasic = !_isHeavy && Time.time < _actionEndTime;
        _comboIndex = 0;
        _isHeavy = true;
        if (fromBasic)
        {
            _animator.PlayHeavyBlended(speed, BasicToHeavyBlend);
        }
        else
        {
            _animator.PlayHeavy(speed);
        }

        _pendingHit = PendingHit.Heavy;
        _hitTime = Time.time + windup;
        _actionEndTime = _hitTime + recovery;
        _nextBasicTime = _hitTime + recovery * HeavyChainRatio;
        if (_cooldowns != null)
        {
            _cooldowns.StartCooldown(SkillSlot.Heavy);
        }

        SetSlowed(true, _data.Get(HeavyMoveSpeedMulKey, 1, 0f));
        _aim.Hold(windup + recovery);
    }

    private void StrikeHeavy()
    {
        SoundManager.Play(SoundId.Player_HeavySwing, transform.position, gameObject);
        float damage = _data.Get(HeavyDamageKey, 1) * FuryMultiplier();
        float shockDamage = _data.Get(HeavyShockDamageKey, 1) * FuryMultiplier();
        float range = _data.Get(HeavyRangeKey, 1);
        float angle = _data.Get(HeavyAngleKey, 1);
        float shockDistance = _data.Get(HeavyShockDistanceKey, 1);
        float shockAngle = _data.Get(HeavyShockAngleKey, 1);

        Vector3 origin = transform.position;
        Vector3 forward = FlatForward();
        // 큰 몸이 내려찍는 지점: 사거리의 절반 앞. 충격파는 거기서 사거리 끝 너머로 퍼진다
        Vector3 impact = origin + forward * (range * 0.5f);
        float waveDistance = range * 0.5f + shockDistance;
        if (_heavyImpactEffect != null)
        {
            GameObject fx = Instantiate(_heavyImpactEffect, impact, Quaternion.LookRotation(forward));
            fx.transform.localScale *= range / _impactEffectBaseRange;
        }

        CameraShake.Play(ShakeKind.LeapSlam, gameObject, impact, Vector3.down);

        int castId = AttackIds.Next();
        int mainId = AttackIds.Next();
        int shockId = AttackIds.Next();
        int count = _fan.Gather(origin, Mathf.Max(range, range * 0.5f + waveDistance));
        // 본 타격을 먼저 처리해 한 적이 두 번 맞지 않게 한다
        for (int i = 0; i < count; i++)
        {
            if (_fan.TryGetTarget(i, origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint)
                && MeleeFanQuery.IsInFan(toTarget, forward, range, angle) && !_fan.IsBehindWall(origin, hitPoint) && _fan.TryMarkHit(target))
            {
                Deal(target, damage, hitPoint, DamageKind.Heavy, SkillSlot.Heavy, mainId, castId);
            }
        }

        for (int i = 0; i < count; i++)
        {
            if (!_fan.TryGetTarget(i, origin, out IDamageable target, out _, out Vector3 hitPoint))
            {
                continue;
            }

            Vector3 fromImpact = hitPoint - impact;
            fromImpact.y = 0f;
            if (MeleeFanQuery.IsInFan(fromImpact, forward, waveDistance, shockAngle) && !_fan.IsBehindWall(origin, hitPoint)
                && _fan.TryMarkHit(target))
            {
                Deal(target, shockDamage, hitPoint, DamageKind.Heavy, SkillSlot.Heavy, shockId, castId);
            }
        }
    }

    // ---------------------------------------------------------------- 공통

    // 투지(BerserkerFury)가 있으면 그 피해 배율을 곱한다 (기본 공격과 같은 규칙)
    private float FuryMultiplier()
    {
        return TryGetComponent(out BerserkerFury fury) ? fury.DamageMultiplier : 1f;
    }

    private void SetSlowed(bool slowed, float scale)
    {
        _isSlowed = slowed;
        if (slowed)
        {
            _movement.SetSpeedScale(this, scale);
        }
        else
        {
            _movement.ClearSpeedScale(this);
        }
    }

    private Vector3 FlatForward()
    {
        Vector3 forward = transform.forward;
        forward.y = 0f;
        return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
    }

    private void Deal(IDamageable target, float amount, Vector3 hitPoint, DamageKind kind, SkillSlot slot, int attackId, int castId)
    {
        if (_combat == null)
        {
            return;
        }

        var info = new DamageInfo(amount, gameObject, SkillTargeting.GetTeam(gameObject), hitPoint, kind, slot, attackId, castId);
        _combat.Deal(target, in info);
    }
}
