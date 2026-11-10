using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 쌍석궁 공격(모션만): 좌클릭을 누르는 동안 평타 간격마다 사격 모션을 반복한다. 수치는 직업 데이터(ClassStatsData)의 평타 스킬에서 읽는다.
/// shortcut: 볼트 생성·판정(MG10)과 우클릭 강공격은 아직 없다. 볼트는 시작 0.08초에 만들 예정이라 그 지점은 StartBasic에서 이어 붙인다.
/// </summary>
[RequireComponent(typeof(PlayerAnimator), typeof(PlayerMovement))]
public class RogueAttack : MonoBehaviour
{
    private const string IntervalKey = "Interval";

    // 평타 모션 한 주기(Shoot 상태 속도 1일 때): 사격 클립 1.6초의 1/4. 공속이 빨라져 간격이 이보다 짧아지면 그 비율만큼 모션을 빠르게 재생한다.
    // shortcut: 간격 하한을 두지 않았다. 0.2초 아래로는 모션이 뭉개지므로 공속 특성이 들어올 때 하한을 정한다.
    private const float ClipCycleSeconds = 0.4f;

    private static readonly int AttackSpeedHash = Animator.StringToHash("AttackSpeed");

    [SerializeField] private ClassStatsData _classStats;

    private SkillData _basic;
    private Animator _model;
    private bool _hasAttackSpeed;
    private PlayerAnimator _animator;
    private PlayerMovement _movement;
    private RogueMotionBake _arms;
    private float _interval;
    private float _moveScale;
    private float _actionEndTime;
    private int _shotIndex;
    private bool _isSlowed;

    private void Awake()
    {
        _animator = GetComponent<PlayerAnimator>();
        _movement = GetComponent<PlayerMovement>();
        _arms = GetComponent<RogueMotionBake>();   // 없으면 반동 연출만 빠진다
        _model = GetComponentInChildren<Animator>();
        foreach (AnimatorControllerParameter parameter in _model.parameters)
            _hasAttackSpeed |= parameter.nameHash == AttackSpeedHash;
        _basic = _classStats.GetSkill(SkillSlot.Basic);
        _interval = _basic.Get(IntervalKey, 1);
        _moveScale = _basic.Get(Stat.MoveSpeedMul, 1, 1f);
    }

    private void Update()
    {
        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.isPressed && Time.time >= _actionEndTime && !_animator.IsDodging)
            StartBasic();

        // 행동이 끝나는 순간에만 감속을 푼다
        if (_isSlowed && Time.time >= _actionEndTime)
            SetSlowed(false);
    }

    private void OnDisable()
    {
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
        _animator.PlayAttack(_shotIndex);
        if (_arms != null)
            _arms.Kick(_shotIndex == 0 ? RogueMotionBake.Right : RogueMotionBake.Left, speed);
        _shotIndex = 1 - _shotIndex;
        _actionEndTime = Time.time + _interval;
        SetSlowed(true);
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
