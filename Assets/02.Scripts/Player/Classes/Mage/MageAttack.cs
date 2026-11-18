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

        // 충격파 이펙트를 놓을 지면을 찾는 레이(조준 지면 점 위 VisualProbeUp에서 VisualProbeLength만큼 아래로)와 걸을 수 있는 면의 최소 법선 y(약 60도까지)
        private const float VisualProbeUp = 2.5f;
        private const float VisualProbeLength = 6f;
        private const float VisualMinNormalY = 0.5f;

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
                _target = AimTarget();
                _turning = true;
                _aim.Face(_aim.AttackDirection, StartAttack);
            }
        }

        // 평타 입력 순간의 조준점(세 발이 모이는 곳): 커서 방향으로 사거리까지, 높이는 경사를 따른다.
        // 사거리 안이면 커서가 가리킨 실제 지면 높이를 쓴다. 사거리 끝에서 잘렸거나 커서가 없으면 입력 순간의 조준 각도(AimPitch)로 이어서 올린다.
        // 지면을 다시 쏴서 찾으면 위 1.5m·아래 1m 밖의 경사에서 놓쳐 볼트가 수평으로 나간다(사거리 8m에서 오르막 약 12°, 내리막 약 8°부터).
        private Vector3 AimTarget()
        {
            float range = _basic.Get(Stat.Range, 1);
            Vector3 offset = _aim.HasAimInput ? _aim.AimPoint - transform.position : _aim.AttackDirection * range;
            float cursorHeight = offset.y;   // 커서가 가리킨 지면이 내 발보다 높은(낮은) 만큼
            offset.y = 0f;
            bool beyondRange = offset.magnitude > range;
            offset = Vector3.ClampMagnitude(offset, range);

            float pitch = _aim.HasAimInput ? _aim.AimPitch : 0f;
            float height = _aim.HasAimInput && !beyondRange ? cursorHeight : offset.magnitude * Mathf.Tan(pitch * Mathf.Deg2Rad);
            return transform.position + offset + Vector3.up * (height + _basic.Get("MuzzleHeight", 1));
        }

        /// <summary>입력과 분리된 실행 진입점. 동료도 지점만 넘겨 같은 충격파를 사용한다.</summary>
        public bool TryShockwave(Vector3 point)
        {
            if (!isActiveAndEnabled || _heavy == null || Blocked || _animator.IsDodging ||
                _animator.IsCastingSkill || _heavyPending || Time.time < _nextHeavy)
            {
                return false;
            }

            // 사거리에서 잘리면 높이도 같은 비율로 줄여 조준점이 경사를 따르게 한다 (입력의 조준점 y는 커서가 가리킨 실제 지면 높이다).
            // 지면을 다시 쏴서 찾으면 위 1.5m·아래 1m 밖의 경사에서 놓치므로, 찾았을 때만 그 높이로 맞추고 못 찾아도 시전을 포기하지 않는다
            Vector3 delta = point - transform.position;
            float flat = new Vector2(delta.x, delta.z).magnitude;
            float range = _heavy.Get(Stat.Range, 1);
            point = transform.position + (flat > range ? delta * (range / flat) : delta);
            if (_aim.TryGroundHeight(point, out float ground))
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

        // 충격파는 조준 지면 점을 중심으로 한 구로 판정하므로 경사면에서는 경사면 위의 원이다. 이펙트도 지면 법선에 맞춰 기울여 판정과 같은 모양으로 보이게 한다.
        // 걸을 수 없는 면이거나 지면이 없으면 수평으로 둔다
        private void CreateShockwaveVisual()
        {
            Vector3 point = _heavyTarget;
            Vector3 normal = Vector3.up;
            if (Physics.Raycast(point + Vector3.up * VisualProbeUp, Vector3.down, out RaycastHit hit, VisualProbeLength, GameLayers.TerrainMask,
                    QueryTriggerInteraction.Ignore) && hit.normal.y >= VisualMinNormalY)
            {
                point = hit.point;
                normal = hit.normal;
            }

            _shockwaveEffect = MageShockwaveEffect.Create(point, _heavy.Get(Stat.Radius, 1),
                _heavy.Get(Stat.Windup, 1), _shockwaveEffectMaterial, normal);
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
