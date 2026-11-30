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
        [Tooltip("가안 (11/26). 기본 공격 예비 동작 중에도 대상 쪽으로 따라붙는 속도 (이동 속도 배율). 0이면 제자리에서 휘두른다. 11/26: 미니언은 방향을 고정하고 이 속도로 돌진하므로 1 안팎(칼 1.2, 창 1.1)으로 둬서 뒤로 걷기만 하면 따라잡히게 한다")]
        [SerializeField, Min(0f)] private float _attackWindupChaseSpeed;
        [Tooltip("가안 (11/26). 판정 순간 대상 쪽으로 달려드는 최대 거리 (m). 이미 가까우면 덜 달려든다. 0이면 없음. 칼 1.2, 창 1.5")]
        [SerializeField, Min(0f)] private float _attackLungeDistance;
        [Tooltip("가안 (11/26 송재현). 미니언이 공격 거리 밖에서 시작하는 돌진 공격의 예비 동작(초). 방향을 고정하고 돌진하므로 짧은 공격(AttackWindup)보다 길게 둬서 잘 움직이면 피하게 한다. 0이면 AttackWindup")]
        [SerializeField, Min(0f)] private float _dashWindup;
        [Tooltip("가안 (11/26 송재현). 돌진 공격으로 달려오는 동안 플레이어 쪽으로 몸을 트는 속도(도/초). 휘두르기 시작부터는 고정. 빠를수록 따라붙고 느릴수록 옆으로 피하기 쉽다. 가안 180")]
        [SerializeField, Min(0f)] private float _dashTurnSpeed = 180f;
        [Tooltip("가안 (11/26 송재현). Brute 돌진 조준(경고 앞부분) 동안 대상 쪽으로 도는 속도(도/초). 방향 고정 순간 튀지 않고 이 속도로만 돈다. 0이면 AimTurnSpeed. 가안 150")]
        [SerializeField, Min(0f)] private float _chargeTurnSpeed;
        [Tooltip("가안 (11/26 송재현). 나올 때 이 확률로 모델을 좌우 반전해 왼손잡이로 만든다 (무기·휘두르는 방향이 반대). 0이면 모두 오른손잡이. 가안: 미니언 0.1")]
        [SerializeField, Range(0f, 1f)] private float _leftHandedChance;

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
        [Tooltip("Brute 돌진에 맞은 대상을 돌진 방향으로 밀어내는 거리(m). 0이면 밀지 않는다. 받는 쪽에 IDisplaceable이 있어야 밀린다. 가안 2.5")]
        [SerializeField, Min(0f)] private float _chargeKnockbackDistance;
        [Tooltip("Brute 돌진 밀어내기에 걸리는 시간(초). 가안 0.3")]
        [SerializeField, Min(0f)] private float _chargeKnockbackSeconds;
        [Tooltip("Brute 돌진이 넘어뜨릴 수 없는 대상(상태 이상 면역, 예: 광폭화)에 막혔을 때 뒤로 튕겨 나는 거리(m). 그 뒤 WallStunSeconds만큼 기절. 0이면 제자리 기절. 가안 1.2 (11/18)")]
        [SerializeField, Min(0f)] private float _chargeBounceDistance;
        [Tooltip("Brute 돌진 튕겨 나기에 걸리는 시간(초). 가안 0.25 (11/18)")]
        [SerializeField, Min(0f)] private float _chargeBounceSeconds;
        [Tooltip("Rogue 측면 접근 각도(도). 대상이 바라보는 방향 기준")]
        [SerializeField] private Vector2 _flankAngleRange = new Vector2(100f, 140f);
        [SerializeField] private Vector2 _flankDistanceRange = new Vector2(5f, 7f);
        [Tooltip("Rogue 덮치기를 시작하는 최소 거리(m). 최대는 SpecialRange. 이보다 가까우면 기본 공격만 한다. 가안 3 (11/16 사용자 결정, 최대 SpecialRange 10)")]
        [SerializeField] private float _pounceMinRange;
        [Tooltip("Rogue 덮치기 대기시간이 끝났는데 대상이 최소 거리보다 가까우면, 대상에게서 이 거리까지 물러난 뒤 바로 덮친다(m). 가안 6")]
        [SerializeField] private float _pounceBackoffDistance;
        [Tooltip("Rogue가 덮치기 전에 걸어서 물러나는 속도(m/s). 가안 2.5")]
        [SerializeField] private float _pounceBackoffSpeed;
        [Tooltip("Rogue가 덮치기 전에 물러날 자리로 고르지 않는 대상 정면 범위(정면에서 좌우 각도, 도). 0이면 정면도 고른다. 가안 45")]
        [SerializeField] private float _pounceBackoffFrontAngle;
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
        [Tooltip("Rogue 붙잡은 동안 초당 피해를 이 간격(초)마다 한 번씩 나눠 준다. 찌르기 모션도 이 간격으로 나온다 (가안)")]
        [SerializeField] private float _grabTickSeconds = 1f;
        [Tooltip("가안 (11/27 송재현). Rogue가 숨은 뒤(덮치기 대기시간이 끝난 뒤) 이 시간(초)이 지나도 못 덮쳤으면 옆·뒤 잡기·물러나기를 건너뛰고 뛸 수 있는 곳에서 바로 덮친다. 0이면 끈다")]
        [SerializeField, Min(0f)] private float _pounceForceSeconds;
        [Tooltip("가안 (11/27 송재현). Rogue가 붙잡은 동안 받은 피해가 최대 체력의 이 비율을 넘으면 놓고 튕겨 나간다. 0이면 맞아도 놓지 않는다 (F로만 구출)")]
        [SerializeField, Range(0f, 1f)] private float _grabBreakDamageRatio;
        [Tooltip("가안 (11/27 송재현). F 구출 발차기가 닿는 순간 동료 주변 이 반경(m) 안의 적을 밀쳐낸다. 0이면 밀치지 않는다")]
        [SerializeField, Min(0f)] private float _rescuePushRadius;
        [Tooltip("가안 (11/27 송재현). 구출 밀쳐내기로 밀려나는 거리(m)")]
        [SerializeField, Min(0f)] private float _rescuePushDistance;
        [Tooltip("가안 (11/27 송재현). 구출 밀쳐내기로 밀려나는 데 걸리는 시간(초)")]
        [SerializeField, Min(0.01f)] private float _rescuePushSeconds = 0.25f;
        [Tooltip("가안 (11/27 송재현). 구출 밀쳐내기에 맞은 적이 넘어져 있는 시간(초). 넘어짐 면역(Brute)은 밀리기만 한다. 0이면 넘어뜨리지 않는다")]
        [SerializeField, Min(0f)] private float _rescueKnockdownSeconds;

        [Header("Brute 갑옷 단계 (11/24, 가안)")]
        [Tooltip("체력 비율이 이 값 이하가 되면 2단계(망토 찢김·2연타). 0이면 단계 변화 없음. 가안 0.6")]
        [SerializeField, Range(0f, 1f)] private float _armorStage2HpRatio;
        [Tooltip("체력 비율이 이 값 이하가 되면 3단계(격노: 붉은 눈·커짐·연속 돌진). 가안 0.3")]
        [SerializeField, Range(0f, 1f)] private float _armorStage3HpRatio;
        [Tooltip("단계가 바뀔 때 비틀거리고 포효하는 시간(초). 이 동안 멈춰 있어 반격 타이밍이 된다. 가안 2")]
        [SerializeField, Min(0f)] private float _armorBreakSeconds;
        [Tooltip("2단계 이동 속도 배율. 가안 1.3")]
        [SerializeField, Min(0f)] private float _stage2MoveMultiplier = 1f;
        [Tooltip("2단계 공격 속도 배율 (판정 뒤 시간만 줄인다. 예비 동작은 그대로라 피할 수 있다). 가안 1.4")]
        [SerializeField, Min(0.01f)] private float _stage2AttackSpeedMultiplier = 1f;
        [Tooltip("3단계 이동 속도 배율. 가안 1.6")]
        [SerializeField, Min(0f)] private float _stage3MoveMultiplier = 1f;
        [Tooltip("3단계 공격 속도 배율. 가안 1.8")]
        [SerializeField, Min(0.01f)] private float _stage3AttackSpeedMultiplier = 1f;
        [Tooltip("3단계에서 돌진을 연달아 쓰는 횟수 (1이면 연달아 쓰지 않음). 가안 2")]
        [SerializeField, Min(1)] private int _stage3ChargeChain = 1;
        [Tooltip("연달아 돌진할 때 앞 돌진이 끝나고 다음 돌진을 시작할 수 있기까지(초). 가안 0.3")]
        [SerializeField, Min(0f)] private float _chargeChainDelay;
        [Tooltip("이어지는 돌진의 최소 거리(m). 빗나간 돌진은 대상 바로 앞에서 멈추므로 첫 돌진(ChargeMinRange)보다 짧게 둔다. 가안 1")]
        [SerializeField, Min(0f)] private float _chainChargeMinRange;
        [Tooltip("3단계 돌진 대기시간 배율 (0.5 = 절반). 가안 0.5")]
        [SerializeField, Min(0f)] private float _stage3ChargeCooldownMultiplier = 1f;
        [Tooltip("2단계부터 2연타: 첫 판정 뒤 둘째 예비 동작을 시작하기까지(초). 가안 0.2")]
        [SerializeField, Min(0f)] private float _comboGapSeconds;
        [Tooltip("2연타 둘째 휘두르기의 예비 동작 시간(초). 첫 휘두르기(AttackWindup)보다 짧다. 가안 0.35")]
        [SerializeField, Min(0.01f)] private float _comboSecondWindup = 0.35f;

        [Header("Rogue 치고 빠지기·등 뒤 공격 (11/24, 가안)")]
        [Tooltip("한 번 파고들어 기본 공격을 몇 번 한 뒤 빠지는지 (최소, 최대, 무작위). 0이면 치고 빠지지 않는다. 가안 1~2")]
        [SerializeField] private Vector2Int _skirmishStrikeRange;
        [Tooltip("빠질 때 대상에게서 벗어나는 거리(m). 이 반지름으로 대상 둘레를 돈다. 가안 3.5")]
        [SerializeField, Min(0f)] private float _skirmishRadius;
        [Tooltip("둘레를 돌다가 등 쪽을 못 잡아도 파고드는 시간(초). 대상이 계속 돌아서는 경우. 가안 3")]
        [SerializeField, Min(0f)] private float _skirmishTimeout;
        [Tooltip("대상 정면 기준 이 각도(도) 밖이면 등 뒤로 본다. 둘레를 돌다 여기 들어서면 파고들고, 여기서 때리면 피해 배율. 가안 110")]
        [SerializeField, Range(90f, 179f)] private float _backstabAngle = 110f;
        [Tooltip("등 뒤에서 때린 기본 공격의 피해 배율 (1이면 보통). 가안 3 (기본 5 → 등 뒤 15, 11/24 사용자 결정)")]
        [SerializeField, Min(1f)] private float _backstabMultiplier = 1f;

        [Header("원거리 공격·버프 (Wizard)")]
        [Tooltip("원거리 적이 대상과 두는 거리 (최소, 최대 m). 최소보다 가까우면 물러나고, 보통은 그 가운데쯤에 선다. 공격 사거리는 AttackRange. 가안 4~9 (11/18)")]
        [SerializeField] private Vector2 _rangedKeepDistance;
        [Tooltip("마법탄 속도(m/s). 가안 8 (11/18)")]
        [SerializeField, Min(0f)] private float _projectileSpeed;
        [Tooltip("버프 공격 속도 증가 비율. 0.3 = 30% 빠르게. 예비 동작은 그대로 두고 판정 뒤·회복 시간만 줄인다. 가안 0.3 (11/18)")]
        [SerializeField, Min(0f)] private float _buffAttackSpeedBonus;
        [Tooltip("버프 이동 속도 증가 비율. 0.3 = 30% 빠르게. 가안 0.3 (11/18)")]
        [SerializeField, Min(0f)] private float _buffMoveSpeedBonus;
        [Tooltip("버프 지속 시간(초). 다시 받으면 겹치지 않고 시간만 다시 채운다. 가안 6 (11/18)")]
        [SerializeField, Min(0f)] private float _buffSeconds;
        [Tooltip("반경(SpecialRange) 안에 버프를 받을 적이 이 수 이상일 때만 건다. 가안 2 (11/18)")]
        [SerializeField, Min(1)] private int _buffMinAllies = 1;
        [Tooltip("한 번에 버프를 거는 최대 수. 반경 안에서 가까운 적부터. 가안 5 (11/18)")]
        [SerializeField, Min(1)] private int _buffMaxTargets = 5;
        [Tooltip("원거리 적이 설 자리를 다시 정하는 간격(초). 짧으면 무리가 움직일 때마다 자리가 떨린다. 가안 0.5 (11/20)")]
        [SerializeField, Min(0f)] private float _rangedRepositionInterval = 0.5f;
        [Tooltip("설 자리에서 이 거리(m) 안이면 도착으로 보고 멈춰 대상을 바라본다. 가안 0.75 (11/20)")]
        [SerializeField, Min(0f)] private float _rangedArriveDistance = 0.75f;
        [Tooltip("물러나야 하는데 이 시간(초) 동안 RangedStuckSpeed보다 느리면 막힌 것으로 보고 그 자리에서 쏜다. 가안 0.5 (11/20)")]
        [SerializeField, Min(0f)] private float _rangedStuckSeconds = 0.5f;
        [Tooltip("막힘 판정 속도(m/s). 물러나는 중 이보다 느리면 막힌 것으로 센다. 가안 0.3 (11/20)")]
        [SerializeField, Min(0f)] private float _rangedStuckSpeed = 0.3f;

        [Header("상태 이상 내성")]
        [Tooltip("기본 공격·강공격 경직 내성. 1 = 경직 무시")]
        [SerializeField, Range(0f, 1f)] private float _staggerResistanceBasic;
        [Tooltip("스킬 경직 내성. 0.5 = 스킬 경직 시간의 50%만 받음")]
        [SerializeField, Range(0f, 1f)] private float _staggerResistanceSkill;
        [SerializeField] private bool _pullImmune;
        [SerializeField] private bool _knockbackImmune;
        [Tooltip("넘어짐 면역 (스킬이 상태 수신기에 거는 Knockdown을 받지 않는다). Brute true (11/16 사용자 결정)")]
        [SerializeField] private bool _knockdownImmune;

        [Header("행동 공통 (세 종류 같은 값, 가안)")]
        [Tooltip("기본 공격 예비 동작·Brute 돌진 조준·Rogue 덮치기 조준 중 대상 쪽으로 도는 속도(도/초) (가안)")]
        [SerializeField] private float _aimTurnSpeed = 540f;
        [Tooltip("이 시간(초) 이상인 경직을 받으면 공격 슬롯을 내놓는다. 짧은 경직은 자리를 지킨다 (가안)")]
        [SerializeField] private float _longStaggerSeconds = 3f;
        [Tooltip("노릴 대상을 다시 고르는 간격(초) (가안)")]
        [SerializeField] private float _retargetInterval = 0.5f;
        [Tooltip("새 후보가 지금 대상보다 이 거리(m) 넘게 더 가까울 때만 대상을 바꾼다 (가안)")]
        [SerializeField] private float _retargetSwitchMargin = 2f;

        [Header("특수 몬스터 연계 (가안, 11/26 송재현)")]
        [Tooltip("이 거리(m) 안에 넘어지거나 붙잡힌 파티원이 있으면 그쪽을 먼저 노린다 (로그·브루트가 무력화한 대상에 몰려든다). 0이면 끔. 가안: 미니언 8, 폭탄병 14")]
        [SerializeField, Min(0f)] private float _preferIncapacitatedRange;
        [Tooltip("넘어지거나 붙잡힌 대상을 기본 공격으로 때릴 때 피해 배율. 가안: 미니언 1.5, 나머지 1")]
        [SerializeField, Min(0f)] private float _incapacitatedDamageMultiplier = 1f;
        [Tooltip("Brute 돌진에 밀려난 대상이 벽에 부딪히면 주는 추가 피해. 0이면 없음. 가안 15")]
        [SerializeField, Min(0f)] private float _chargeWallSlamDamage;
        [Tooltip("핵심 스킬(브루트 돌진·로그 덮치기·마법사 마법탄) 예측 조준. 대상이 움직이던 속도로 맞을 때까지 간다고 보고 그 자리를 노린다. 0 = 지금 자리, 1 = 완전히 예측. 가안 1")]
        [SerializeField, Min(0f)] private float _aimLeadRatio;
        [Tooltip("폭탄병 심지가 타는 동안 대상 쪽으로 따라가는 속도(m/s). 경고 원이 진하게 깜빡이기 시작하면 멈춘다. 0이면 제자리. 가안 4 (플레이어 5보다 느리게)")]
        [SerializeField, Min(0f)] private float _fuseChaseSpeed;

        [Header("공격 슬롯")]
        [SerializeField] private bool _usesAttackSlot = true;
        [Tooltip("슬롯이 다 찼을 때 대상 둘레에서 서성이며 기다리는 원의 반지름 (최소, 최대 m) (가안)")]
        [SerializeField] private Vector2 _slotWaitRadiusRange = new Vector2(2.5f, 3.5f);
        [Tooltip("대상과 거리가 (대기 원 최대 반지름 + 이 값, m) 안이면 슬롯을 요청한다 (가안)")]
        [SerializeField] private float _slotEngageMargin = 1.5f;
        [Tooltip("슬롯을 가진 채 대상과 거리가 (슬롯 요청 거리 + 이 값, m)보다 멀어지면 슬롯을 돌려준다 (가안)")]
        [SerializeField] private float _slotReleaseMargin = 2f;
        [Tooltip("기다리는 중 대상과 거리가 (대기 원 최대 반지름 + 이 값, m)보다 멀어지면 다시 쫓는다 (가안)")]
        [SerializeField] private float _slotWaitLeaveMargin = 3f;
        [Tooltip("기다리는 중 슬롯을 다시 요청하는 간격(초). 첫 요청은 이 값의 1~2배 사이로 흩뜨린다 (가안)")]
        [SerializeField] private float _slotRetryInterval = 0.5f;
        [Tooltip("기다리며 서성일 때 이동 속도 배율 (가안)")]
        [SerializeField] private float _slotWaitSpeedMultiplier = 0.5f;
        [Tooltip("슬롯까지 거리가 이 시간(초) 동안 줄지 않으면 막힌 것으로 보고, 공격 거리 안이면 그 자리에서 때린다 (가안)")]
        [SerializeField] private float _slotBlockedSeconds = 0.5f;
        [Tooltip("공격 거리 밖에서 이 시간(초) 넘게 막혀 있으면 슬롯을 내놓고 기다린다 (가안)")]
        [SerializeField] private float _slotGiveUpSeconds = 2f;

        [Header("접근 경로 비틀기 (가안, 11/25)")]
        [Tooltip("멀리서 다가올 때 대상 둘레로 비트는 최대 각도(°). 적마다 왼쪽·오른쪽 성향이 달라 나선을 그리며 부채꼴로 다가온다 " +
                 "(같은 곳에서 나와도 줄줄이 오지 않음). 0이면 곧장 (가안)")]
        [SerializeField, Range(0f, 80f)] private float _approachSpreadAngle;
        [Tooltip("대상과 거리가 x m 이하면 비틀지 않고(곧장), y m 이상이면 최대로 비튼다 (가안)")]
        [SerializeField] private Vector2 _approachSpreadFadeRange = new Vector2(6f, 14f);
        [Tooltip("비틀 때 노리는 지점의 대상 거리 = 지금 거리 × 이 값 (한 번에 이만큼 안쪽으로 파고들며 옆으로 돈다). 작을수록 가파르게 휜다 (가안)")]
        [SerializeField, Range(0.3f, 1f)] private float _approachLeadRatio = 0.6f;

        [Header("대기 자리 나누기 (가안, 11/25)")]
        [Tooltip("슬롯을 기다리는 적이 새 대기 자리를 고를 때, 지금 서 있는 쪽에서 좌우로 이 각도(°) 안을 후보로 삼는다 (대상을 가로질러 반대편으로 가지 않게)")]
        [SerializeField, Range(10f, 180f)] private float _waitSpotSpreadDegrees = 100f;
        [Tooltip("대기 자리를 고를 때 비교하는 후보 수. 많을수록 다른 대기자와 더 벌어진 자리를 찾는다")]
        [SerializeField, Range(1, 30)] private int _waitSpotCandidates = 10;
        [Tooltip("후보를 고를 때 옮기는 각도 1°당 빼는 점수 (다른 대기자와 벌어진 각도° 단위). 클수록 제자리 근처를, 작을수록 멀리 벌어진 자리를 고른다")]
        [SerializeField, Min(0f)] private float _waitSpotMovePenalty = 0.25f;
        [Tooltip("서 있는 대기자가 새 대기 자리로 옮기기까지 걸리는 시간 (최소, 최대 초). 가끔 자리를 옮겨 살아 있는 느낌을 준다 (가안)")]
        [SerializeField] private Vector2 _waitSpotRepickSeconds = new Vector2(1.5f, 3f);

        [Header("슬롯 접근 (가안, 11/25 코드 상수에서 이전)")]
        [Tooltip("공격 거리 안이고 슬롯 자리에서 이 거리(m) 안이면 때린다. 대상이 걸으면 슬롯도 움직여 0.25m 안에 들기 어렵기 때문 (가안)")]
        [SerializeField, Min(0f)] private float _slotAttackDistance = 0.8f;
        [Tooltip("슬롯이 지금 자리에서 이 각도(°)보다 많이 돌아가 있으면 대상을 가로지르지 않고 둘레를 이 각도씩 돌아서 간다 (가안)")]
        [SerializeField, Range(10f, 90f)] private float _slotOrbitStepDegrees = 45f;
        [Tooltip("둘레를 돌 때 대상과 두는 최소 거리 = 슬롯 반지름 + 이 값(m) (가안)")]
        [SerializeField, Min(0f)] private float _slotOrbitMargin = 0.4f;
        [Tooltip("슬롯을 받은 거리부터 둘레를 돌며 다가올 때 한 걸음(돌리는 각도)마다 대상 쪽으로 좁히는 거리(m). 클수록 빨리 파고든다 (가안)")]
        [SerializeField, Min(0f)] private float _slotSpiralInStep = 1f;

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
        public float AttackWindupChaseSpeed => _attackWindupChaseSpeed;
        public float DashWindup => _dashWindup;
        public float DashTurnSpeed => _dashTurnSpeed;
        public float ChargeTurnSpeed => _chargeTurnSpeed;
        public float LeftHandedChance => _leftHandedChance;
        public float AttackLungeDistance => _attackLungeDistance;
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
        public float ChargeKnockbackDistance => _chargeKnockbackDistance;
        public float ChargeKnockbackSeconds => _chargeKnockbackSeconds;
        public float ChargeBounceDistance => _chargeBounceDistance;
        public float ChargeBounceSeconds => _chargeBounceSeconds;
        public Vector2 FlankAngleRange => _flankAngleRange;
        public Vector2 FlankDistanceRange => _flankDistanceRange;
        public float PounceMinRange => _pounceMinRange;
        public float PounceBackoffDistance => _pounceBackoffDistance;
        public float PounceBackoffSpeed => _pounceBackoffSpeed;
        public float PounceBackoffFrontAngle => _pounceBackoffFrontAngle;
        public float PounceAimLockSeconds => _pounceAimLockSeconds;
        public float PounceLeapSeconds => _pounceLeapSeconds;
        public float PounceCatchRadius => _pounceCatchRadius;
        public float PounceMissStumbleSeconds => _pounceMissStumbleSeconds;
        public float GrabReleaseKnockback => _grabReleaseKnockback;
        public float GrabReleaseStunSeconds => _grabReleaseStunSeconds;
        public float GrabRetreatDistance => _grabRetreatDistance;
        public float GrabTickSeconds => _grabTickSeconds;
        public float PounceForceSeconds => _pounceForceSeconds;
        public float GrabBreakDamageRatio => _grabBreakDamageRatio;
        public float RescuePushRadius => _rescuePushRadius;
        public float RescuePushDistance => _rescuePushDistance;
        public float RescuePushSeconds => _rescuePushSeconds;
        public float RescueKnockdownSeconds => _rescueKnockdownSeconds;
        public float ArmorStage2HpRatio => _armorStage2HpRatio;
        public float ArmorStage3HpRatio => _armorStage3HpRatio;
        public float ArmorBreakSeconds => _armorBreakSeconds;
        public float Stage2MoveMultiplier => _stage2MoveMultiplier;
        public float Stage2AttackSpeedMultiplier => _stage2AttackSpeedMultiplier;
        public float Stage3MoveMultiplier => _stage3MoveMultiplier;
        public float Stage3AttackSpeedMultiplier => _stage3AttackSpeedMultiplier;
        public int Stage3ChargeChain => _stage3ChargeChain;
        public float ChargeChainDelay => _chargeChainDelay;
        public float ChainChargeMinRange => _chainChargeMinRange;
        public float Stage3ChargeCooldownMultiplier => _stage3ChargeCooldownMultiplier;
        public float ComboGapSeconds => _comboGapSeconds;
        public float ComboSecondWindup => _comboSecondWindup;
        public Vector2Int SkirmishStrikeRange => _skirmishStrikeRange;
        public float SkirmishRadius => _skirmishRadius;
        public float SkirmishTimeout => _skirmishTimeout;
        public float BackstabAngle => _backstabAngle;
        public float BackstabMultiplier => _backstabMultiplier;
        public Vector2 RangedKeepDistance => _rangedKeepDistance;
        public float ProjectileSpeed => _projectileSpeed;
        public float BuffAttackSpeedBonus => _buffAttackSpeedBonus;
        public float BuffMoveSpeedBonus => _buffMoveSpeedBonus;
        public float BuffSeconds => _buffSeconds;
        public int BuffMinAllies => _buffMinAllies;
        public int BuffMaxTargets => _buffMaxTargets;
        public float RangedRepositionInterval => _rangedRepositionInterval;
        public float RangedArriveDistance => _rangedArriveDistance;
        public float RangedStuckSeconds => _rangedStuckSeconds;
        public float RangedStuckSpeed => _rangedStuckSpeed;
        public float StaggerResistanceBasic => _staggerResistanceBasic;
        public float StaggerResistanceSkill => _staggerResistanceSkill;
        public bool PullImmune => _pullImmune;
        public bool KnockbackImmune => _knockbackImmune;
        public bool KnockdownImmune => _knockdownImmune;
        public float AimTurnSpeed => _aimTurnSpeed;
        public float LongStaggerSeconds => _longStaggerSeconds;
        public float RetargetInterval => _retargetInterval;
        public float RetargetSwitchMargin => _retargetSwitchMargin;
        public float PreferIncapacitatedRange => _preferIncapacitatedRange;
        public float IncapacitatedDamageMultiplier => _incapacitatedDamageMultiplier;
        public float ChargeWallSlamDamage => _chargeWallSlamDamage;
        public float AimLeadRatio => _aimLeadRatio;
        public float FuseChaseSpeed => _fuseChaseSpeed;
        public bool UsesAttackSlot => _usesAttackSlot;
        public Vector2 SlotWaitRadiusRange => _slotWaitRadiusRange;
        public float SlotEngageMargin => _slotEngageMargin;
        public float SlotReleaseMargin => _slotReleaseMargin;
        public float SlotWaitLeaveMargin => _slotWaitLeaveMargin;
        public float SlotRetryInterval => _slotRetryInterval;
        public float SlotWaitSpeedMultiplier => _slotWaitSpeedMultiplier;
        public float SlotBlockedSeconds => _slotBlockedSeconds;
        public float SlotGiveUpSeconds => _slotGiveUpSeconds;
        public float ApproachSpreadAngle => _approachSpreadAngle;
        public Vector2 ApproachSpreadFadeRange => _approachSpreadFadeRange;
        public float ApproachLeadRatio => _approachLeadRatio;
        public float WaitSpotSpreadDegrees => _waitSpotSpreadDegrees;
        public int WaitSpotCandidates => _waitSpotCandidates;
        public float WaitSpotMovePenalty => _waitSpotMovePenalty;
        public Vector2 WaitSpotRepickSeconds => _waitSpotRepickSeconds;
        public float SlotAttackDistance => _slotAttackDistance;
        public float SlotOrbitStepDegrees => _slotOrbitStepDegrees;
        public float SlotOrbitMargin => _slotOrbitMargin;
        public float SlotSpiralInStep => _slotSpiralInStep;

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
