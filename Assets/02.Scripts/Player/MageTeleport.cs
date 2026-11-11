using UnityEngine;
using UnityEngine.InputSystem;

namespace BoneBreaker
{
    /// <summary>MG09-3: 이동 성공 시에만 쿨타임과 도착 무적을 시작한다.</summary>
    [DefaultExecutionOrder(-75)]
    [RequireComponent(typeof(PlayerMovement), typeof(PlayerAim), typeof(PlayerAnimator))]
    public class MageTeleport : MonoBehaviour, IDamageModifier
    {
        [SerializeField] private ClassStatsData _classStats;

        private PlayerMovement _movement;
        private PlayerAim _aim;
        private PlayerAnimator _animator;
        private MageAttack _attack;
        private IHealth _health;
        private IStatusReceiver _status;
        private Health _modifierHost;
        private SkillData _dodge;
        private float _nextUse;
        private float _invulnerableUntil;
        private int _teleportFrame = -1;

        public bool IsTeleporting => _teleportFrame == Time.frameCount;

        private void Awake()
        {
            _movement = GetComponent<PlayerMovement>();
            _aim = GetComponent<PlayerAim>();
            _animator = GetComponent<PlayerAnimator>();
            _attack = GetComponent<MageAttack>();
            _health = GetComponent<IHealth>();
            _status = GetComponent<IStatusReceiver>();
            // IHealth에는 수정자 등록 API가 없어 등록/해제에만 실제 호스트를 사용한다.
            _modifierHost = GetComponent<Health>();
            _dodge = _classStats.GetSkill(SkillSlot.Dodge);
        }

        private void OnEnable()
        {
            if (_modifierHost != null)
                _modifierHost.AddModifier(this);
        }

        private void OnDisable()
        {
            if (_modifierHost != null)
                _modifierHost.RemoveModifier(this);
            _invulnerableUntil = 0f;
            _teleportFrame = -1;
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
                TryTeleport();
        }

        public bool TryTeleport()
        {
            if (!isActiveAndEnabled || Time.time < _nextUse || _aim.IsStopped || _movement.IsLeaping ||
                (_health != null && !_health.IsAlive) ||
                (_status != null && (_status.Has(StatusType.Grabbed) || _status.Has(StatusType.Knockdown))))
            {
                return false;
            }

            Vector3 direction = _movement.HasMoveInput ? _movement.MoveDirection : -_aim.AttackDirection;
            if (_movement.Teleport(direction, _dodge.Get("Distance", 1)) <= 0f)
                return false;

            _teleportFrame = Time.frameCount;
            _nextUse = Time.time + _dodge.Get(Stat.Cooldown, 1);
            _invulnerableUntil = Time.time + _dodge.Get("InvincibleEnd", 1);
            if (_attack != null)
                _attack.CancelAttack();
            _aim.CancelFacing();
            _animator.CancelSkill();
            _animator.CancelAttackAnimation();
            return true;
        }

        public float Modify(in DamageInfo info, float amount)
        {
            return Time.time < _invulnerableUntil ? 0f : amount;
        }
    }
}
