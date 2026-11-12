using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BoneBreaker
{
    /// <summary>MG11: 한 시전의 세 탄은 같은 CastId, 서로 다른 AttackId를 사용한다.</summary>
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(PlayerMovement), typeof(PlayerAim), typeof(PlayerAnimator))]
    public class MageAttack : MonoBehaviour
    {
        [SerializeField] private ClassStatsData _classStats;
        [SerializeField] private CrossbowBolt _projectilePrefab;
        [SerializeField] private Transform _muzzle; // 지팡이 끝. 비우면 몸 앞 고정 위치에서 발사한다.

        private PlayerMovement _movement;
        private PlayerAim _aim;
        private PlayerAnimator _animator;
        private ICombatEvents _combat;
        private IHealth _health;
        private IStatusReceiver _status;
        private SkillData _basic;
        private Vector3 _target;
        private float _nextShot;
        private bool _turning;
        private bool _pending;
        private float _fireTime;
        private int _stroke;

        private void Awake()
        {
            _movement = GetComponent<PlayerMovement>();
            _aim = GetComponent<PlayerAim>();
            _animator = GetComponent<PlayerAnimator>();
            _combat = GetComponent<ICombatEvents>();
            _health = GetComponent<IHealth>();
            _status = GetComponent<IStatusReceiver>();
            _basic = _classStats.GetSkill(SkillSlot.Basic);
        }

        private bool Blocked => _aim.IsStopped || (_health != null && !_health.IsAlive) ||
            (_status != null && (_status.Has(StatusType.Grabbed) || _status.Has(StatusType.Knockdown)));

        private void Update()
        {
            if (Blocked || _animator.IsDodging)
            {
                CancelAttack();
                return;
            }

            if (_pending && Time.time >= _fireTime)
            {
                _pending = false;
                Fire();
            }

            if (Time.time >= _nextShot)
                _movement.ClearSpeedScale(this);

            if (!_turning && !_pending && !_animator.IsCastingSkill && Time.time >= _nextShot &&
                Mouse.current != null && Mouse.current.leftButton.isPressed)
            {
                Vector3 direction = _aim.AttackDirection;
                Vector3 offset = _aim.HasAimInput ? _aim.AimPoint - transform.position : direction * _basic.Get(Stat.Range, 1);
                offset.y = 0f;
                offset = Vector3.ClampMagnitude(offset, _basic.Get(Stat.Range, 1));
                _target = transform.position + offset;
                if (_aim.TryGroundHeight(_target, out float height))
                    _target.y = height;
                _target.y += _basic.Get("MuzzleHeight", 1);
                _turning = true;
                _aim.Face(direction, StartAttack);
            }
        }

        private void StartAttack()
        {
            _turning = false;
            if (Blocked || _animator.IsDodging || _animator.IsCastingSkill ||
                Mouse.current == null || !Mouse.current.leftButton.isPressed)
            {
                return;
            }

            float interval = _basic.Get("Interval", 1);
            _nextShot = Time.time + interval;
            _fireTime = Time.time + _basic.Get(Stat.Windup, 1);
            _pending = true;
            _animator.PlayAttack(_stroke); // 안쪽 베기(0)와 바깥쪽 베기(1)를 번갈아 쓴다.
            _stroke ^= 1;
            _aim.Hold(interval);
            _movement.SetSpeedScale(this, _basic.Get(Stat.MoveSpeedMul, 1, 1f));
        }

        private void Fire()
        {
            int castId = AttackIds.Next();
            int count = Mathf.RoundToInt(_basic.Get("Projectiles", 1));
            for (int i = 0; i < count; i++)
            {
                float side = i - (count - 1) * 0.5f;
                Vector3 origin = _muzzle != null
                    ? _muzzle.position + transform.right * (side * _basic.Get("MuzzleSpacing", 1))
                    : transform.position + Vector3.up * _basic.Get("MuzzleHeight", 1) + transform.forward * _basic.Get("MuzzleForward", 1) +
                      transform.right * (side * _basic.Get("MuzzleSpacing", 1));
                if (_aim.TryGroundHeight(origin, out float ground))
                    origin.y = Mathf.Max(origin.y, ground + _basic.Get("GroundClearance", 1));
                Vector3 delta = _target - origin;
                if (delta.sqrMagnitude <= Mathf.Epsilon)
                    continue;
                CrossbowBolt projectile = Instantiate(_projectilePrefab, origin, Quaternion.LookRotation(delta));
                projectile.Launch(_combat, gameObject, delta.normalized, _basic.Get("ProjectileSpeed", 1),
                    delta.magnitude + _basic.Get("DespawnAllowance", 1), _basic.Get(Stat.Damage, 1), AttackIds.Next(), castId);
            }
        }

        public void CancelAttack()
        {
            if (_turning || _pending)
                _aim.CancelFacing();
            _turning = false;
            _pending = false;
            _movement.ClearSpeedScale(this);
        }

        private void OnDisable()
        {
            CancelAttack();
        }
    }
}
