using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>MG11: 한 시전의 세 탄은 같은 CastId, 서로 다른 AttackId를 사용한다.</summary>
    [DefaultExecutionOrder(ControlOrder.MageAttack)]
    [RequireComponent(typeof(PlayerMovement), typeof(PlayerAim), typeof(PlayerAnimator))]
    public class MageAttack : MonoBehaviour, IInterruptible
    {
        // shortcut: 충격파 범위 안 콜라이더가 이 수를 넘으면 넘친 만큼은 맞지 않는다. 적이 이만큼 몰릴 일이 생기면 늘린다.
        private const int MaxOverlapCount = 64;

        [SerializeField] private ClassStatsData _classStats;
        [SerializeField] private CrossbowBolt _projectilePrefab;
        [SerializeField] private Material _shockwaveEffectMaterial;
        [SerializeField] private Transform _muzzle; // 지팡이 끝. 비우면 몸 앞 고정 위치에서 발사한다.

        private PlayerMovement _movement;
        private PlayerAim _aim;
        private PlayerAnimator _animator;
        private ICombatEvents _combat;
        private IHealth _health;
        private IStatusReceiver _status;
        private CharacterControl _control;
        private SkillData _basic;
        private Vector3 _target;
        private float _nextShot;
        private bool _turning;
        private bool _pending;
        private float _fireTime;
        private int _stroke;
        private SkillData _heavy;
        private bool _heavyPending;
        private float _heavyTime;
        private float _nextHeavy;
        private Vector3 _heavyTarget;
        private readonly HashSet<IDamageable> _heavyHits = new();
        private readonly Collider[] _heavyOverlaps = new Collider[MaxOverlapCount];
        private MageShockwaveEffect _shockwaveEffect;

        public float HeavyCooldownRemaining => Mathf.Max(0f, _nextHeavy - Time.time);

        /// <summary>충격파 쿨은 ISkillCooldowns에 등록되지 않고 여기서 센다. 여세가 쓴다. 실제로 줄어든 초를 돌려준다.</summary>
        public float ReduceHeavyCooldown(float seconds)
        {
            float amount = Mathf.Min(seconds, HeavyCooldownRemaining);
            if (amount <= 0f)
                return 0f;
            _nextHeavy -= amount;
            return amount;
        }

        private void Awake()
        {
            _movement = GetComponent<PlayerMovement>();
            _aim = GetComponent<PlayerAim>();
            _animator = GetComponent<PlayerAnimator>();
            _combat = GetComponent<ICombatEvents>();
            _health = GetComponent<IHealth>();
            _status = GetComponent<IStatusReceiver>();
            _control = GetComponent<CharacterControl>();
            _basic = _classStats.GetSkill(SkillSlot.Basic);
            _heavy = _classStats.GetSkill(SkillSlot.Heavy);
        }

        // 입력은 조종 의도(Intent)에서만 읽는다: 플레이어(PlayerControl)든 AI(AIControl)든 같은 경로
        private bool HeavyPressed => _control.Intent.HeavyPressed;

        private bool BasicHeld => _control.Intent.BasicHeld;

        private bool Blocked => _aim.IsStopped || (_health != null && !_health.IsAlive) ||
            (_status != null && (_status.Has(StatusType.Grabbed) || _status.Has(StatusType.Knockdown)));

        private void Update()
        {
            if (Blocked || _animator.IsDodging)
            {
                CancelAttack();
                return;
            }

            if (_animator.IsCastingSkill && _heavyPending)
                CancelAttack();

            if (HeavyPressed)
                TryShockwave(_aim.HasAimInput ? _aim.AimPoint : transform.position);

            if (_heavyPending)
            {
                if (Time.time >= _heavyTime)
                {
                    _heavyPending = false;
                    StrikeShockwave();
                    if (_shockwaveEffect != null) _shockwaveEffect.Burst();
                    _shockwaveEffect = null; // 발동한 연출은 회피나 조작 전환 뒤에도 끝까지 재생한다.
                }
                else
                {
                    return;
                }
            }

            if (_pending && Time.time >= _fireTime)
            {
                _pending = false;
                Fire();
            }

            if (Time.time >= _nextShot)
                _movement.ClearSpeedScale(this);

            if (!_turning && !_pending && !_animator.IsCastingSkill && Time.time >= _nextShot && BasicHeld)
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

        /// <summary>입력과 분리된 실행 진입점. 동료도 지점만 넘겨 같은 충격파를 사용한다.</summary>
        public bool TryShockwave(Vector3 point)
        {
            if (!isActiveAndEnabled || _heavy == null || Blocked || _animator.IsDodging ||
                _animator.IsCastingSkill || _heavyPending || Time.time < _nextHeavy)
            {
                return false;
            }

            Vector3 offset = point - transform.position;
            offset.y = 0f;
            point = transform.position + Vector3.ClampMagnitude(offset, _heavy.Get(Stat.Range, 1));
            if (!_aim.TryGroundHeight(point, out float ground))
                return false;
            point.y = ground;

            CancelAttack();
            _animator.CancelAttackAnimation();
            _heavyTarget = point;
            _heavyTime = Time.time + _heavy.Get(Stat.Windup, 1);
            _nextHeavy = Time.time + _heavy.Get(Stat.Cooldown, 1);
            _heavyPending = true;
            CreateShockwaveVisual();
            return true;
        }

        private void StrikeShockwave()
        {
            int castId = AttackIds.Next();
            int attackId = AttackIds.Next();
            _heavyHits.Clear();
            int count = Physics.OverlapSphereNonAlloc(_heavyTarget, _heavy.Get(Stat.Radius, 1), _heavyOverlaps,
                GameLayers.TargetMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider overlap = _heavyOverlaps[i];
                IDamageable target = overlap.GetComponentInParent<IDamageable>();
                if (target == null || target.Team == Team.Player || !target.IsAlive || !_heavyHits.Add(target))
                    continue;
                var info = new DamageInfo(_heavy.Get(Stat.Damage, 1), gameObject, Team.Player,
                    overlap.ClosestPoint(_heavyTarget), DamageKind.Heavy, SkillSlot.Heavy, attackId, castId);
                DamageResult result = _combat != null ? _combat.Deal(target, info) : target.TakeDamage(info);
                if (!result.Accepted || result.IsKilled)
                    continue;
                var victim = target as Component;
                if (victim == null) continue;
                var direction = Vector3.ProjectOnPlane(victim.transform.position - _heavyTarget, Vector3.up);
                if (direction.sqrMagnitude < 0.0001f) direction = _aim.AttackDirection;
                direction.Normalize();
                float distance = _heavy.Get(Stat.PushDistance, 1);
                IDisplaceable receiver = victim.GetComponentInParent<IDisplaceable>();
                if (receiver != null)
                    receiver.Displace(direction, distance, _heavy.Get("PushDuration", 1, 0.25f));
                else
                    MageShockwavePush.Begin(victim, direction, distance, _heavy.Get("PushDuration", 1, 0.25f));
            }
        }

        private void CreateShockwaveVisual()
        {
            _shockwaveEffect = MageShockwaveEffect.Create(_heavyTarget, _heavy.Get(Stat.Radius, 1),
                _heavy.Get(Stat.Windup, 1), _shockwaveEffectMaterial);
        }

        private void ClearShockwaveVisual()
        {
            if (_shockwaveEffect != null) Destroy(_shockwaveEffect.gameObject);
            _shockwaveEffect = null;
        }

        private void StartAttack()
        {
            _turning = false;
            if (Blocked || _animator.IsDodging || _animator.IsCastingSkill || !BasicHeld)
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

        /// <summary>조종이 바뀔 때: 예약된 발사·충격파와 이동 감속을 정리한다.</summary>
        public void CancelActions()
        {
            CancelAttack();
        }

        public void CancelAttack()
        {
            if (_turning || _pending)
                _aim.CancelFacing();
            _turning = false;
            _pending = false;
            _heavyPending = false;
            ClearShockwaveVisual();
            _movement.ClearSpeedScale(this);
        }

        private void OnDisable()
        {
            CancelAttack();
        }
    }
}
