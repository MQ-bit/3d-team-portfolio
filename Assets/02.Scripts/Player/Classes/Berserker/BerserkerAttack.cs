using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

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

    // 벽 뒤 판정: 가슴 높이에서 대상까지 선을 쏜다. 피해를 받는 대상(적·동료)은 가리지 않는 것으로 본다
    private const float SightHeight = 1f;

    // shortcut: 선 위 콜라이더가 8개를 넘으면 넘친 만큼은 가림 판정에서 빠진다. 벽 둘 이상을 사이에 두는 경우가 드물다고 본다. 늘려야 하면 늘린다.
    private const int MaxSightHits = 8;

    private enum PendingHit { None, Basic, Heavy }

    [SerializeField] private ClassStatsData _classStats;

    [Header("연출")]
    [Tooltip("도끼날 끝에 단 궤적(TrailRenderer). 평타와 대지 베기가 도끼를 휘두르는 동안만 켠다. 비워 두면 궤적 없이 판정만 한다")]
    [SerializeField] private TrailRenderer[] _axeTrails;
    [Tooltip("대지 베기가 땅을 내려치는 순간 사거리 끝에 띄우는 균열·파편 (VFX_BZ_EarthSlash). 비워 두면 판정만 한다")]
    [SerializeField] private GameObject _heavyImpactEffect;
    [SerializeField] private Material _heavyDustMaterial;
    [SerializeField] private Material _heavyCrackMaterial;
    [SerializeField] private Material _heavyCrackHeatMaterial;
    [Tooltip("크랙 텍스처의 균열 픽셀에서 추출한 위치. x는 중심 기준, y는 전방 진행 비율")]
    [SerializeField] private Vector2[] _heavyCrackSamples;
    [SerializeField] private Vector4[] _heavyCrackLightSegments;

    [Tooltip("대지 베기가 벽 뒤 적을 거를 때 가림으로 보는 레이어. 레이어 배정이 끝나면 Ground·Environment로 좁힌다")]
    [SerializeField] private LayerMask _sightMask = ~0;

    private readonly Collider[] _overlaps = new Collider[MaxOverlapCount];
    private readonly HashSet<IDamageable> _hitTargets = new();
    private readonly RaycastHit[] _sightHits = new RaycastHit[MaxSightHits];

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
    // 연출 전용: 평타 3타 모두 날 끝보다 바깥에 넓고 밝은 잔상을 그린다.
    private Vector3[] _trailPositions;
    private float[] _trailWidths;
    private float[] _trailLifetimes;
    private Gradient[] _trailColors;
    private Gradient _basicTrailColor;
    private float _trailFrom;
    private float _trailUntil;     // 이 시각까지(공격 모션이 끝날 때까지) 도끼 궤적을 그린다
    private bool _trailEmitting;
    private BladeRibbon _bladeRibbon;
    private bool _useBladeRibbon;
    private float _hitTime;
    private float _actionEndTime;
    private float _nextHeavyTime;
    private int _comboIndex;
    private int _swingIndex;
    private bool _isHeavy;
    private BerserkerHeavyRangeCue _heavyRangePreview;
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
        CacheTrailAppearance();
    }

    private void CacheTrailAppearance()
    {
        if (_axeTrails == null)
            return;

        _trailPositions = new Vector3[_axeTrails.Length];
        _trailWidths = new float[_axeTrails.Length];
        _trailLifetimes = new float[_axeTrails.Length];
        _trailColors = new Gradient[_axeTrails.Length];
        for (int i = 0; i < _axeTrails.Length; i++)
        {
            TrailRenderer trail = _axeTrails[i];
            if (trail == null)
                continue;
            _trailPositions[i] = trail.transform.localPosition;
            _trailWidths[i] = trail.widthMultiplier;
            _trailLifetimes[i] = trail.time;
            _trailColors[i] = trail.colorGradient;
        }

        _basicTrailColor = new Gradient();
        _basicTrailColor.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1.6f, 1.35f, 0.85f), 0f),
                new GradientColorKey(new Color(1.25f, 0.62f, 0.18f), 0.3f),
                new GradientColorKey(new Color(0.65f, 0.16f, 0.04f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0.95f, 0f),
                new GradientAlphaKey(0.55f, 0.3f),
                new GradientAlphaKey(0.15f, 0.7f),
                new GradientAlphaKey(0f, 1f)
            });
    }

    private void LateUpdate()
    {
        // Animator가 이번 프레임의 날 위치를 갱신한 뒤 판정·지면 연출을 시작한다.
        if (_pendingHit == PendingHit.Heavy && Time.time < _hitTime && Time.time >= _hitTime - 0.12f)
            UpdateHeavyRangePreview();
        if (_pendingHit != PendingHit.None && Time.time >= _hitTime)
        {
            PendingHit hit = _pendingHit;
            _pendingHit = PendingHit.None;
            if (hit == PendingHit.Basic)
                StrikeBasic();
            else
                StrikeHeavy();
        }

        if (_bladeRibbon != null)
        {
            bool emitting = _useBladeRibbon && Time.time >= _trailFrom && Time.time < _trailUntil;
            _bladeRibbon.Update(emitting, Time.time, _basicTrailColor, _trailFrom, _hitTime, _trailUntil);
        }
    }

    private void OnDestroy()
    {
        _bladeRibbon?.Dispose();
        ClearHeavyRangePreview();
    }

    private void Update()
    {
        if (_aim.IsStopped || _animator.IsDodging || _movement.IsLeaping)
        {
            _pendingHit = PendingHit.None;
            ClearHeavyRangePreview();
            StopTrail();
            _heavyRequested = false;
            _aim.CancelFacing();
            if (_isSlowed) SetSlowed(false, 1f);
            return;
        }
        if (!_aim.IsTurning) _heavyRequested = false;
        SetTrail(Time.time >= _trailFrom && Time.time < _trailUntil);
        // 공격은 입력이 오면 먼저 공격 방향으로 돌고, 회전이 끝난 뒤에 시작한다 (PlayerAim.Face의 콜백)
        // 스킬 시전 중에는 평타·강공격 입력을 받지 않는다
        // 입력은 조종 의도(Intent)에서만 읽는다: 플레이어(PlayerControl)든 AI(AIControl)든 같은 경로
        bool heavyPressed = _control.Intent.HeavyPressed;
        bool basicHeld = _control.Intent.BasicHeld;
        // 해당 프레임의 타격을 LateUpdate에서 처리하기 전에 다음 모션이 덮어쓰지 않게 한다.
        bool hitDue = _pendingHit != PendingHit.None && Time.time >= _hitTime;
        if (!_animator.IsCastingSkill && !hitDue)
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

    private void OnDisable()
    {
        CancelActions();
    }

    /// <summary>조종이 바뀌거나 꺼질 때: 예약된 타격·방향 요청·이동 감속을 정리한다.</summary>
    public void CancelActions()
    {
        _aim.CancelFacing();
        _pendingHit = PendingHit.None;
        ClearHeavyRangePreview();
        StopTrail();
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
        // 1·2타는 준비·복귀 동작을 제외하고 도끼가 타격하는 구간에만 잔상을 남긴다.
        if (_swingIndex < 2)
            StartTrail(_hitTime + interval * 0.14f, _hitTime - interval * 0.16f, emphasize: true);
        else
            StartTrail(_hitTime + interval * 0.22f, _hitTime - interval * 0.22f, emphasize: true);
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
        // 준비·도끼를 회수하는 구간은 빼고, 내려찍는 순간에만 한 장의 궤적을 남긴다.
        StartTrail(_hitTime + 0.06f, Mathf.Max(Time.time, _hitTime - 0.24f), emphasize: true);
        _nextHeavyTime = Time.time + _heavyCooldown;   // 쿨타임은 시전을 시작한 순간부터 센다
        SetSlowed(true, _heavyMoveScale);
        _aim.Hold(_heavyWindup + _heavyRecovery);
    }

    // 새 휘두름을 시작할 때 이전 잔상을 지워 두 공격 사이에 선이 이어지지 않게 한다.
    private void StartTrail(float until, float from = 0f, bool emphasize = false)
    {
        StopTrail();
        _useBladeRibbon = emphasize;
        if (emphasize && _bladeRibbon == null && _axeTrails != null && _axeTrails.Length > 0 && _axeTrails[0] != null)
            _bladeRibbon = new BladeRibbon(transform, _axeTrails[0], _trailPositions[0]);
        _bladeRibbon?.Clear();
        _bladeRibbon?.SetLifetime(_isHeavy ? 0.34f : (_swingIndex == 2 ? 0.3f : 0.22f));
        if (_axeTrails != null)
        {
            for (int i = 0; i < _axeTrails.Length; i++)
            {
                TrailRenderer trail = _axeTrails[i];
                if (trail == null)
                    continue;
                trail.Clear();
                // 평타는 도끼 로컬 +Y(손잡이에서 날 방향)로 65cm 연장한다.
                trail.transform.localPosition = _trailPositions[i] + (emphasize ? Vector3.up * 0.65f : Vector3.zero);
                trail.widthMultiplier = _trailWidths[i] * (emphasize ? 0.8f : 1f);
                trail.time = emphasize ? 0.24f : _trailLifetimes[i];
                trail.colorGradient = emphasize ? _basicTrailColor : _trailColors[i];
            }
        }
        _trailFrom = from;
        _trailUntil = until;
        SetTrail(Time.time >= _trailFrom && Time.time < _trailUntil);
    }

    private void StopTrail()
    {
        _trailUntil = 0f;
        _useBladeRibbon = false;
        _bladeRibbon?.Clear();
        SetTrail(false);
    }

    private void SetTrail(bool on)
    {
        if (_useBladeRibbon)
            on = false;
        if (on == _trailEmitting)
            return;

        _trailEmitting = on;
        if (_axeTrails == null)
            return;

        foreach (TrailRenderer trail in _axeTrails)
        {
            if (trail == null)
                continue;
            if (on)
                trail.Clear();
            trail.emitting = on;
        }
    }

    // 이펙트 프리팹 루트의 위치·회전은 "앞(+Z)을 보는 캐릭터" 기준으로 만들어져 있다(회전은 Y축 회전만).
    // 그 값을 지금 캐릭터가 보는 방향에 얹어서 땅을 내려친 지점에 띄운다.
    // 프리팹 루트의 호(입자)는 도끼 궤적과 겹치므로 그리지 않고, 균열·파편만 보이게 한다. 입자 계산은 그대로 두어야 자식이 끝까지 재생된 뒤 정리된다.
    private void SpawnHeavyImpact(Vector3 impactPoint)
    {
        if (_heavyImpactEffect == null)
            return;

        Transform source = _heavyImpactEffect.transform;
        var facing = Quaternion.LookRotation(FlatForward());
        GameObject effect = Instantiate(_heavyImpactEffect, transform.position + facing * source.localPosition, facing * source.localRotation);
        // 균열·파편은 사거리 끝이 아니라 도끼날이 내려찍은 지점에 둔다.
        if (effect.transform.childCount > 0)
        {
            Transform impact = effect.transform.GetChild(0);
            float height = impact.position.y - transform.position.y;
            impact.position = impactPoint + Vector3.up * height;
            impact.localScale *= 1.2f;
        }
        if (effect.TryGetComponent(out ParticleSystemRenderer arc))
            arc.enabled = false;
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

    private Material HeavyTrailMaterial()
    {
        return _axeTrails != null && _axeTrails.Length > 0 && _axeTrails[0] != null
            ? _axeTrails[0].sharedMaterial : null;
    }

    private Vector3 HeavyImpactPoint()
    {
        Vector3 point = transform.position;
        if (_axeTrails != null && _axeTrails.Length > 0 && _axeTrails[0] != null)
        {
            Vector3 center = _trailPositions[0];
            center.x = 0f;
            point = _axeTrails[0].transform.parent.TransformPoint(center);
            point.y = transform.position.y;
        }
        return point;
    }

    private void UpdateHeavyRangePreview()
    {
        Vector3 impact = HeavyImpactPoint();
        float range = _heavy.Get(Stat.Range, 1);
        float waveRange = Mathf.Max(0f, range + _heavy.Get("ShockDistance", 1)
            - Vector3.Dot(impact - transform.position, FlatForward()));
        var facing = Quaternion.LookRotation(FlatForward());
        if (_heavyRangePreview == null)
        {
            _heavyRangePreview = BerserkerHeavyRangeCue.Spawn(transform.position, facing, impact,
                range, _heavy.Get(Stat.Angle, 1), waveRange, _heavy.Get("ShockAngle", 1), HeavyTrailMaterial(), preview: true);
        }
        else
        {
            _heavyRangePreview.SetRange(transform.position, facing, impact,
                range, _heavy.Get(Stat.Angle, 1), waveRange, _heavy.Get("ShockAngle", 1));
        }
    }

    private void ClearHeavyRangePreview()
    {
        if (_heavyRangePreview != null)
            Destroy(_heavyRangePreview.gameObject);
        _heavyRangePreview = null;
    }

    private void StrikeHeavy()
    {
        float damage = _heavy.Get(Stat.Damage, 1);
        float shockDamage = _heavy.Get("ShockDamage", 1);
        float range = _heavy.Get(Stat.Range, 1);
        float angle = _heavy.Get(Stat.Angle, 1);
        float shockDistance = _heavy.Get("ShockDistance", 1);
        float shockAngle = _heavy.Get("ShockAngle", 1);

        Vector3 origin = transform.position;
        Vector3 forward = FlatForward();
        Vector3 impactPoint = HeavyImpactPoint();
        float waveDistance = Mathf.Max(0f, range + shockDistance - Vector3.Dot(impactPoint - origin, forward));
        ClearHeavyRangePreview();
        BerserkerHeavyRangeCue.Spawn(origin, Quaternion.LookRotation(forward), impactPoint,
            range, angle, waveDistance, shockAngle, HeavyTrailMaterial(), preview: false);
        if (_heavyDustMaterial != null && _heavyCrackMaterial != null)
        {
            BerserkerHeavyImpactVfx.Spawn(impactPoint, Quaternion.LookRotation(forward),
                waveDistance, shockAngle, _heavyDustMaterial, _heavyCrackMaterial, _heavyCrackHeatMaterial,
                _heavyCrackSamples, _heavyCrackLightSegments, _axeTrails != null && _axeTrails.Length > 0 && _axeTrails[0] != null
                    ? _axeTrails[0].sharedMaterial : null);
        }
        else
        {
            SpawnHeavyImpact(impactPoint);
        }

        // 시전 하나에 판정 둘(본 타격, 충격파)이다
        int castId = AttackIds.Next();
        int mainAttackId = AttackIds.Next();
        int shockAttackId = AttackIds.Next();

        int count = Gather(origin, Mathf.Max(range, Vector3.Distance(origin, impactPoint) + waveDistance));

        // 본 타격을 먼저 처리해야 한 적이 두 번 맞지 않는다 (둘 다 닿으면 피해가 큰 본 타격만)
        for (int i = 0; i < count; i++)
        {
            if (TryGetTarget(_overlaps[i], origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint)
                && IsInFan(toTarget, forward, range, angle) && !IsBehindWall(origin, hitPoint) && _hitTargets.Add(target))
            {
                Deal(target, damage, hitPoint, DamageKind.Heavy, SkillSlot.Heavy, mainAttackId, castId);
            }
        }

        for (int i = 0; i < count; i++)
        {
            if (!TryGetTarget(_overlaps[i], origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint))
                continue;

            // 본 타격에 맞은 대상은 중복 제외하고, 찍은 지점에서 퍼지는 부채꼴을 검사한다.
            Vector3 fromImpact = hitPoint - impactPoint;
            fromImpact.y = 0f;
            bool inShock = IsInFan(fromImpact, forward, waveDistance, shockAngle);
            if (inShock && !IsBehindWall(origin, hitPoint) && _hitTargets.Add(target))
                Deal(target, shockDamage, hitPoint, DamageKind.Heavy, SkillSlot.Heavy, shockAttackId, castId);
        }
    }

    // 나(발 위치)에서 대상까지 가슴 높이로 선을 쏴서, 피해를 받지 않는 콜라이더(벽·소품)가 사이에 있으면 가려진 것으로 본다
    private bool IsBehindWall(Vector3 origin, Vector3 targetPoint)
    {
        Vector3 from = origin + Vector3.up * SightHeight;
        Vector3 delta = targetPoint + Vector3.up * SightHeight - from;
        float distance = delta.magnitude;
        if (distance < 0.01f)
            return false;

        int count = Physics.RaycastNonAlloc(from, delta / distance, _sightHits, distance, _sightMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider hit = _sightHits[i].collider;
            if (!hit.transform.IsChildOf(transform) && hit.GetComponentInParent<IDamageable>() == null)
                return true;
        }

        return false;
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
    // 날의 안쪽·바깥쪽을 매 프레임 함께 기록해 두 줄 대신 한 장의 면을 만든다.
    private sealed class BladeRibbon
    {
        private const int Capacity = 192;
        private float _lifetime = 0.22f;
        private readonly float[] _strengths = new float[Capacity];
        private bool _hasPose;
        private Vector3 _previousPosition;
        private Quaternion _previousRotation;
        private Vector3 _previousScale;
        private float _previousTime;
        private readonly Vector3[] _inner = new Vector3[Capacity];
        private readonly Vector3[] _outer = new Vector3[Capacity];
        private readonly float[] _times = new float[Capacity];
        private readonly List<Vector3> _vertices = new(Capacity * 2);
        private readonly List<Color> _colors = new(Capacity * 2);
        private readonly List<Vector2> _uvs = new(Capacity * 2);
        private readonly List<int> _triangles = new((Capacity - 1) * 6);
        private readonly Transform _blade;
        private readonly Vector3 _anchor;
        private readonly GameObject _object;
        private readonly Mesh _mesh;
        private int _count;

        public BladeRibbon(Transform owner, TrailRenderer source, Vector3 anchor)
        {
            _blade = source.transform.parent;
            // 기존 양쪽 끝 중 하나의 위치를 중앙으로 옮겨 날 중심을 기준으로 삼는다.
            _anchor = new Vector3(0f, anchor.y, anchor.z);
            _object = new GameObject("AxeBladeRibbon");
            _object.transform.SetParent(owner, false);
            _mesh = new Mesh { name = "Axe blade sweep" };
            _mesh.MarkDynamic();
            _object.AddComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer renderer = _object.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = source.sharedMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        public void Clear()
        {
            _count = 0;
            _hasPose = false;
            _mesh.Clear();
        }

        public void SetLifetime(float lifetime)
        {
            _lifetime = lifetime;
        }

        public void Update(bool emitting, float now, Gradient gradient, float from, float hit, float until)
        {
            int expired = 0;
            while (expired < _count && now - _times[expired] >= _lifetime)
                expired++;
            if (expired > 0)
            {
                _count -= expired;
                System.Array.Copy(_inner, expired, _inner, 0, _count);
                System.Array.Copy(_outer, expired, _outer, 0, _count);
                System.Array.Copy(_times, expired, _times, 0, _count);
                System.Array.Copy(_strengths, expired, _strengths, 0, _count);
            }

            if (emitting)
            {
                Vector3 position = _blade.position;
                Quaternion rotation = _blade.rotation;
                Vector3 scale = _blade.lossyScale;
                int steps = _hasPose
                    ? Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(
                        Quaternion.Angle(_previousRotation, rotation) / 8f,
                        Vector3.Distance(_previousPosition, position) / 0.1f)), 1, 8)
                    : 1;
                for (int step = 1; step <= steps; step++)
                {
                    float t = (float)step / steps;
                    Vector3 samplePosition = _hasPose ? Vector3.Lerp(_previousPosition, position, t) : position;
                    Quaternion sampleRotation = _hasPose ? Quaternion.Slerp(_previousRotation, rotation, t) : rotation;
                    Vector3 sampleScale = _hasPose ? Vector3.Lerp(_previousScale, scale, t) : scale;
                    float sampleTime = _hasPose ? Mathf.Lerp(_previousTime, now, t) : now;
                    Vector3 inner = samplePosition + sampleRotation * Vector3.Scale(_anchor + Vector3.up * 0.3f, sampleScale);
                    Vector3 outer = samplePosition + sampleRotation * Vector3.Scale(_anchor + Vector3.up * 0.75f, sampleScale);
                    if (_count > 0 && (outer - _outer[_count - 1]).sqrMagnitude < 0.0001f)
                        continue;
                    if (_count == Capacity)
                    {
                        // 고주사율에서도 새 궤적이 끊기지 않도록 가장 오래된 점부터 비운다.
                        System.Array.Copy(_inner, 1, _inner, 0, Capacity - 1);
                        System.Array.Copy(_outer, 1, _outer, 0, Capacity - 1);
                        System.Array.Copy(_times, 1, _times, 0, Capacity - 1);
                        System.Array.Copy(_strengths, 1, _strengths, 0, Capacity - 1);
                        _count--;
                    }
                    float pulse = sampleTime <= hit
                        ? Mathf.InverseLerp(from, hit, sampleTime)
                        : 1f - Mathf.InverseLerp(hit, until, sampleTime);
                    _strengths[_count] = Mathf.Lerp(0.2f, 1f, Mathf.SmoothStep(0f, 1f, pulse));
                    _inner[_count] = inner;
                    _outer[_count] = outer;
                    _times[_count++] = sampleTime;
                }
                _previousPosition = position;
                _previousRotation = rotation;
                _previousScale = scale;
                _previousTime = now;
                _hasPose = true;
            }
            else
            {
                _hasPose = false;
            }

            _vertices.Clear();
            _colors.Clear();
            _uvs.Clear();
            _triangles.Clear();
            for (int i = 0; i < _count; i++)
            {
                float age = Mathf.Clamp01((now - _times[i]) / _lifetime);
                Vector3 center = (_inner[i] + _outer[i]) * 0.5f;
                float taper = 1f - age;
                _vertices.Add(_object.transform.InverseTransformPoint(Vector3.Lerp(center, _inner[i], taper)));
                _vertices.Add(_object.transform.InverseTransformPoint(Vector3.Lerp(center, _outer[i], taper)));
                Color color = gradient.Evaluate(age);
                color.a *= _strengths[i];
                _colors.Add(color);
                _colors.Add(color);
                _uvs.Add(new Vector2(age, 0f));
                _uvs.Add(new Vector2(age, 1f));
                if (i == 0)
                    continue;
                int v = i * 2;
                _triangles.Add(v - 2); _triangles.Add(v - 1); _triangles.Add(v);
                _triangles.Add(v); _triangles.Add(v - 1); _triangles.Add(v + 1);
            }
            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_colors);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetTriangles(_triangles, 0);
            _mesh.RecalculateBounds();
        }

        public void Dispose()
        {
            Object.Destroy(_mesh);
            Object.Destroy(_object);
        }
    }

}
