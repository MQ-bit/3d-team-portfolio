using UnityEngine;

namespace BoneBreaker
{
    /// <summary>MG11: 한 시전의 세 탄은 같은 CastId, 서로 다른 AttackId를 사용한다.</summary>
    [DefaultExecutionOrder(ControlOrder.MageAttack)]
    [RequireComponent(typeof(PlayerMovement), typeof(PlayerAim), typeof(PlayerAnimator))]
    [RequireComponent(typeof(SkillCooldowns))]
    public partial class MageAttack : MonoBehaviour, IInterruptible
    {
        [SerializeField] private ClassStatsData _classStats;
        [SerializeField] private CrossbowBolt _projectilePrefab;
        [SerializeField] private Material _shockwaveEffectMaterial;
        [SerializeField] private MageGravityFieldVfx _gravityFieldVfx;
        [Tooltip("중력장 둔화 효과 (유지 연출: 감전 표시). 비우면 연출 없는 기본 둔화")]
        [SerializeField] private StatusDef _gravitySlowStatus;
        [SerializeField] private Transform _muzzle; // 지팡이 끝. 비우면 몸 앞 고정 위치에서 발사한다.

        private PlayerMovement _movement;
        private PlayerAim _aim;
        private PlayerAnimator _animator;
        private ICombatEvents _combat;
        private IHealth _health;
        private IStatusReceiver _status;
        private CharacterControl _control;
        private SkillCooldowns _cooldowns;
        private ITraitRunner _traits;

        private float TraitValue(SkillSlot slot, string key, float value)
        {
            return _traits?.Stats.Resolve(slot, key, value) ?? value;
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
            _cooldowns = GetComponent<SkillCooldowns>();
            _traits = GetComponent<ITraitRunner>();
            _basic = _classStats.GetSkill(SkillSlot.Basic);
            _heavy = _classStats.GetSkill(SkillSlot.Heavy);
        }

        private void Start()
        {
            _cooldowns.Register(SkillSlot.Heavy, _heavy);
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
                    SpawnGravityField();
                    // 밀어내는 파동 대신 중력장이 펼쳐지므로 응축광은 여기서 거둔다
                    ClearShockwaveVisual();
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
