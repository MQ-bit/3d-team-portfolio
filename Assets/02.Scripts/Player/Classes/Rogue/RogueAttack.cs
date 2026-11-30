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
public partial class RogueAttack : MonoBehaviour, IInterruptible
{
    // 발사 위치가 그 아래 지면보다 최소한 이만큼(m) 위에 있게 한다
    private const float MuzzleClearance = 0.5f;

    private static readonly int AttackSpeedHash = Animator.StringToHash("AttackSpeed");

    [SerializeField] private ClassStatsData _classStats;
    [SerializeField] private CrossbowBolt _boltPrefab;
    [SerializeField] private GameObject _muzzleFlashPrefab;   // 쏠 때 총구에서 터지는 임시 파티클. 비어 있으면 연출만 빠진다.

    // 볼트가 나오는 위치(몸 기준). 구운 사격 자세에서 석궁 끝을 잰 값이다.
    [SerializeField] private Vector3 _rightMuzzle = new(0.7f, 0.85f, 1.1f);
    [SerializeField] private Vector3 _leftMuzzle = new(-0.5f, 0.82f, 1.2f);

    private MeleeFanQuery _fan;   // 우클릭 부채꼴 판정 도우미 (벽 가림은 쓰지 않는다)

    private SkillData _basic;
    private SkillData _heavy;
    private Animator _model;
    private bool _hasAttackSpeed;
    private PlayerAnimator _animator;
    private PlayerMovement _movement;
    private PlayerAim _aim;
    private ICombatEvents _combatEvents;
    private ITraitRunner _traits;
    private SkillCooldowns _cooldowns;
    private RogueHatred _hatred;
    private CharacterControl _control;
    private RogueMotionBake _arms;
    private float _actionEndTime;
    private bool _isSlowed;

    private void Awake()
    {
        _animator = GetComponent<PlayerAnimator>();
        _movement = GetComponent<PlayerMovement>();
        _aim = GetComponent<PlayerAim>();
        _combatEvents = GetComponent<ICombatEvents>();
        _traits = GetComponent<ITraitRunner>();
        TryGetComponent(out _cooldowns);
        TryGetComponent(out _hatred);
        _control = GetComponent<CharacterControl>();
        _fan = new MeleeFanQuery(transform, 0);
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

    private void Start()
    {
        if (_cooldowns != null)
            _cooldowns.Register(SkillSlot.Heavy, _heavy);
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
            // 쿨타임을 끈 테스트에서도 아직 나가지 않은 다발 사격은 덮어쓰지 않는다
            if (heavyPressed && !_hasPendingHeavy && HeavyReady)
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
