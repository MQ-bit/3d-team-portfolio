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
        [Tooltip("등장 연출 시간(초). 이 동안 무적 (Minion·Rogue 0.8, Brute 1.2)")]
        [SerializeField] private float _spawnSeconds = 0.8f;

        [Header("기본 공격")]
        [SerializeField] private float _attackDamage = 6f;
        [SerializeField] private float _attackInterval = 1f;
        [SerializeField] private float _attackRange = 1.5f;
        [SerializeField] private float _attackWindup = 0.4f;
        [SerializeField] private float _attackRecovery = 0.5f;
        [Tooltip("기본 공격 판정 부채꼴 각도(도) (Minion 90, Brute 100, Rogue 90 — 기획 7.1 범위는 제안)")]
        [SerializeField, Range(0f, 360f)] private float _attackAngle = 90f;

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
        [Tooltip("Brute 돌진: 경고 시작 후 방향을 고정하는 시점(초). 가안 0.6 (기획 7.3)")]
        [SerializeField] private float _chargeAimLockSeconds;
        [Tooltip("Brute 돌진을 시작하는 최소 거리(m). 최대는 SpecialRange. 가안 3 (기획 7.3)")]
        [SerializeField] private float _chargeMinRange;
        [Tooltip("Brute 돌진이 끝난 뒤 숨 고르기 시간(초). 가안 0.8 (기획 7.3)")]
        [SerializeField] private float _chargeRecoverySeconds;
        [Tooltip("Brute 돌진에 넘어진 대상(플레이어·동료)이 저절로 일어나기까지 시간(초). 0이면 풀릴 때까지. 가안 2 (11/16 기획)")]
        [SerializeField] private float _chargeKnockdownSeconds;
        [Tooltip("Brute 돌진 속도 곡선. 0 = 등속, 0.5 = 출발 1.5배 → 끝 0.5배. 평균 속도(ChargeSpeed)·거리·시간은 그대로. 가안 0.5")]
        [SerializeField, Range(0f, 1f)] private float _chargeEaseOut;
        [Tooltip("Rogue 측면 접근 각도(도). 대상이 바라보는 방향 기준")]
        [SerializeField] private Vector2 _flankAngleRange = new Vector2(100f, 140f);
        [SerializeField] private Vector2 _flankDistanceRange = new Vector2(5f, 7f);
        [Tooltip("Rogue 덮치기를 시작하는 최소 거리(m). 최대는 SpecialRange. 이보다 가까우면 기본 공격만 한다. 가안 3 (11/16 사용자 결정, 최대 SpecialRange 10)")]
        [SerializeField] private float _pounceMinRange;
        [Tooltip("Rogue 덮치기 대기시간이 끝났는데 대상이 최소 거리보다 가까우면, 대상에게서 이 거리까지 물러난 뒤 바로 덮친다(m). 가안 6")]
        [SerializeField] private float _pounceBackoffDistance;
        [Tooltip("Rogue가 덮치기 전에 걸어서 물러나는 속도(m/s). 가안 2.5")]
        [SerializeField] private float _pounceBackoffSpeed;
        [Tooltip("Rogue 덮치기: 경고 시작 후 착지 지점을 고정하는 시점(초). 경고 시간은 SpecialWarning. 가안 0.5")]
        [SerializeField] private float _pounceAimLockSeconds;
        [Tooltip("Rogue 덮치기 도약 시간(초). 가장 멀리(SpecialRange) 뛸 때 기준이고 가까우면 짧아진다. 가안 0.55")]
        [SerializeField] private float _pounceLeapSeconds;
        [Tooltip("Rogue 덮치기 착지 판정 반경(m). 가안 1.2")]
        [SerializeField] private float _pounceCatchRadius;
        [Tooltip("Rogue 덮치기가 빗나갔을 때 비틀거리는 시간(초). 가안 1")]
        [SerializeField] private float _pounceMissStumbleSeconds;
        [Tooltip("Rogue 붙잡기가 풀렸을 때 튕겨 나가는 거리(m). 가안 2")]
        [SerializeField] private float _grabReleaseKnockback;
        [Tooltip("Rogue 붙잡기가 풀린 뒤 기절 시간(초). 가안 1")]
        [SerializeField] private float _grabReleaseStunSeconds;
        [Tooltip("Rogue 붙잡기가 풀리고 기절이 끝난 뒤 물러나는 거리(m). 가안 8")]
        [SerializeField] private float _grabRetreatDistance;

        [Header("상태 이상 내성")]
        [Tooltip("기본 공격·강공격 경직 내성. 1 = 경직 무시")]
        [SerializeField, Range(0f, 1f)] private float _staggerResistanceBasic;
        [Tooltip("스킬 경직 내성. 0.5 = 스킬 경직 시간의 50%만 받음")]
        [SerializeField, Range(0f, 1f)] private float _staggerResistanceSkill;
        [SerializeField] private bool _pullImmune;
        [SerializeField] private bool _knockbackImmune;
        [Tooltip("넘어짐 면역 (스킬이 상태 수신기에 거는 Knockdown을 받지 않는다). Brute true (11/16 사용자 결정)")]
        [SerializeField] private bool _knockdownImmune;

        [Header("공격 슬롯")]
        [SerializeField] private bool _usesAttackSlot = true;

        public EnemyType EnemyType => _enemyType;
        public float MaxHp => _maxHp;
        public float MoveSpeed => _moveSpeed;
        public float DetectRange => _detectRange;
        public float SpawnSeconds => _spawnSeconds;
        public float AttackDamage => _attackDamage;
        public float AttackInterval => _attackInterval;
        public float AttackRange => _attackRange;
        public float AttackWindup => _attackWindup;
        public float AttackRecovery => _attackRecovery;
        public float AttackAngle => _attackAngle;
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
        public float ChargeAimLockSeconds => _chargeAimLockSeconds;
        public float ChargeMinRange => _chargeMinRange;
        public float ChargeRecoverySeconds => _chargeRecoverySeconds;
        public float ChargeKnockdownSeconds => _chargeKnockdownSeconds;
        public float ChargeEaseOut => _chargeEaseOut;
        public Vector2 FlankAngleRange => _flankAngleRange;
        public Vector2 FlankDistanceRange => _flankDistanceRange;
        public float PounceMinRange => _pounceMinRange;
        public float PounceBackoffDistance => _pounceBackoffDistance;
        public float PounceBackoffSpeed => _pounceBackoffSpeed;
        public float PounceAimLockSeconds => _pounceAimLockSeconds;
        public float PounceLeapSeconds => _pounceLeapSeconds;
        public float PounceCatchRadius => _pounceCatchRadius;
        public float PounceMissStumbleSeconds => _pounceMissStumbleSeconds;
        public float GrabReleaseKnockback => _grabReleaseKnockback;
        public float GrabReleaseStunSeconds => _grabReleaseStunSeconds;
        public float GrabRetreatDistance => _grabRetreatDistance;
        public float StaggerResistanceBasic => _staggerResistanceBasic;
        public float StaggerResistanceSkill => _staggerResistanceSkill;
        public bool PullImmune => _pullImmune;
        public bool KnockbackImmune => _knockbackImmune;
        public bool KnockdownImmune => _knockdownImmune;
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
