using UnityEngine;

/// <summary>
/// 광전사·쌍석궁의 회피(구르기·도약): 쿨타임, 도약 이동, 무적 구간을 맡는다. 모션은 PlayerAnimator.PlayDodge가 재생한다.
/// 마법사는 순간이동이라 MageTeleport가 따로 맡는다(이 컴포넌트를 붙이지 않는다). 수치는 SkillData(Dodge 슬롯)에서 읽는다.
/// 동료 AI도 Intent.DodgePressed로 같은 길을 쓴다.
/// </summary>
[RequireComponent(typeof(PlayerMovement), typeof(PlayerAim), typeof(PlayerAnimator))]
public sealed class PlayerDodge : MonoBehaviour
{
    [SerializeField] private BoneBreaker.SkillData _dodge;

    private PlayerMovement _movement;
    private PlayerAim _aim;
    private PlayerAnimator _animator;
    private BoneBreaker.CharacterControl _control;
    private BoneBreaker.Health _health;
    private float _nextDodgeTime;
    private float _invulnerableFrom;   // 회피 무적 구간(Time.time). 회피가 없었으면 0, 0이라 구간이 비어 있다
    private float _invulnerableTo;

    private void Awake()
    {
        _movement = GetComponent<PlayerMovement>();
        _aim = GetComponent<PlayerAim>();
        _animator = GetComponent<PlayerAnimator>();
        _control = GetComponent<BoneBreaker.CharacterControl>();
        _health = GetComponent<BoneBreaker.Health>();
    }

    private void Update()
    {
        if (_control.Intent.DodgePressed)
            TryDodge();

        // 회피 무적: 구간 안에서는 끝까지 남은 시간만큼 건다 (Health는 더 긴 쪽을 유지하므로 매 프레임 불러도 된다).
        // 시간 무적이라 돌진·덮치기도 막힌다 (덮치기는 IsInvulnerable을 직접 본다)
        if (_health != null && Time.time >= _invulnerableFrom && Time.time < _invulnerableTo)
            _health.SetInvulnerable(_invulnerableTo - Time.time);
    }

    // 입력이 없으면 조준 반대 방향으로 회피한다. 이제 몸은 조준이 아니라 이동 방향을 보므로 조준 방향은 PlayerAim에서 가져온다.
    // 무적 구간은 회피 시작 기준 InvincibleStart~InvincibleEnd초다.
    private void TryDodge()
    {
        if (_dodge == null || _animator.IsDead || _animator.IsDown || !_animator.HasDodgeMotion || _animator.IsDodging ||
            Time.time < _nextDodgeTime)
        {
            return;
        }

        Vector3 direction = _movement.HasMoveInput ? _movement.MoveDirection : -_aim.AttackDirection;
        float distance = _movement.Leap(direction, _dodge.Get("Distance", 1), _dodge.Get("Duration", 1));
        if (distance <= 0f)
            return;

        _nextDodgeTime = Time.time + _dodge.Get("Cooldown", 1);
        _invulnerableFrom = Time.time + _dodge.Get("InvincibleStart", 1);
        _invulnerableTo = Time.time + _dodge.Get("InvincibleEnd", 1);
        _animator.PlayDodge(direction);
    }
}
