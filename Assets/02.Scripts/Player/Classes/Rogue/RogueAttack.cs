using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// 둘 다 회전 완료 후 모션을 시작한다.
/// - 좌클릭: 좌클릭을 누르는 동안 평타 간격마다 좌우 석궁이 번갈아 쏜다. 0.08초 뒤에, 입력 순간 고정한 조준점을 향해 모이게 쏜다.
/// - 우클릭: 준비 0.18초 뒤에 입력 순간 고정한 방향의 부채꼴 안의 적마다 한 번씩 피해를 준다. 볼트 여러 발은 연출이고 판정은 부채꼴 한 번이다.
/// 우클릭 시전 중에는 새 좌클릭 발사가 멈춘다. 회피로 준비 동작이 끊기면 판정·볼트가 생기지 않는다(이미 나간 볼트는 이어진다).
/// 평타 볼트 피해의 증오(RogueHatred) 배율은 볼트가 적중 시점에 곱한다.
/// shortcut: 피해에 특성·레벨 배율은 적용하지 않는다. 벽 뒤 적을 걸러내지 않는다(광전사 강공격과 같다).

[RequireComponent(typeof(PlayerAnimator), typeof(PlayerMovement), typeof(PlayerAim))]
[RequireComponent(typeof(CombatEvents))]
public class RogueAttack : MonoBehaviour, IInterruptible
{
    private const string IntervalKey = "Interval";
    // 평타 공격 속도 배율. 실제 간격 = Interval / 배율. 에셋 값만 바꿔 밸런스를 조절한다 (없으면 1배)
    private const string AttackSpeedMulKey = "AttackSpeedMul";

    // 평타 모션 한 주기(Shoot 상태 속도 1일 때): 사격 클립 1.6초의 1/4. 공속이 빨라져 간격이 이보다 짧아지면 그 비율만큼 모션을 빠르게 재생한다.
    // shortcut: 간격 하한을 두지 않았다. 0.2초 아래로는 모션이 뭉개지므로 공속 특성이 들어올 때 하한을 정한다.
    private const float ClipCycleSeconds = 0.4f;

    private const string ProjectileSpeedKey = "ProjectileSpeed";

    // 조준점이 발사 위치에서 이보다 가까우면 조준점 대신 입력 순간의 방향으로 쏜다 (방향이 뒤집히는 것을 막는다)
    private const float MinConvergeDistance = 1f;

    // 발사 위치가 그 아래 지면보다 최소한 이만큼(m) 위에 있게 한다
    private const float MuzzleClearance = 0.5f;

    // 다발 사격 연출: 한쪽 석궁이 쏘는 볼트 수 (양쪽 합쳐 2배)
    private const int VisualBoltsPerSide = 10;

    // 다발 사격 연출의 고저: 볼트를 바깥쪽부터 차례로 이 높이만큼(m) 올리고 내려서 쏜다. 방향은 수평 그대로라 적에게 맞는 연출은 유지된다.
    // 볼트 높이가 가슴 근처(0.85m)에서 ±0.3m 안이라 바닥에 닿거나 적 머리 위로 지나가지 않는다.
    private static readonly float[] VisualHeights = { 0.3f, -0.15f, 0.15f, -0.3f };

    // shortcut: 부채꼴 범위 안 콜라이더가 32개를 넘으면 넘친 만큼은 맞지 않는다. 레이어 마스크로 지형을 거르면 줄어든다. 적이 이만큼 몰리면 늘린다.
    private const int MaxOverlapCount = 32;

    private const int Right = 0;
    private const int Left = 1;

    private static readonly int AttackSpeedHash = Animator.StringToHash("AttackSpeed");

    [SerializeField] private ClassStatsData _classStats;
    [SerializeField] private CrossbowBolt _boltPrefab;
    [SerializeField] private GameObject _muzzleFlashPrefab;   // 쏠 때 총구에서 터지는 임시 파티클. 비어 있으면 연출만 빠진다.

    // 볼트가 나오는 위치(몸 기준). 구운 사격 자세에서 석궁 끝을 잰 값이다.
    [SerializeField] private Vector3 _rightMuzzle = new(0.7f, 0.85f, 1.1f);
    [SerializeField] private Vector3 _leftMuzzle = new(-0.5f, 0.82f, 1.2f);

    private readonly Collider[] _overlaps = new Collider[MaxOverlapCount];
    private readonly HashSet<IDamageable> _hitTargets = new();

    private SkillData _basic;
    private SkillData _heavy;
    private Animator _model;
    private bool _hasAttackSpeed;
    private PlayerAnimator _animator;
    private PlayerMovement _movement;
    private PlayerAim _aim;
    private ICombatEvents _combatEvents;
    private CharacterControl _control;
    private RogueMotionBake _arms;
    private float _interval;
    private float _moveScale;
    private float _damage;
    private float _range;
    private float _boltSpeed;
    private float _boltSpawnDelay;   // 모션 시작부터 볼트가 나가기까지. 공속이 빨라지면 모션과 같은 비율로 짧아진다
    private float _actionEndTime;
    private int _shotIndex;
    private bool _isSlowed;

    private bool _hasPendingBolt;
    private float _boltTime;
    private int _boltSide;
    private Vector3 _shotDirection;
    private Vector3 _shotAimPoint;
    private bool _hasShotAimPoint;
    private float _shotPitch;   // 입력 순간의 경사 각도 (오르막이면 +). 볼트가 지형을 따라 날아가게 한다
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

    private void Awake()
    {
        _animator = GetComponent<PlayerAnimator>();
        _movement = GetComponent<PlayerMovement>();
        _aim = GetComponent<PlayerAim>();
        _combatEvents = GetComponent<ICombatEvents>();
        _control = GetComponent<CharacterControl>();
        _arms = GetComponent<RogueMotionBake>();   // 없으면 반동 연출만 빠진다
        _model = GetComponentInChildren<Animator>();
        foreach (AnimatorControllerParameter parameter in _model.parameters)
            _hasAttackSpeed |= parameter.nameHash == AttackSpeedHash;

        _basic = _classStats.GetSkill(SkillSlot.Basic);
        _moveScale = _basic.Get(Stat.MoveSpeedMul, 1, 1f);
        _damage = _basic.Get(Stat.Damage, 1);
        _range = _basic.Get(Stat.Range, 1);
        _boltSpeed = _basic.Get(ProjectileSpeedKey, 1);
        _boltSpawnDelay = _basic.Get(Stat.Windup, 1);

        _heavy = _classStats.GetSkill(SkillSlot.Heavy);
        _heavyWindup = _heavy.Get(Stat.Windup, 1);
        _heavyRecovery = _heavy.Get(Stat.Recovery, 1);
        _heavyCooldown = _heavy.Get(Stat.Cooldown, 1);
        _heavyMoveScale = _heavy.Get(Stat.MoveSpeedMul, 1, 1f);
    }

    private void Update()
    {
        if (_aim.IsStopped || _animator.IsDodging || _movement.IsLeaping)
        {
            // 회피로 준비 동작이 끊기면 판정·볼트는 생기지 않는다
            _hasPendingBolt = false;
            _hasPendingHeavy = false;
            _heavyRequested = false;
            _aim.CancelFacing();
            if (_isSlowed) SetSlowed(false);
            return;
        }

        if (!_aim.IsTurning)
            _heavyRequested = false;

        if (_hasPendingBolt && Time.time >= _boltTime)
        {
            _hasPendingBolt = false;
            if (!_animator.IsDodging)
                FireBolt(_boltSide);
        }

        if (_hasPendingHeavy && Time.time >= _heavyHitTime)
        {
            _hasPendingHeavy = false;
            StrikeHeavy();
        }

        // 스킬 시전 중에는 평타·강공격 입력을 받지 않는다
        // 입력은 조종 의도(Intent)에서만 읽는다: 플레이어(PlayerControl)든 AI(AIControl)든 같은 경로
        bool heavyPressed = _control.Intent.HeavyPressed;
        bool basicHeld = _control.Intent.BasicHeld;
        if (!_animator.IsCastingSkill)
        {
            // 쿨타임(2.5초)이 모션(0.4초)보다 길어서 쿨타임만 보면 시전 중 재입력도 막힌다
            if (heavyPressed && Time.time >= _nextHeavyTime)
            {
                // 방향을 입력 순간에 고정한다 (회전 대기·준비 동작 중 마우스가 움직여도 이번 시전은 바뀌지 않는다)
                _heavyRequested = true;
                _heavyDirection = _aim.AttackDirection;
                _heavyPitch = _aim.HasAimInput ? _aim.AimPitch : 0f;
                _aim.Face(_heavyDirection, StartHeavy);
            }
            else if (!_heavyRequested && !_aim.IsTurning && basicHeld && Time.time >= _actionEndTime)
            {
                // 방향과 조준점을 입력 순간에 고정한다
                _shotDirection = _aim.AttackDirection;
                _shotAimPoint = _aim.AimPoint;
                _hasShotAimPoint = _aim.HasAimInput;
                _shotPitch = _hasShotAimPoint ? _aim.AimPitch : 0f;
                _aim.Face(_shotDirection, StartBasic);
            }
        }

        // 행동이 끝나는 순간에만 감속을 푼다
        if (_isSlowed && Time.time >= _actionEndTime)
            SetSlowed(false);
    }

    private void OnDisable()
    {
        CancelActions();
    }

    /// <summary>조종이 바뀌거나 꺼질 때: 예약된 볼트·부채꼴 판정·방향 요청·이동 감속을 정리한다.</summary>
    public void CancelActions()
    {
        _hasPendingBolt = false;
        _hasPendingHeavy = false;
        _heavyRequested = false;
        _aim.CancelFacing();
        if (_isSlowed)
            SetSlowed(false);
    }

    private void StartBasic()
    {
        if (_animator.IsCastingSkill)   // 방향을 도는 사이에 스킬이 시작됐으면 버린다
            return;

        // 간격은 쏠 때마다 읽는다: 에디터에서 에셋의 AttackSpeedMul을 바꾸면 바로 반영된다
        _interval = _basic.Get(IntervalKey, 1) / Mathf.Max(_basic.Get(AttackSpeedMulKey, 1, 1f), 0.01f);

        // 공속이 빨라 간격이 모션 한 주기보다 짧아지면 그만큼 빠르게 재생한다 (모션을 새로 굽지 않는다)
        float speed = ClipCycleSeconds / _interval;
        if (_hasAttackSpeed)
            _model.SetFloat(AttackSpeedHash, speed);

        // 0은 오른손, 1은 왼손: 쏠 때마다 번갈아 쏜다 (애니메이터가 ComboIndex로 팔을 고른다)
        int side = _shotIndex;
        _animator.PlayAttack(side);
        if (_arms != null)
            _arms.Kick(side == Right ? RogueMotionBake.Right : RogueMotionBake.Left, speed);

        _hasPendingBolt = true;
        _boltSide = side;
        _boltTime = Time.time + _boltSpawnDelay / speed;

        _shotIndex = 1 - _shotIndex;
        _actionEndTime = Time.time + _interval;
        _aim.Hold(_interval);
        SetSlowed(true, _moveScale);
    }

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
        _nextHeavyTime = Time.time + _heavyCooldown;   // 쿨타임은 시전을 시작한 순간부터 센다
        _aim.Hold(_heavyWindup + _heavyRecovery);
        SetSlowed(true, _heavyMoveScale);
    }

    private void FireBolt(int side)
    {
        Vector3 origin = MuzzlePosition(side == Right ? _rightMuzzle : _leftMuzzle);

        // 좌우 발사 위치에서 평행하게 쏘면 정면 적을 놓치므로, 입력 순간에 고정한 조준점 쪽으로 수평 방향을 모은다.
        Vector3 direction = _shotDirection;
        if (_hasShotAimPoint)
        {
            Vector3 toAim = _shotAimPoint - origin;
            toAim.y = 0f;
            if (toAim.magnitude >= MinConvergeDistance)
                direction = toAim.normalized;
        }

        // 경사에서는 볼트가 경사면과 평행하게 날아간다 (수평으로 쏘면 오르막에서 몇 m 앞 경사면에 박힌다)
        direction = _aim.WithPitch(direction, _shotPitch);

        CrossbowBolt bolt = Instantiate(_boltPrefab, origin, Quaternion.LookRotation(direction));
        if (_muzzleFlashPrefab != null)
            Instantiate(_muzzleFlashPrefab, origin, Quaternion.LookRotation(direction));

        // 한 발은 시전 하나이자 판정 하나다
        int castId = AttackIds.Next();
        int attackId = AttackIds.Next();
        // 경사에서는 볼트가 경사 방향으로 날아가므로, 수평으로 사거리만큼 가도록 경사면 길이로 늘린다
        bolt.Launch(_combatEvents, gameObject, direction, _boltSpeed, _range / Mathf.Cos(_shotPitch * Mathf.Deg2Rad), _damage, attackId, castId);
    }

    // 부채꼴 판정은 한 번이고, 볼트 여러 발은 연출이다
    private void StrikeHeavy()
    {
        float damage = _heavy.Get(Stat.Damage, 1);
        float range = _heavy.Get(Stat.Range, 1);
        float angle = _heavy.Get(Stat.Angle, 1);

        int castId = AttackIds.Next();
        int attackId = AttackIds.Next();

        Vector3 origin = transform.position;
        Vector3 forward = _heavyDirection;
        _hitTargets.Clear();
        // 후보만 경사 여유(SlopeReachScale)만큼 넓게 모은다. 거리·각도는 아래에서 수평 기준으로 다시 검사한다
        int count = Physics.OverlapSphereNonAlloc(origin, range * PlayerAim.SlopeReachScale, _overlaps, GameLayers.TargetMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider overlap = _overlaps[i];
            if (overlap.transform.IsChildOf(transform))
                continue;

            // 바닥·벽처럼 피해를 받지 않는 콜라이더, 같은 편, 이미 죽은 대상은 걸러진다
            IDamageable target = overlap.GetComponentInParent<IDamageable>();
            if (target == null || target.Team == Team.Player || !target.IsAlive)
                continue;

            Vector3 hitPoint = overlap.ClosestPoint(origin);
            Vector3 toTarget = hitPoint - origin;
            toTarget.y = 0f;
            if (toTarget.magnitude > range || Vector3.Angle(forward, toTarget) > angle * 0.5f || !_hitTargets.Add(target))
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

    // 몸 기준 발사 위치. 오르막에서 앞쪽 지면이 올라와 발사 위치가 땅에 묻히면 지면 위 MuzzleClearance까지만 올린다 (내리막은 그대로 둔다).
    private Vector3 MuzzlePosition(Vector3 local)
    {
        Vector3 position = transform.TransformPoint(local);
        if (_aim.TryGroundHeight(new Vector3(position.x, transform.position.y, position.z), out float ground))
            position.y = Mathf.Max(position.y, ground + MuzzleClearance);

        return position;
    }

    private void SetSlowed(bool slowed, float scale = 1f)
    {
        _isSlowed = slowed;
        if (slowed)
            _movement.SetSpeedScale(this, scale);
        else
            _movement.ClearSpeedScale(this);
    }
}
