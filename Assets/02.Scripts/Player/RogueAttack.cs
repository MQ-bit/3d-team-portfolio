using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 쌍석궁 공격(MG10): 좌클릭을 누르는 동안 평타 간격마다 좌우 석궁이 번갈아 볼트를 쏜다. 수치는 직업 데이터(ClassStatsData)의 평타 스킬에서 읽는다.
/// 회전 완료 후 모션을 시작하고 0.08초 뒤에 입력 순간 고정한 방향으로 쏜다. 회피로 준비 동작이 끊기면 볼트는 생기지 않는다.
/// shortcut: 우클릭 강공격(다발 사격)은 아직 없고, 피해에 패시브·특성·레벨 배율은 적용하지 않는다.
/// </summary>
[RequireComponent(typeof(PlayerAnimator), typeof(PlayerMovement), typeof(PlayerAim))]
[RequireComponent(typeof(CombatEvents))]
public class RogueAttack : MonoBehaviour
{
    private const string IntervalKey = "Interval";

    // 평타 모션 한 주기(Shoot 상태 속도 1일 때): 사격 클립 1.6초의 1/4. 공속이 빨라져 간격이 이보다 짧아지면 그 비율만큼 모션을 빠르게 재생한다.
    // shortcut: 간격 하한을 두지 않았다. 0.2초 아래로는 모션이 뭉개지므로 공속 특성이 들어올 때 하한을 정한다.
    private const float ClipCycleSeconds = 0.4f;

    // 기획서: 모션 시작 0.08초에 볼트 생성. 공속이 빨라지면 모션과 같은 비율로 짧아진다.
    private const float BoltSpawnDelay = 0.08f;

    // shortcut: 볼트 비행 속도는 기획서에 없어서 가안(20m/s)이다. 정해지면 스킬 데이터(ProjectileSpeed)로 옮긴다.
    private const float BoltSpeed = 20f;

    private const int Right = 0;
    private const int Left = 1;

    private static readonly int AttackSpeedHash = Animator.StringToHash("AttackSpeed");

    [SerializeField] private ClassStatsData _classStats;
    [SerializeField] private CrossbowBolt _boltPrefab;
    [SerializeField] private GameObject _muzzleFlashPrefab;   // 쏠 때 총구에서 터지는 임시 파티클. 비어 있으면 연출만 빠진다.

    // 볼트가 나오는 위치(몸 기준). 구운 사격 자세에서 석궁 끝을 잰 값이다.
    [SerializeField] private Vector3 _rightMuzzle = new(0.7f, 0.85f, 1.1f);
    [SerializeField] private Vector3 _leftMuzzle = new(-0.5f, 0.82f, 1.2f);

    private SkillData _basic;
    private Animator _model;
    private bool _hasAttackSpeed;
    private PlayerAnimator _animator;
    private PlayerMovement _movement;
    private PlayerAim _aim;
    private ICombatEvents _combatEvents;
    private RogueMotionBake _arms;
    private float _interval;
    private float _moveScale;
    private float _damage;
    private float _range;
    private float _actionEndTime;
    private int _shotIndex;
    private bool _isSlowed;

    private bool _hasPendingBolt;
    private float _boltTime;
    private int _boltSide;
    private Vector3 _shotDirection;

    private void Awake()
    {
        _animator = GetComponent<PlayerAnimator>();
        _movement = GetComponent<PlayerMovement>();
        _aim = GetComponent<PlayerAim>();
        _combatEvents = GetComponent<ICombatEvents>();
        _arms = GetComponent<RogueMotionBake>();   // 없으면 반동 연출만 빠진다
        _model = GetComponentInChildren<Animator>();
        foreach (AnimatorControllerParameter parameter in _model.parameters)
            _hasAttackSpeed |= parameter.nameHash == AttackSpeedHash;

        _basic = _classStats.GetSkill(SkillSlot.Basic);
        _interval = _basic.Get(IntervalKey, 1);
        _moveScale = _basic.Get(Stat.MoveSpeedMul, 1, 1f);
        _damage = _basic.Get(Stat.Damage, 1);
        _range = _basic.Get(Stat.Range, 1);
    }

    private void Update()
    {
        if (_aim.IsStopped || _animator.IsDodging || _movement.IsLeaping)
        {
            _hasPendingBolt = false;
            _aim.CancelFacing();
            if (_isSlowed) SetSlowed(false);
            return;
        }
        if (_hasPendingBolt && Time.time >= _boltTime)
        {
            _hasPendingBolt = false;
            if (!_animator.IsDodging)
                FireBolt(_boltSide);
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.isPressed && Time.time >= _actionEndTime && !_aim.IsTurning)
        {
            _shotDirection = _aim.AttackDirection;
            _aim.Face(_shotDirection, StartBasic);
        }

        // 행동이 끝나는 순간에만 감속을 푼다
        if (_isSlowed && Time.time >= _actionEndTime)
            SetSlowed(false);
    }

    private void OnDisable()
    {
        _hasPendingBolt = false;
        _aim.CancelFacing();
        if (_isSlowed)
            SetSlowed(false);
    }

    private void StartBasic()
    {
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
        _boltTime = Time.time + BoltSpawnDelay / speed;

        _shotIndex = 1 - _shotIndex;
        _actionEndTime = Time.time + _interval;
        _aim.Hold(_interval);
        SetSlowed(true);
    }

    private void FireBolt(int side)
    {
        Vector3 origin = transform.TransformPoint(side == Right ? _rightMuzzle : _leftMuzzle);

        // 회전 대기나 준비 동작 중 입력이 바뀌어도 이번 발의 방향은 바뀌지 않는다.
        Vector3 direction = _shotDirection;

        CrossbowBolt bolt = Instantiate(_boltPrefab, origin, Quaternion.LookRotation(direction));
        if (_muzzleFlashPrefab != null)
            Instantiate(_muzzleFlashPrefab, origin, Quaternion.LookRotation(direction));

        // 한 발은 시전 하나이자 판정 하나다
        int castId = AttackIds.Next();
        int attackId = AttackIds.Next();
        bolt.Launch(_combatEvents, gameObject, direction, BoltSpeed, _range, _damage, attackId, castId);
    }

    private void SetSlowed(bool slowed)
    {
        _isSlowed = slowed;
        if (slowed)
            _movement.SetSpeedScale(this, _moveScale);
        else
            _movement.ClearSpeedScale(this);
    }
}
