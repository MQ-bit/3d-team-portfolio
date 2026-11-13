using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 광전사 공격: 좌클릭 연속 베기(MG07)와 우클릭 대지 베기(MG13). 수치는 직업 데이터(ClassStatsData)의 평타·강공격 스킬에서 읽는다.
/// 행동은 한 번에 하나이고, 우클릭이 좌클릭보다 우선이다(우클릭이 진행 중인 평타를 끊는다).
/// </summary>
[RequireComponent(typeof(PlayerAnimator), typeof(PlayerMovement), typeof(PlayerAim))]
[RequireComponent(typeof(CombatEvents))]
public class BerserkerAttack : MonoBehaviour, IInterruptible
{
    // 평타 스킬 데이터의 Values 순서가 콤보 번호다 (1타, 2타, 3타)
    private const int ComboCount = 3;
    private const string IntervalKey = "Interval";

    // 직전 행동이 끝난 뒤 이 시간(초) 안에 다시 누르지 않으면 콤보가 처음(1타)으로 돌아간다
    private const string ComboResetKey = "ComboResetTime";

    // 각 타의 판정 시점: 손이 가장 빠르게 움직이는 지점의 시작 간격 대비 비율 (모션 속도 분석 값, 모션에 묶여 있어 코드에 둔다)
    private static readonly float[] BasicHitTimeRatios = { 0.45f, 0.45f, 0.50f };

    // shortcut: 범위 안 콜라이더가 32개를 넘으면 넘친 만큼은 맞지 않는다. 레이어 마스크로 지형을 거르면 줄어든다. 적이 이만큼 몰리면 늘린다.
    private const int MaxOverlapCount = 32;

    private enum PendingHit { None, Basic, Heavy }

    [SerializeField] private ClassStatsData _classStats;

    private readonly Collider[] _overlaps = new Collider[MaxOverlapCount];
    private readonly HashSet<IDamageable> _hitTargets = new();

    private SkillData _basic;
    private SkillData _heavy;
    private PlayerAnimator _animator;
    private PlayerMovement _movement;
    private PlayerAim _aim;
    private ICombatEvents _combatEvents;
    private CharacterControl _control;
    private bool _heavyRequested;  // 우클릭이 방향을 돌고 있는 중에는 좌클릭 요청이 그것을 덮어쓰지 않게 한다
    private float _basicMoveScale;
    private float _heavyMoveScale;
    private float _comboResetSeconds;
    private float _heavyWindup;
    private float _heavyRecovery;
    private float _heavyCooldown;

    private PendingHit _pendingHit;
    private float _hitTime;
    private float _actionEndTime;
    private float _nextHeavyTime;
    private int _comboIndex;
    private int _swingIndex;
    private bool _isHeavy;
    private bool _isSlowed;

    private void Awake()
    {
        _animator = GetComponent<PlayerAnimator>();
        _movement = GetComponent<PlayerMovement>();
        _aim = GetComponent<PlayerAim>();
        _combatEvents = GetComponent<ICombatEvents>();
        _control = GetComponent<CharacterControl>();
        _basic = _classStats.GetSkill(SkillSlot.Basic);
        _heavy = _classStats.GetSkill(SkillSlot.Heavy);

        // 자주 쓰는 값은 한 번만 읽어 둔다 (프레임마다 데이터를 뒤지지 않는다)
        _basicMoveScale = _basic.Get(Stat.MoveSpeedMul, 1, 1f);
        _comboResetSeconds = _basic.Get(ComboResetKey, 1, 0.8f);
        _heavyMoveScale = _heavy.Get(Stat.MoveSpeedMul, 1, 1f);
        _heavyWindup = _heavy.Get(Stat.Windup, 1);
        _heavyRecovery = _heavy.Get(Stat.Recovery, 1);
        _heavyCooldown = _heavy.Get(Stat.Cooldown, 1);
    }

    private void Update()
    {
        if (_aim.IsStopped || _animator.IsDodging || _movement.IsLeaping)
        {
            _pendingHit = PendingHit.None;
            _heavyRequested = false;
            _aim.CancelFacing();
            if (_isSlowed) SetSlowed(false, 1f);
            return;
        }
        if (!_aim.IsTurning) _heavyRequested = false;
        if (_pendingHit != PendingHit.None && Time.time >= _hitTime)
        {
            PendingHit hit = _pendingHit;
            _pendingHit = PendingHit.None;
            if (hit == PendingHit.Basic)
                StrikeBasic();
            else
                StrikeHeavy();
        }

        // 공격은 입력이 오면 먼저 공격 방향으로 돌고, 회전이 끝난 뒤에 시작한다 (PlayerAim.Face의 콜백)
        // 스킬 시전 중에는 평타·강공격 입력을 받지 않는다
        ReadAttackInput(out bool heavyPressed, out bool basicHeld);
        if (!_animator.IsCastingSkill)
        {
            bool isHeavyBusy = _isHeavy && Time.time < _actionEndTime;
            if (heavyPressed && !isHeavyBusy && Time.time >= _nextHeavyTime)
            {
                _heavyRequested = true;
                _aim.Face(_aim.AttackDirection, StartHeavy);
            }
            else if (!_heavyRequested && !_aim.IsTurning && basicHeld && Time.time >= _actionEndTime)
            {
                _aim.Face(_aim.AttackDirection, StartBasic);
            }
        }

        // 행동이 끝나는 순간에만 감속을 푼다
        if (_isSlowed && Time.time >= _actionEndTime)
            SetSlowed(false, 1f);
    }

    // 조종 의도가 있으면 그것을(플레이어든 AI든 같은 경로), 없으면 마우스를 읽는다.
    // shortcut: CharacterControl이 없는 프리팹은 마우스를 직접 읽는다. 붙이면 마우스 읽기를 지운다.
    private void ReadAttackInput(out bool heavyPressed, out bool basicHeld)
    {
        if (_control != null)
        {
            heavyPressed = _control.Intent.HeavyPressed;
            basicHeld = _control.Intent.BasicHeld;
            return;
        }

        Mouse mouse = Mouse.current;
        heavyPressed = mouse != null && mouse.rightButton.wasPressedThisFrame;
        basicHeld = mouse != null && mouse.leftButton.isPressed;
    }

    private void OnDisable()
    {
        CancelActions();
    }

    /// <summary>조종이 바뀌거나 꺼질 때: 예약된 타격·방향 요청·이동 감속을 정리한다.</summary>
    public void CancelActions()
    {
        _aim.CancelFacing();
        _pendingHit = PendingHit.None;
        _heavyRequested = false;
        if (_isSlowed)
            SetSlowed(false, 1f);
    }

    private void SetSlowed(bool slowed, float scale)
    {
        _isSlowed = slowed;
        if (slowed)
            _movement.SetSpeedScale(this, scale);
        else
            _movement.ClearSpeedScale(this);
    }

    private void StartBasic()
    {
        if (_animator.IsCastingSkill)   // 방향을 도는 사이에 스킬이 시작됐으면 버린다
            return;

        // 타이머를 따로 돌리지 않는다: 다음 타를 시작하는 순간에만 직전 행동이 끝난 시각과 비교한다
        if (Time.time - _actionEndTime > _comboResetSeconds)
            _comboIndex = 0;

        _isHeavy = false;
        _swingIndex = _comboIndex;
        float interval = _basic.Get(IntervalKey, _swingIndex + 1);
        _animator.PlayAttack(_swingIndex);

        _pendingHit = PendingHit.Basic;
        _hitTime = Time.time + interval * BasicHitTimeRatios[_swingIndex];
        _actionEndTime = Time.time + interval;
        _comboIndex = (_comboIndex + 1) % ComboCount;
        SetSlowed(true, _basicMoveScale);
        _aim.Hold(interval);   // 베는 동안 그 방향을 유지하고, 끝나면 이동 방향으로 돌아간다
    }

    private void StartHeavy()
    {
        // 진행 중인 평타는 끊고 콤보를 처음으로 돌린다
        _heavyRequested = false;
        if (_animator.IsCastingSkill)   // 방향을 도는 사이에 스킬이 시작됐으면 버린다
            return;

        _comboIndex = 0;
        _isHeavy = true;
        _animator.PlayHeavy();

        _pendingHit = PendingHit.Heavy;
        _hitTime = Time.time + _heavyWindup;
        _actionEndTime = _hitTime + _heavyRecovery;
        _nextHeavyTime = Time.time + _heavyCooldown;   // 쿨타임은 시전을 시작한 순간부터 센다
        SetSlowed(true, _heavyMoveScale);
        _aim.Hold(_heavyWindup + _heavyRecovery);
    }

    private void StrikeBasic()
    {
        // shortcut: 레벨 성장·패시브·특성 배율은 아직 적용하지 않는다. 데이터의 기본 피해를 그대로 쓴다.
        int rank = _swingIndex + 1;
        float damage = _basic.Get(Stat.Damage, rank);
        float range = _basic.Get(Stat.Range, rank);
        float angle = _basic.Get(Stat.Angle, rank);

        // 한 번의 베기는 시전 하나이자 판정 하나다
        int castId = AttackIds.Next();
        int attackId = AttackIds.Next();

        Vector3 origin = transform.position;
        Vector3 forward = FlatForward();
        int count = Gather(origin, range);
        for (int i = 0; i < count; i++)
        {
            if (TryGetTarget(_overlaps[i], origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint)
                && IsInFan(toTarget, forward, range, angle) && _hitTargets.Add(target))
            {
                Deal(target, damage, hitPoint, DamageKind.Basic, SkillSlot.Basic, attackId, castId);
            }
        }
    }

    private void StrikeHeavy()
    {
        float damage = _heavy.Get(Stat.Damage, 1);
        float shockDamage = _heavy.Get("ShockDamage", 1);
        float range = _heavy.Get(Stat.Range, 1);
        float angle = _heavy.Get(Stat.Angle, 1);
        float shockDistance = _heavy.Get("ShockDistance", 1);
        float shockHalfWidth = _heavy.Get("ShockHalfWidth", 1);

        // 시전 하나에 판정 둘(본 타격, 충격파)이다
        int castId = AttackIds.Next();
        int mainAttackId = AttackIds.Next();
        int shockAttackId = AttackIds.Next();

        Vector3 origin = transform.position;
        Vector3 forward = FlatForward();
        int count = Gather(origin, range + shockDistance);

        // 본 타격을 먼저 처리해야 한 적이 두 번 맞지 않는다 (둘 다 닿으면 피해가 큰 본 타격만)
        for (int i = 0; i < count; i++)
        {
            if (TryGetTarget(_overlaps[i], origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint)
                && IsInFan(toTarget, forward, range, angle) && _hitTargets.Add(target))
            {
                Deal(target, damage, hitPoint, DamageKind.Heavy, SkillSlot.Heavy, mainAttackId, castId);
            }
        }

        for (int i = 0; i < count; i++)
        {
            if (!TryGetTarget(_overlaps[i], origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint))
                continue;

            // 본 타격 사거리 바로 바깥에서 충격파 거리만큼, 좌우 폭 안
            float along = Vector3.Dot(toTarget, forward);
            float side = (toTarget - forward * along).magnitude;
            bool inShock = along > range && along <= range + shockDistance && side <= shockHalfWidth;
            if (inShock && _hitTargets.Add(target))
                Deal(target, shockDamage, hitPoint, DamageKind.Heavy, SkillSlot.Heavy, shockAttackId, castId);
        }
    }

    private Vector3 FlatForward()
    {
        Vector3 forward = transform.forward;
        forward.y = 0f;
        return forward.normalized;
    }

    // 반경 안의 콜라이더를 모으고 이번 판정의 중복 방지 목록을 비운다
    private int Gather(Vector3 origin, float radius)
    {
        _hitTargets.Clear();
        return Physics.OverlapSphereNonAlloc(origin, radius, _overlaps, ~0, QueryTriggerInteraction.Ignore);
    }

    private static bool IsInFan(Vector3 toTarget, Vector3 forward, float range, float angle)
    {
        return toTarget.magnitude <= range && Vector3.Angle(forward, toTarget) <= angle * 0.5f;
    }

    // 피해를 받는 대상이면 true. toTarget은 수평 방향·거리다.
    private bool TryGetTarget(Collider overlap, Vector3 origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint)
    {
        target = null;
        toTarget = default;
        hitPoint = default;
        if (overlap.transform.IsChildOf(transform))
            return false;

        // 바닥·벽처럼 피해를 받지 않는 콜라이더는 걸러진다
        target = overlap.GetComponentInParent<IDamageable>();
        if (target == null)
            return false;

        hitPoint = overlap.ClosestPoint(origin);
        toTarget = hitPoint - origin;
        toTarget.y = 0f;
        return true;
    }

    private void Deal(IDamageable target, float amount, Vector3 hitPoint, DamageKind kind, SkillSlot slot, int attackId, int castId)
    {
        var info = new DamageInfo(amount, gameObject, Team.Player, hitPoint, kind, slot, attackId, castId);
        _combatEvents.Deal(target, in info);
    }
}
