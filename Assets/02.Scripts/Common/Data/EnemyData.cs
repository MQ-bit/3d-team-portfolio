using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 적 하나의 수치 (적 상세 기획서 12.1). 기본값은 Minion 기준이고 Brute·Rogue는 에셋에서 바꾼다.
    /// 쓰지 않는 필드(Minion의 특수 스킬 등)는 0으로 둔다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Enemy", fileName = "Enemy_")]
    public class EnemyData : ScriptableObject
    {
        [SerializeField] private EnemyType _enemyType;

        [Header("기본")]
        [SerializeField] private float _maxHp = 40f;
        [SerializeField] private float _moveSpeed = 3.5f;
        [SerializeField] private float _detectRange = 10f;

        [Header("기본 공격")]
        [SerializeField] private float _attackDamage = 6f;
        [SerializeField] private float _attackInterval = 1f;
        [SerializeField] private float _attackRange = 1.5f;
        [SerializeField] private float _attackWindup = 0.4f;
        [SerializeField] private float _attackRecovery = 0.5f;

        [Header("특수 스킬 (Brute 돌진 / Rogue 덮치기)")]
        [SerializeField] private float _specialWarning;
        [SerializeField] private float _specialRange;
        [SerializeField] private float _specialDamage;
        [Tooltip("Rogue 붙잡은 동안 초당 피해")]
        [SerializeField] private float _specialDamagePerSecond;
        [SerializeField] private float _specialCooldown;
        [SerializeField] private StatusType _specialStatus;
        [Tooltip("플레이어가 무력화에서 벗어나는 데 필요한 연타 횟수")]
        [SerializeField] private int _escapeMashCount;
        [SerializeField] private float _chargeSpeed;
        [SerializeField] private float _chargeWidth;
        [Tooltip("Brute 돌진 중 벽 충돌 기절 시간")]
        [SerializeField] private float _wallStunSeconds;
        [Tooltip("Rogue 측면 접근 각도(도). 대상이 바라보는 방향 기준")]
        [SerializeField] private Vector2 _flankAngleRange = new Vector2(100f, 140f);
        [SerializeField] private Vector2 _flankDistanceRange = new Vector2(5f, 7f);

        [Header("상태 이상 내성")]
        [Tooltip("기본 공격·강공격 경직 내성. 1 = 경직 무시")]
        [SerializeField, Range(0f, 1f)] private float _staggerResistanceBasic;
        [Tooltip("스킬 경직 내성. 0.5 = 스킬 경직 시간의 50%만 받음")]
        [SerializeField, Range(0f, 1f)] private float _staggerResistanceSkill;
        [SerializeField] private bool _pullImmune;
        [SerializeField] private bool _knockbackImmune;

        [Header("공격 슬롯")]
        [SerializeField] private bool _usesAttackSlot = true;

        public EnemyType EnemyType => _enemyType;
        public float MaxHp => _maxHp;
        public float MoveSpeed => _moveSpeed;
        public float DetectRange => _detectRange;
        public float AttackDamage => _attackDamage;
        public float AttackInterval => _attackInterval;
        public float AttackRange => _attackRange;
        public float AttackWindup => _attackWindup;
        public float AttackRecovery => _attackRecovery;
        public float SpecialWarning => _specialWarning;
        public float SpecialRange => _specialRange;
        public float SpecialDamage => _specialDamage;
        public float SpecialDamagePerSecond => _specialDamagePerSecond;
        public float SpecialCooldown => _specialCooldown;
        public StatusType SpecialStatus => _specialStatus;
        public int EscapeMashCount => _escapeMashCount;
        public float ChargeSpeed => _chargeSpeed;
        public float ChargeWidth => _chargeWidth;
        public float WallStunSeconds => _wallStunSeconds;
        public Vector2 FlankAngleRange => _flankAngleRange;
        public Vector2 FlankDistanceRange => _flankDistanceRange;
        public float StaggerResistanceBasic => _staggerResistanceBasic;
        public float StaggerResistanceSkill => _staggerResistanceSkill;
        public bool PullImmune => _pullImmune;
        public bool KnockbackImmune => _knockbackImmune;
        public bool UsesAttackSlot => _usesAttackSlot;

        /// <summary>공격 종류에 따른 경직 내성. SkillTick은 경직 자체를 만들지 않으므로 1을 돌려준다.</summary>
        public float GetStaggerResistance(DamageKind kind)
        {
            switch (kind)
            {
                case DamageKind.Basic:
                case DamageKind.Heavy:
                    return _staggerResistanceBasic;
                case DamageKind.Skill:
                    return _staggerResistanceSkill;
                default:
                    return 1f;
            }
        }
    }
}
