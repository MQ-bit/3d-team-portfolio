using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 코드가 시키는 대로 애니메이션만 재생하는 View 컴포넌트.
    /// 상태 판단은 하지 않는다. 전이(Transition) 없이 CrossFadeInFixedTime으로만 전환한다.
    /// 애니메이션 이벤트와 코루틴은 쓰지 않는다.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class EnemyAnimator : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Animator _animator;

        [Header("Animator State / Parameter Names (컨트롤러와 일치해야 함)")]
        [Tooltip("Idle/Walk/Run 블렌드 트리 상태")]
        [SerializeField] private string _locomotionStateName = "Locomotion";
        [SerializeField] private string _attackStateName = "Attack";
        [SerializeField] private string _hitStateName = "Hit";
        [SerializeField] private string _deathStateName = "Death";
        [SerializeField] private string _spawnStateName = "Spawn";
        [Tooltip("돌진 달리기 상태 (Brute). 컨트롤러에 없으면 Locomotion을 대신 쓴다")]
        [SerializeField] private string _chargeStateName = "Charge";
        [Tooltip("돌진 경고 앞부분(조준) 포효 상태 (Brute). 컨트롤러에 없으면 웅크림으로 대신한다")]
        [SerializeField] private string _chargeRoarStateName = "ChargeRoar";
        [SerializeField] private string _fuseStateName = "Fuse";
        [SerializeField] private string _castStateName = "Cast";
        [Tooltip("돌진 경고 뒷부분(방향 고정) 웅크림 상태 (Brute). 컨트롤러에 없으면 서 있는다")]
        [SerializeField] private string _chargeWindupStateName = "ChargeWindup";
        [Tooltip("돌진 뒤 숨 고르기 상태 (Brute, 몸을 일으키며 복귀). 컨트롤러에 없으면 서 있는다")]
        [SerializeField] private string _chargeRecoverStateName = "ChargeRecover";
        [Tooltip("넘어짐 상태. 재생 위치를 아래 시간 파라미터로 코드가 정한다. 컨트롤러에 없으면 피격 모션을 쓴다")]
        [SerializeField] private string _knockStateName = "Knocked";
        [Tooltip("넘어짐 상태의 재생 위치(0~1)를 정하는 Float 파라미터 (상태의 Motion Time)")]
        [SerializeField] private string _knockTimeParamName = "KnockTime";
        [Tooltip("덮치기 도약 중 공중 자세 상태 (Rogue). 컨트롤러에 없으면 직전 자세 그대로 뛴다")]
        [SerializeField] private string _leapStateName = "Leap";
        [Tooltip("덮치기가 빗나가 착지하는 상태 (Rogue). 컨트롤러에 없으면 피격 모션을 쓴다")]
        [SerializeField] private string _landStateName = "Land";
        [Tooltip("붙잡은 대상을 찌르는 상태 (Rogue). 컨트롤러에 없으면 서 있는다")]
        [SerializeField] private string _grabStabStateName = "GrabStab";
        [Tooltip("덮치기 경고 동안 웅크리는 상태 (Rogue, Enemy_Pounce_Windup). 컨트롤러에 없으면 돌진 웅크림으로 대신한다")]
        [SerializeField] private string _pounceWindupStateName = "PounceWindup";
        [Tooltip("쓰러진 대상 위에 올라타 내려찍는 상태 (Rogue, Enemy_Pounce_Pin 반복). 컨트롤러에 없으면 곁에 서서 찌른다")]
        [SerializeField] private string _grabPinStateName = "GrabPin";
        [Tooltip("Locomotion 블렌드 트리를 구동하는 Float 파라미터")]
        [SerializeField] private string _speedParamName = "Speed";

        [Header("Attack Clip")]
        [Tooltip("공격 클립 이름. 컨트롤러에서 이 이름으로 길이를 찾는다.")]
        [SerializeField] private string _attackClipName = "Melee_1H_Attack_Stab";
        [Tooltip("클립을 못 찾았을 때 쓰는 공격 클립 길이(초)")]
        [SerializeField] private float _fallbackAttackClipLength = 1f;
        [Tooltip("공격 클립에서 무기가 대상에 닿는 지점(0~1). 판정 순간이 여기와 겹치도록 앞(예비)과 뒤(판정 후)의 재생 속도를 따로 맞춘다. Melee_1H_Attack_Stab은 0.3")]
        [SerializeField, Range(0.05f, 0.95f)] private float _attackImpactNormalized = 0.3f;

        [Header("Hit Clip")]
        [SerializeField] private string _hitClipName = "Hit_B";
        [SerializeField] private float _fallbackHitClipLength = 0.9f;
        [Tooltip("경직 모션 재생 속도. 경직(0.2~0.4초)이 끝나면 클립 중간이라도 이동 모션으로 섞어 돌아간다")]
        [SerializeField, Min(0.1f)] private float _hitPlaybackSpeed = 1.5f;

        [Header("Displace Pose (끌림·밀림 자세를 서 있는 자세 위에 코드로 만든다)")]
        [SerializeField] private DisplacePose _displacePose = new();
        [Tooltip("넘어짐 클립은 골반이 최대 1m 움직인다. 실제 이동과 겹치지 않게 이 본의 수평 위치를 제자리에 고정한다")]
        [SerializeField] private string _hipsBoneName = "hips";

        [Header("Knockdown (Skeletons_Awaken_Floor를 구간별로 재생)")]
        [Tooltip("넘어짐 클립. 일어나는 동작을 거꾸로 틀어 넘어지고, 그대로 틀어 일어난다")]
        [SerializeField] private string _knockClipName = "Skeletons_Awaken_Floor";
        [SerializeField] private float _fallbackKnockClipLength = 2.3f;
        [Tooltip("쓰러지기 시작 자세 (클립 비율). 0.5 = 일어나며 살짝 뜬 자세")]
        [SerializeField, Range(0f, 1f)] private float _knockStartPoint = 0.5f;
        [Tooltip("바닥에 닿는 자세 (클립 비율)")]
        [SerializeField, Range(0f, 1f)] private float _knockGroundPoint = 0.3f;
        [Tooltip("누워 있는 동안 천천히 여기까지 간다 (바닥에서 조금씩 움직이게)")]
        [SerializeField, Range(0f, 1f)] private float _knockRestPoint = 0.1f;
        [Tooltip("일어나기를 끝내는 자세 (클립 비율). 뒤의 느리게 펴는 구간은 잘라 내고 평소 동작으로 섞는다")]
        [SerializeField, Range(0f, 1f)] private float _knockRiseEndPoint = 0.62f;
        [Tooltip("쓰러지는 시간(초)")]
        [SerializeField, Min(0.05f)] private float _knockFallSeconds = 0.35f;
        [Tooltip("쓰러질 때 가속 정도. 1 = 일정, 2 = 처음 느리고 바닥 직전에 빠름(쿵)")]
        [SerializeField, Min(1f)] private float _knockFallEase = 2f;
        [Tooltip("일어나기 재생 속도 (클립 원래 속도 대비)")]
        [SerializeField, Min(0.1f)] private float _knockRisePlaybackSpeed = 1.5f;
        [Tooltip("이 클립은 바닥에 누운 동안 팔다리를 몸에서 떼어 놓는다(흩어졌다 모이는 해골 연출, 11/13 사용자 선택). 켜면 아래 본들의 위치를 몸에 붙여 둔다")]
        [SerializeField] private bool _knockKeepLimbsAttached;
        [SerializeField] private string[] _knockLimbBoneNames = { "upperarm.l", "upperarm.r", "upperleg.l", "upperleg.r", "handslot.l", "handslot.r" };

        [Header("Spawn Clip (SpawnState 시간에 맞춰 재생 속도를 조절한다)")]
        [SerializeField] private string _spawnClipName = "Skeletons_Spawn_Ground";
        [SerializeField] private float _fallbackSpawnClipLength = 3.6f;

        [Header("Death Clip (비워 두면 재생 속도를 맞추지 않는다)")]
        [Tooltip("사망 클립 이름. 적으면 DeadState 시간(Behaviour의 Death Seconds)에 맞춰 재생 속도를 조절한다.")]
        [SerializeField] private string _deathClipName = "";
        [SerializeField] private float _fallbackDeathClipLength = 1f;

        [Header("Charge (Brute 돌진)")]
        [Tooltip("돌진 달리기 기본 재생 속도. ChargeState가 속도 곡선에 맞춰 배율을 곱한다(출발 빠르게 → 끝 느리게)")]
        [SerializeField, Min(0.1f)] private float _chargePlaybackSpeed = 2f;
        [Tooltip("포효 클립 이름. 조준 시간에 맞춰 한 번 재생한다")]
        [SerializeField] private string _chargeRoarClipName = "Skeletons_Taunt";
        [SerializeField] private float _fallbackChargeRoarClipLength = 1.03f;
        [Header("Locomotion 발 속도 맞추기")]
        [Tooltip("켜면 이동 속도가 블렌드 트리 최고 속도보다 빠를 때 그만큼 달리기를 빠르게 재생한다(발 미끄러짐 방지). 폭탄병 달리기용")]
        [SerializeField] private bool _matchFootSpeed;
        [Tooltip("Locomotion 블렌드 트리의 가장 빠른 클립 속도 (Running_A = 3.5)")]
        [SerializeField, Min(0.1f)] private float _locomotionTopSpeed = 3.5f;
        [Tooltip("발 속도 맞추기의 최대 재생 배속")]
        [SerializeField, Min(1f)] private float _maxLocomotionPlayback = 2.2f;

        [Header("Fuse (폭탄병 심지)")]
        [Tooltip("심지 타는 동안 재생할 클립 이름. 심지 시간에 맞춰 한 번 재생한다")]
        [SerializeField] private string _fuseClipName = "Skeletons_Taunt";
        [SerializeField] private float _fallbackFuseClipLength = 1.03f;
        [Tooltip("웅크림 클립 이름. 방향 고정 시간에 맞춰 한 번 재생한다")]
        [SerializeField] private string _chargeWindupClipName = "Crouching";
        [SerializeField] private float _fallbackChargeWindupClipLength = 1.07f;
        [Tooltip("숨 고르기 클립 이름. 숨 고르기 시간에 맞춰 한 번 재생한다")]
        [SerializeField] private string _chargeRecoverClipName = "Enemy_Headbutt_Hit";
        [SerializeField] private float _fallbackChargeRecoverClipLength = 0.6f;

        [Header("Attack2 (Brute 2단계 2연타의 두 번째 휘두르기)")]
        [Tooltip("두 번째 휘두르기 상태. 컨트롤러에 없으면 첫 공격 모션을 다시 쓴다")]
        [SerializeField] private string _attack2StateName = "Attack2";
        [SerializeField] private string _attack2ClipName = "Melee_2H_Attack_Slice";
        [SerializeField] private float _fallbackAttack2ClipLength = 1.1f;
        [Tooltip("두 번째 휘두르기 클립에서 도끼가 정면을 지나는 지점(0~1). Melee_2H_Attack_Slice는 0.38")]
        [SerializeField, Range(0.05f, 0.95f)] private float _attack2ImpactNormalized = 0.38f;

        [Header("Cast (마법사 버프 시전)")]
        [Tooltip("버프 시전 클립 이름 (지팡이를 머리 위로 들었다 내림)")]
        [SerializeField] private string _castClipName = "Ranged_Magic_Raise";
        [SerializeField] private float _fallbackCastClipLength = 2.1f;
        [Tooltip("시전 클립에서 마법이 나가는 지점(0~1). 지팡이를 내리기 시작하는 곳. 시전 시간이 여기에 닿도록 재생 속도를 맞춘다")]
        [SerializeField, Range(0.05f, 0.95f)] private float _castReleaseNormalized = 0.67f;

        [Header("Pounce / Grab (Rogue 덮치기·붙잡기)")]
        [Tooltip("붙잡고 찌르는 클립 이름. 피해 간격에 맞춰 한 번씩 재생한다")]
        [SerializeField] private string _grabStabClipName = "Melee_Dualwield_Attack_Stab";
        [SerializeField] private float _fallbackGrabStabClipLength = 1.6f;
        [Tooltip("찌르기 클립에서 무기가 대상에 닿는 지점(0~1). 피해가 들어가는 순간이 여기와 겹치도록 그만큼 먼저 재생을 시작한다")]
        [SerializeField, Range(0.05f, 0.95f)] private float _grabStabImpactNormalized = 0.3f;

        [Header("Blend (seconds)")]
        [SerializeField] private float _crossFadeSeconds = 0.1f;

        // Awake에서 한 번만 해시로 캐싱한다
        private int _stateLocomotion;
        private int _stateAttack;
        private int _stateHit;
        private int _stateDeath;
        private int _stateSpawn;
        private int _stateCharge;
        private bool _hasChargeState;
        private int _stateChargeWindup;
        private bool _hasChargeWindupState;
        private float _chargeWindupClipLength;
        private int _stateChargeRoar;
        private int _stateFuse;
        private bool _hasFuseState;
        private float _fuseClipLength;
        private int _stateCast;
        private bool _hasCastState;
        private float _castClipLength;
        private bool _hasChargeRoarState;
        private float _chargeRoarClipLength;
        private int _stateChargeRecover;
        private bool _hasChargeRecoverState;
        private float _chargeRecoverClipLength;
        private int _stateAttack2;
        private bool _hasAttack2State;
        private float _attack2ClipLength;
        private float _attack2FollowSeconds;

        // 끌림·밀림·넘어짐 모션이 끝나는 시각. 그 전에는 피격 모션이 덮어쓰지 않는다
        private float _displacedUntil;

        private int _stateKnock;
        private int _paramKnockTime;
        private bool _hasKnockState;
        private float _knockClipLength;
        // 넘어짐 진행: 코드가 매 프레임 재생 위치를 정한다
        private bool _knockActive;
        private float _knockElapsed;
        private float _knockLieSeconds;
        private float _knockRiseSeconds;
        // 팔다리를 몸에 붙여 둘 본과 기본 위치(부모 기준)
        private Transform[] _knockLimbs;
        private Vector3[] _knockLimbRest;

        private int _stateLeap;
        private int _stateLand;
        private int _stateGrabStab;
        private bool _hasLeapState;
        private bool _hasLandState;
        private bool _hasGrabStabState;
        private float _grabStabClipLength;

        // 덮치기 웅크림·올라타 내려찍기 (재욱님 Enemy_Pounce 클립, 11/16)
        private int _statePounceWindup;
        private int _stateGrabPin;
        private bool _hasPounceWindup;
        private bool _hasGrabPin;
        // 올라타 내려찍는 중인지 (클립이 스스로 반복하며 내려찍으므로 피해 간격마다 다시 틀지 않는다)
        private bool _isPinning;

        // 돌진 달리기 중인지 (SetChargePace가 다리 속도를 바꿔도 되는지)
        private bool _isCharging;

        // 끌림·밀림 중 골반 수평 위치를 고정할 본과, 모델 기준 기본 위치
        private Transform _hips;
        private Vector3 _hipsRest;
        private int _paramSpeed;

        private float _attackClipLength;
        private float _hitClipLength;
        private float _spawnClipLength;
        private float _deathClipLength;
        private float _attackFollowSeconds;
        private float _lockedUntil;
        private bool _isDead;
        private int _currentState;

        // 상체 공격 레이어 (11/26 송재현): 공격하며 걸어 붙을 때 다리는 달리고 상체만 휘두른다 (발이 미끄러져 보이지 않게).
        // 컨트롤러에 "UpperBody" 레이어(상체 마스크, Empty·Attack·Attack2)가 있을 때만 쓴다. 공격은 늘 두 레이어에 같이 틀고,
        // 서 있으면 아래 레이어도 공격(=전신 공격과 같음), 움직이면 아래 레이어만 달리기로 바꾼다.
        private const string UpperLayerName = "UpperBody";
        private const float AttackMoveThreshold = 0.2f;   // 판정 여유값: 이보다 빠르면(m/s) 다리를 걷게·달리게 한다
        private static readonly int UpperEmptyHash = Animator.StringToHash("Empty");
        private int _upperLayer = -1;
        private int _upperAttack;
        private bool _legsRunning;

        private void Awake()
        {
            if (_animator == null)
            {
                _animator = GetComponent<Animator>();
            }

            _upperLayer = _animator != null ? _animator.GetLayerIndex(UpperLayerName) : -1;

            _stateLocomotion = Animator.StringToHash(_locomotionStateName);
            _stateAttack = Animator.StringToHash(_attackStateName);
            _stateHit = Animator.StringToHash(_hitStateName);
            _stateDeath = Animator.StringToHash(_deathStateName);
            _stateSpawn = Animator.StringToHash(_spawnStateName);
            _paramSpeed = Animator.StringToHash(_speedParamName);
            _stateCharge = Animator.StringToHash(_chargeStateName);
            _hasChargeState = _animator != null && _animator.HasState(0, _stateCharge);
            _stateChargeWindup = Animator.StringToHash(_chargeWindupStateName);
            _hasChargeWindupState = _animator != null && _animator.HasState(0, _stateChargeWindup);
            _stateChargeRoar = Animator.StringToHash(_chargeRoarStateName);
            _hasChargeRoarState = _animator != null && _animator.HasState(0, _stateChargeRoar);
            _stateFuse = Animator.StringToHash(_fuseStateName);
            _hasFuseState = _animator != null && _animator.HasState(0, _stateFuse);
            _stateCast = Animator.StringToHash(_castStateName);
            _hasCastState = _animator != null && _animator.HasState(0, _stateCast);
            _stateChargeRecover = Animator.StringToHash(_chargeRecoverStateName);
            _hasChargeRecoverState = _animator != null && _animator.HasState(0, _stateChargeRecover);
            _stateAttack2 = Animator.StringToHash(_attack2StateName);
            _hasAttack2State = _animator != null && _animator.HasState(0, _stateAttack2);
            _stateKnock = Animator.StringToHash(_knockStateName);
            _paramKnockTime = Animator.StringToHash(_knockTimeParamName);
            _hasKnockState = _animator != null && _animator.HasState(0, _stateKnock);
            _stateLeap = Animator.StringToHash(_leapStateName);
            _stateLand = Animator.StringToHash(_landStateName);
            _stateGrabStab = Animator.StringToHash(_grabStabStateName);
            _hasLeapState = _animator != null && _animator.HasState(0, _stateLeap);
            _hasLandState = _animator != null && _animator.HasState(0, _stateLand);
            _hasGrabStabState = _animator != null && _animator.HasState(0, _stateGrabStab);
            _statePounceWindup = Animator.StringToHash(_pounceWindupStateName);
            _stateGrabPin = Animator.StringToHash(_grabPinStateName);
            _hasPounceWindup = _animator != null && _animator.HasState(0, _statePounceWindup);
            _hasGrabPin = _animator != null && _animator.HasState(0, _stateGrabPin);
            FindKnockLimbs();
            _displacePose ??= new DisplacePose();
            _displacePose.Init(transform, FindChild);
            _hips = FindChild(_hipsBoneName);
            if (_hips != null)
            {
                _hipsRest = transform.InverseTransformPoint(_hips.position);
            }
            _currentState = _stateLocomotion;

            // animationClips는 부를 때마다 배열을 새로 만든다. 한 번만 가져와 나눠 쓴다
            AnimationClip[] clips = _animator != null && _animator.runtimeAnimatorController != null
                ? _animator.runtimeAnimatorController.animationClips
                : null;
            _attackClipLength = FindClipLength(clips, _attackClipName, _fallbackAttackClipLength);
            _hitClipLength = FindClipLength(clips, _hitClipName, _fallbackHitClipLength);
            _spawnClipLength = FindClipLength(clips, _spawnClipName, _fallbackSpawnClipLength);
            // 컨트롤러에 상태가 없으면 클립도 찾지 않는다 (없는 클립 경고 로그 방지)
            _chargeWindupClipLength = _hasChargeWindupState
                ? FindClipLength(clips, _chargeWindupClipName, _fallbackChargeWindupClipLength)
                : 0f;
            _chargeRoarClipLength = _hasChargeRoarState
                ? FindClipLength(clips, _chargeRoarClipName, _fallbackChargeRoarClipLength)
                : 0f;
            _fuseClipLength = _hasFuseState
                ? FindClipLength(clips, _fuseClipName, _fallbackFuseClipLength)
                : 0f;
            _castClipLength = _hasCastState
                ? FindClipLength(clips, _castClipName, _fallbackCastClipLength)
                : 0f;
            _chargeRecoverClipLength = _hasChargeRecoverState
                ? FindClipLength(clips, _chargeRecoverClipName, _fallbackChargeRecoverClipLength)
                : 0f;
            _attack2ClipLength = _hasAttack2State
                ? FindClipLength(clips, _attack2ClipName, _fallbackAttack2ClipLength)
                : 0f;
            _knockClipLength = _hasKnockState
                ? FindClipLength(clips, _knockClipName, _fallbackKnockClipLength)
                : 0f;
            _grabStabClipLength = _hasGrabStabState
                ? FindClipLength(clips, _grabStabClipName, _fallbackGrabStabClipLength)
                : 0f;
            // 사망 클립은 이름을 적었을 때만 시간에 맞춘다 (비어 있으면 0 = 맞추지 않음)
            _deathClipLength = string.IsNullOrEmpty(_deathClipName)
                ? 0f
                : FindClipLength(clips, _deathClipName, _fallbackDeathClipLength);
        }

        /// <summary>
        /// 공격을 재생한다. 클립의 타격 지점까지를 windupSeconds에, 나머지를 followSeconds에 맞춘다.
        /// 판정 순간에 PlayAttackFollowThrough를 불러 뒤쪽 속도로 바꾼다.
        /// </summary>
        public void PlayAttack(float windupSeconds, float followSeconds)
        {
            if (_isDead)
            {
                return;
            }

            float windup = Mathf.Max(windupSeconds, 0.01f);
            _attackFollowSeconds = Mathf.Max(followSeconds, 0.01f);
            _animator.speed = _attackClipLength * _attackImpactNormalized / windup;
            Play(_stateAttack);
            _lockedUntil = Time.time + windup + _attackFollowSeconds;
        }

        /// <summary>시간 하나만 줄 때(테스터 등): 타격 지점 비율대로 나눠 재생한다.</summary>
        public void PlayAttack(float totalSeconds)
        {
            float seconds = Mathf.Max(totalSeconds, 0.01f);
            PlayAttack(seconds * _attackImpactNormalized, seconds * (1f - _attackImpactNormalized));
        }

        /// <summary>판정 순간 AttackState가 부른다. 클립의 남은 부분을 판정 뒤 시간(followSeconds)에 맞춘다.</summary>
        public void PlayAttackFollowThrough()
        {
            if (_isDead || _currentState != _stateAttack)
            {
                return;
            }

            _animator.speed = _attackClipLength * (1f - _attackImpactNormalized) / _attackFollowSeconds;
        }

        /// <summary>
        /// 피격 모션을 처음부터 재생한다. seconds(경직 시간) 동안 이동 모션 전환을 막고, 0 이하면 클립 길이만큼 막는다.
        /// </summary>
        public void PlayHit(float seconds = 0f)
        {
            // 끌려가거나 밀려나는 동안은 그 모션을 끝까지 보인다 (같은 스킬의 피해가 같은 프레임에 들어와도)
            if (_isDead || Time.time < _displacedUntil)
            {
                return;
            }

            _animator.speed = _hitPlaybackSpeed;
            // 경직 중 다시 맞으면 같은 상태라도 처음부터 다시 보여 준다
            _currentState = _stateHit;
            _animator.CrossFadeInFixedTime(_stateHit, _crossFadeSeconds * 0.5f, 0, 0f);
            SyncUpperLayer(_stateHit);
            _lockedUntil = Time.time + (seconds > 0f ? seconds : _hitClipLength / _hitPlaybackSpeed);
        }

        /// <summary>
        /// 돌진 경고 앞부분: 포효를 seconds(조준 시간)에 맞춰 한 번 재생한다. 상태가 없으면 웅크림으로 대신한다.
        /// </summary>
        /// <summary>폭탄병 심지: 심지가 타는 시간에 맞춰 한 번 재생한다. 상태가 없으면 서 있는다.</summary>
        public void PlayFuse(float seconds)
        {
            if (!PlayTimed(_hasFuseState, _stateFuse, _fuseClipLength, seconds))
                SetMoveSpeed(0f);
        }

        /// <summary>
        /// 마법사 버프 시전: 마법이 나가는 지점(_castReleaseNormalized)이 releaseSeconds에 오도록 재생한다.
        /// 돌려주는 값 = 클립이 끝나기까지 걸리는 전체 시간(시전 + 내리기). 상태가 없으면 서 있고 releaseSeconds를 돌려준다.
        /// </summary>
        public float PlayCast(float releaseSeconds)
        {
            float total = releaseSeconds / _castReleaseNormalized;
            if (!PlayTimed(_hasCastState, _stateCast, _castClipLength, total))
            {
                SetMoveSpeed(0f);
                return releaseSeconds;
            }

            return total;
        }

        public void PlayChargeRoar(float seconds)
        {
            if (!PlayTimed(_hasChargeRoarState, _stateChargeRoar, _chargeRoarClipLength, seconds))
                PlayChargeWindup(seconds);
        }

        /// <summary>
        /// 돌진 경고 뒷부분: 웅크림을 seconds(방향 고정 ~ 돌진 시작)에 맞춰 한 번 재생한다. 상태가 없으면 서 있는다.
        /// </summary>
        public void PlayChargeWindup(float seconds)
        {
            if (!PlayTimed(_hasChargeWindupState, _stateChargeWindup, _chargeWindupClipLength, seconds))
                SetMoveSpeed(0f);
        }

        /// <summary>
        /// 돌진 뒤 숨 고르기: 몸을 일으키는 복귀 동작을 seconds에 맞춰 한 번 재생한다. 상태가 없으면 서 있는다.
        /// </summary>
        public void PlayChargeRecover(float seconds)
        {
            if (!PlayTimed(_hasChargeRecoverState, _stateChargeRecover, _chargeRecoverClipLength, seconds))
                SetMoveSpeed(0f);
        }

        /// <summary>
        /// 2연타의 두 번째 휘두르기: 도끼가 정면을 지나는 지점까지를 windupSeconds에, 나머지를 followSeconds에 맞춘다.
        /// 판정 순간 PlayAttack2FollowThrough로 뒤쪽 속도로 바꾼다. 상태가 없으면 첫 공격 모션을 다시 쓴다.
        /// </summary>
        public void PlayAttack2(float windupSeconds, float followSeconds)
        {
            if (_isDead)
            {
                return;
            }

            if (!_hasAttack2State || _attack2ClipLength <= 0f)
            {
                PlayAttack(windupSeconds, followSeconds);
                return;
            }

            float windup = Mathf.Max(windupSeconds, 0.01f);
            _attack2FollowSeconds = Mathf.Max(followSeconds, 0.01f);
            _animator.SetFloat(_paramSpeed, 0f);
            _animator.speed = _attack2ClipLength * _attack2ImpactNormalized / windup;
            Play(_stateAttack2);
            _lockedUntil = Time.time + windup + _attack2FollowSeconds;
        }

        /// <summary>두 번째 휘두르기 판정 순간 부른다.</summary>
        public void PlayAttack2FollowThrough()
        {
            if (_isDead)
            {
                return;
            }

            if (_currentState == _stateAttack)
            {
                PlayAttackFollowThrough();
                return;
            }

            if (_currentState == _stateAttack2)
            {
                _animator.speed = _attack2ClipLength * (1f - _attack2ImpactNormalized) / _attack2FollowSeconds;
            }
        }

        /// <summary>
        /// 덮치기 경고: 웅크리고 팔을 뒤로 당긴 자세로 들어가 seconds 동안 그대로 버틴다 (클립 0.5초는 원래 속도, 끝 자세 유지).
        /// 컨트롤러에 상태가 없으면 돌진 웅크림을 seconds에 맞춰 튼다.
        /// </summary>
        public void PlayPounceWindup(float seconds)
        {
            if (_isDead)
            {
                return;
            }

            if (!_hasPounceWindup)
            {
                PlayChargeWindup(seconds);
                return;
            }

            _animator.SetFloat(_paramSpeed, 0f);
            _animator.speed = 1f;
            Play(_statePounceWindup);
            _lockedUntil = Time.time + Mathf.Max(0f, seconds);
        }

        /// <summary>
        /// 돌진 달리기를 재생한다 (ChargeState가 돌진을 시작할 때). 끝나면 SetMoveSpeed가 Locomotion으로 되돌린다.
        /// 컨트롤러에 Charge 상태가 없으면 Locomotion을 빠르게 튼다.
        /// </summary>
        public void PlayCharge(float moveSpeed)
        {
            if (_isDead)
            {
                return;
            }

            _lockedUntil = 0f;
            _animator.SetFloat(_paramSpeed, moveSpeed);
            _animator.speed = _chargePlaybackSpeed;
            Play(_hasChargeState ? _stateCharge : _stateLocomotion);
            _isCharging = true;
        }

        /// <summary>돌진 중 속도 배율(1 = 평균 속도)에 맞춰 다리 속도를 바꾼다. 돌진 달리기 중이 아니면 무시한다.</summary>
        public void SetChargePace(float paceMultiplier)
        {
            if (_isDead || !_isCharging)
            {
                return;
            }

            _animator.speed = _chargePlaybackSpeed * Mathf.Max(0.1f, paceMultiplier);
        }

        /// <summary>덮치기 도약: 공중 자세를 튼다. 착지 뒤 다른 재생(착지·찌르기·이동)이 덮어쓴다. 상태가 없으면 아무것도 안 한다.</summary>
        public void PlayLeap()
        {
            if (_isDead || !_hasLeapState)
            {
                return;
            }

            _lockedUntil = 0f;
            _animator.speed = 1f;
            Play(_stateLeap);
        }

        /// <summary>
        /// 덮치기가 빗나가 착지하는 모션을 원래 속도로 한 번 재생하고 seconds 동안 이동 모션 전환을 막는다.
        /// 상태가 없으면 false (호출한 쪽이 피격 모션 등으로 대신한다).
        /// </summary>
        public bool PlayLand(float seconds)
        {
            if (_isDead)
            {
                return true;
            }

            if (!_hasLandState)
            {
                return false;
            }

            _animator.speed = 1f;
            Play(_stateLand);
            _lockedUntil = Time.time + Mathf.Max(0f, seconds);
            return true;
        }

        /// <summary>
        /// 붙잡은 대상을 찌르는 모션을 처음부터 한 번 재생한다. 클립 한 번이 periodSeconds(피해 간격)에 끝나는 속도다.
        /// 피해가 들어가는 순간보다 GetGrabStabLead만큼 먼저 부르면 무기가 닿는 순간이 피해와 겹친다.
        /// </summary>
        public void PlayGrabStab(float periodSeconds)
        {
            if (_isDead || periodSeconds <= 0f)
            {
                return;
            }

            // 올라타 있으면 내려찍기 클립이 계속 반복 중이다
            if (_isPinning)
            {
                return;
            }

            if (!_hasGrabStabState || _grabStabClipLength <= 0f)
            {
                return;
            }

            _animator.speed = _grabStabClipLength / periodSeconds;
            // 같은 상태를 반복하므로 처음부터 다시 틀도록 재생 위치를 직접 준다
            _isCharging = false;
            _knockActive = false;
            _currentState = _stateGrabStab;
            _animator.CrossFadeInFixedTime(_stateGrabStab, _crossFadeSeconds * 0.5f, 0, 0f);
            SyncUpperLayer(_stateGrabStab);
            _lockedUntil = Time.time + periodSeconds;
        }

        /// <summary>
        /// 쓰러진 대상 위에 올라타 양팔로 번갈아 내려찍는 모션을 반복한다. StopGrabPin까지 유지한다.
        /// 컨트롤러에 상태가 없으면 false (호출한 쪽이 곁에 서서 찌르는 방식으로 대신한다).
        /// </summary>
        public bool PlayGrabPin()
        {
            if (_isDead || !_hasGrabPin)
            {
                return false;
            }

            _animator.SetFloat(_paramSpeed, 0f);
            _animator.speed = 1f;
            Play(_stateGrabPin);
            _isPinning = true;
            // 풀릴 때까지 이동 모션으로 돌아가지 않는다
            _lockedUntil = float.PositiveInfinity;
            return true;
        }

        /// <summary>
        /// 남은 재생 잠금(공격·피격 모션 등)을 풀어, 다음 SetMoveSpeed부터 바로 이동 모션으로 넘어가게 한다.
        /// 걷기 시작하는 상태가 직전 모션 위에서 미끄러지지 않게 부른다.
        /// </summary>
        public void ReleaseLock()
        {
            if (!_isDead)
            {
                _lockedUntil = 0f;
            }
        }

        /// <summary>올라타 내려찍기를 끝낸다. 다음 재생(튕김·이동)이 이어받는다.</summary>
        public void StopGrabPin()
        {
            if (!_isPinning)
            {
                return;
            }

            _isPinning = false;
            _animator.speed = 1f;
            if (!_isDead)
            {
                _lockedUntil = 0f;
            }
        }

        /// <summary>PlayGrabStab을 부른 뒤 무기가 닿기까지 걸리는 시간(초). 찌르기 상태가 없으면 0.</summary>
        public float GetGrabStabLead(float periodSeconds)
        {
            if (_isPinning)
            {
                return 0f;
            }

            return _hasGrabStabState ? Mathf.Max(0f, periodSeconds) * _grabStabImpactNormalized : 0f;
        }

        /// <summary>
        /// 끌림·밀림 자세(DisplacePose)를 서 있는 자세 위에 보이고, 끝날 때까지 다른 모션(이동·피격)이 덮어쓰지 않게 잠근다.
        /// forward = 몸 앞쪽으로 끌려감(빨려 듦), false = 뒤로 밀려남(날아감). 같은 쪽이 이어서 들어오면(블랙홀) 처음부터
        /// 다시 하지 않고 늘린다. 돌려주는 값 = 자세가 풀리기까지의 시간 (경직을 이만큼 유지해야 도중에 걷지 않는다).
        /// </summary>
        public float PlayDisplaced(bool forward, float seconds)
        {
            if (_isDead || seconds <= 0f)
            {
                return 0f;
            }

            // 밑바탕은 서 있는 자세 (이미 Locomotion이면 다시 틀지 않는다: 같은 상태로 크로스페이드하면 처음부터 다시 섞인다)
            _animator.speed = 1f;
            _animator.SetFloat(_paramSpeed, 0f);
            if (_currentState != _stateLocomotion)
            {
                Play(_stateLocomotion);
            }

            float total = _displacePose.Begin(forward, seconds);
            _lockedUntil = Time.time + total;
            _displacedUntil = _lockedUntil;
            return total;
        }

        /// <summary>
        /// 넘어짐: 쓰러지기(_knockFallSeconds) → 누워 있기(lieSeconds) → 일어나기(클립 구간 ÷ 재생 속도)를 한 상태에서
        /// 재생 위치를 직접 정해 보인다. 끝날 때까지 다른 모션(이동·피격)이 덮어쓰지 않는다.
        /// 돌려주는 값 = 전체 시간 (KnockdownState가 이만큼 머문다). 상태가 없으면 피격 모션으로 lieSeconds 동안.
        /// </summary>
        public float PlayKnockdown(float lieSeconds)
        {
            if (_isDead)
            {
                return 0f;
            }

            lieSeconds = Mathf.Max(0f, lieSeconds);
            if (!_hasKnockState || _knockClipLength <= 0f)
            {
                PlayHit(lieSeconds);
                return lieSeconds;
            }

            _knockLieSeconds = lieSeconds;
            _knockRiseSeconds = _knockClipLength * Mathf.Max(0f, _knockRiseEndPoint - _knockRestPoint) / _knockRisePlaybackSpeed;
            float total = _knockFallSeconds + _knockLieSeconds + _knockRiseSeconds;

            _animator.speed = 1f;
            _animator.SetFloat(_paramKnockTime, _knockStartPoint);
            Play(_stateKnock);
            _knockActive = true;
            _knockElapsed = 0f;
            _lockedUntil = Time.time + total;
            _displacedUntil = _lockedUntil;
            return total;
        }

        /// <summary>totalSeconds는 DeadState 시간. 사망 클립 이름을 적어 둔 경우에만 그 시간에 맞춰 재생한다.</summary>
        public void PlayDeath(float totalSeconds = 0f)
        {
            if (_isDead)
            {
                return;
            }

            _isDead = true;
            _animator.speed = _deathClipLength > 0f && totalSeconds > 0f ? _deathClipLength / totalSeconds : 1f;
            Play(_stateDeath);
        }

        /// <summary>등장 클립을 SpawnState 시간(totalSeconds)에 맞춰 재생한다.</summary>
        public void PlaySpawn(float totalSeconds)
        {
            float seconds = Mathf.Max(totalSeconds, 0.01f);
            _isDead = false;
            _animator.speed = _spawnClipLength / seconds;
            Play(_stateSpawn);
            _lockedUntil = Time.time + seconds;
        }

        /// <summary>
        /// Locomotion 블렌드 트리의 Speed 값을 갱신한다.
        /// 공격/피격/스폰 재생 중이거나 사망 후에는 무시하고, 잠금이 풀리면 Locomotion으로 복귀한다.
        /// </summary>
        public void SetMoveSpeed(float v)
        {
            if (_isDead)
            {
                return;
            }

            // 끌려가는 동안 걷는 다리가 섞이지 않게 서 있는 자세로 둔다
            if (_displacePose.IsActive)
            {
                v = 0f;
            }

            _animator.SetFloat(_paramSpeed, v);

            if (Time.time < _lockedUntil)
            {
                return;
            }

            // 돌진 뒤 Locomotion을 빠르게 틀던 경우(Charge 상태 없음)도 속도를 되돌린다
            float playback = _matchFootSpeed && v > _locomotionTopSpeed
                ? Mathf.Min(v / _locomotionTopSpeed, _maxLocomotionPlayback)
                : 1f;
            if (_currentState == _stateLocomotion)
            {
                _animator.speed = playback;
                return;
            }

            _animator.speed = playback;
            Play(_stateLocomotion);
        }

        /// <summary>풀에서 재사용하기 전에 호출한다.</summary>
        public void ResetForReuse()
        {
            _isDead = false;
            _lockedUntil = 0f;
            _displacedUntil = 0f;
            _knockActive = false;
            _displacePose.Stop();
            _currentState = _stateLocomotion;
            _isCharging = false;
            _isPinning = false;
            _upperAttack = 0;
            _legsRunning = false;
            _animator.Rebind();
            _animator.Update(0f);
            _animator.speed = 1f;
        }

        // 상태 하나를 seconds 동안 클립 한 번이 끝나도록 재생한다. 상태가 없거나 시간이 0이면 false
        private bool PlayTimed(bool hasState, int stateHash, float clipLength, float seconds)
        {
            if (_isDead)
            {
                return true;
            }

            if (!hasState || seconds <= 0f || clipLength <= 0f)
            {
                return false;
            }

            _lockedUntil = 0f;
            _animator.SetFloat(_paramSpeed, 0f);
            _animator.speed = clipLength / seconds;
            Play(stateHash);
            return true;
        }

        private void Play(int stateHash)
        {
            // 다른 동작으로 바뀌면 돌진·올라타기를 푼다 (PlayCharge·PlayGrabPin이 다시 켠다)
            _isCharging = false;
            _isPinning = false;
            // 넘어짐 도중 사망 등 다른 동작이 오면 재생 위치 조종을 멈춘다
            _knockActive = stateHash == _stateKnock;
            // 다른 동작(넘어짐·사망 등)이 오면 끌림·밀림 자세를 푼다
            if (stateHash != _stateLocomotion)
            {
                _displacePose.Stop();
            }

            _currentState = stateHash;
            _animator.CrossFadeInFixedTime(stateHash, _crossFadeSeconds, 0);
            SyncUpperLayer(stateHash);
        }

        // 공격이면 상체 레이어에도 같은 공격을 틀고, 다른 동작이면 상체 레이어를 비운다
        private void SyncUpperLayer(int stateHash)
        {
            _legsRunning = false;
            if (_upperLayer < 0)
            {
                return;
            }

            bool attack = stateHash == _stateAttack || (_hasAttack2State && stateHash == _stateAttack2);
            int upper = attack ? stateHash : 0;
            if (upper == _upperAttack && !attack)
            {
                return;
            }

            _upperAttack = upper;
            _animator.CrossFadeInFixedTime(attack ? stateHash : UpperEmptyHash, _crossFadeSeconds, _upperLayer);
        }

        /// <summary>
        /// 공격 중 몸이 움직이는 속도(m/s)를 매 프레임 알린다 (AttackState의 걸어 붙기). 빠르면 다리는 달리고 상체만 공격,
        /// 멈추면 다리도 공격 모션(같은 재생 위치)으로 돌아간다. 상체 레이어가 없는 컨트롤러면 아무것도 하지 않는다.
        /// </summary>
        public void SetAttackMoving(float speed)
        {
            if (_isDead || _upperLayer < 0 || _upperAttack == 0 || _currentState != _upperAttack)
            {
                return;
            }

            bool moving = speed > AttackMoveThreshold;
            if (moving)
            {
                _animator.SetFloat(_paramSpeed, speed);
            }

            if (moving == _legsRunning)
            {
                return;
            }

            _legsRunning = moving;
            if (moving)
            {
                _animator.CrossFadeInFixedTime(_stateLocomotion, _crossFadeSeconds, 0);
                return;
            }

            float time = _animator.GetCurrentAnimatorStateInfo(_upperLayer).normalizedTime;
            _animator.SetFloat(_paramSpeed, 0f);
            _animator.CrossFade(_upperAttack, 0.1f, 0, time);
        }

        private void Update()
        {
            // 애니메이터가 이번 프레임 자세를 계산하기 전에 넘어짐 재생 위치를 정한다
            if (_knockActive)
            {
                _knockElapsed += Time.deltaTime;
                _animator.SetFloat(_paramKnockTime, KnockPoint(_knockElapsed));
            }
        }

        // 경과 시간 → 클립 재생 위치 (0~1)
        private float KnockPoint(float elapsed)
        {
            if (elapsed < _knockFallSeconds)
            {
                // 거꾸로 틀되 처음엔 느리고 바닥 직전에 빠르게 (u^ease)
                float u = Mathf.Pow(elapsed / _knockFallSeconds, _knockFallEase);
                return Mathf.Lerp(_knockStartPoint, _knockGroundPoint, u);
            }

            elapsed -= _knockFallSeconds;
            if (elapsed < _knockLieSeconds)
            {
                // 누워서 천천히 자리 잡기 (처음 빠르고 점점 느리게)
                float v = elapsed / _knockLieSeconds;
                return Mathf.Lerp(_knockGroundPoint, _knockRestPoint, 1f - (1f - v) * (1f - v));
            }

            elapsed -= _knockLieSeconds;
            float w = _knockRiseSeconds > 0f ? Mathf.Clamp01(elapsed / _knockRiseSeconds) : 1f;
            return Mathf.Lerp(_knockRestPoint, _knockRiseEndPoint, w);
        }

        private void LateUpdate()
        {
            HoldHipsInPlace();
            HoldLimbsAttached();
            _displacePose.Tick();
        }

        // 넘어짐 모션(들어가고 나오는 섞임 포함) 동안 골반 수평 위치를 제자리에 둔다.
        // 실제 이동은 EnemyMotor가 하므로, 클립 속 이동까지 더해지면 몸이 두 번 움직이고 끝날 때 툭 돌아온다
        private void HoldHipsInPlace()
        {
            if (_hips == null || !_hasKnockState)
            {
                return;
            }

            AnimatorStateInfo current = _animator.GetCurrentAnimatorStateInfo(0);
            bool displaced = IsDisplacedState(current.shortNameHash);
            if (!displaced && _animator.IsInTransition(0))
            {
                displaced = IsDisplacedState(_animator.GetNextAnimatorStateInfo(0).shortNameHash);
            }

            if (!displaced)
            {
                return;
            }

            Vector3 local = transform.InverseTransformPoint(_hips.position);
            local.x = _hipsRest.x;
            local.z = _hipsRest.z;
            _hips.position = transform.TransformPoint(local);
        }

        // 넘어짐 동안 팔다리 위치를 기본 위치로 되돌린다 (회전은 클립 그대로)
        private void HoldLimbsAttached()
        {
            if (!_knockKeepLimbsAttached || _knockLimbs == null || !_hasKnockState)
            {
                return;
            }

            bool knocked = _animator.GetCurrentAnimatorStateInfo(0).shortNameHash == _stateKnock
                || (_animator.IsInTransition(0) && _animator.GetNextAnimatorStateInfo(0).shortNameHash == _stateKnock);
            if (!knocked)
            {
                return;
            }

            for (int i = 0; i < _knockLimbs.Length; i++)
            {
                _knockLimbs[i].localPosition = _knockLimbRest[i];
            }
        }

        private void FindKnockLimbs()
        {
            if (_knockLimbBoneNames == null)
            {
                return;
            }

            var found = new System.Collections.Generic.List<Transform>(_knockLimbBoneNames.Length);
            foreach (string boneName in _knockLimbBoneNames)
            {
                Transform bone = FindChild(boneName);
                if (bone != null)
                {
                    found.Add(bone);
                }
            }

            _knockLimbs = found.ToArray();
            _knockLimbRest = new Vector3[_knockLimbs.Length];
            for (int i = 0; i < _knockLimbs.Length; i++)
            {
                // Awake 시점 = 프리팹 기본 자세. 평소 클립은 이 본들의 위치를 바꾸지 않는다
                _knockLimbRest[i] = _knockLimbs[i].localPosition;
            }
        }

        private bool IsDisplacedState(int shortNameHash)
        {
            return shortNameHash == _stateKnock;
        }

        private Transform FindChild(string childName)
        {
            if (string.IsNullOrEmpty(childName))
            {
                return null;
            }

            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == childName)
                {
                    return t;
                }
            }

            return null;
        }

        private float FindClipLength(AnimationClip[] clips, string clipName, float fallback)
        {
            if (clips != null)
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i].name == clipName)
                    {
                        return clips[i].length;
                    }
                }
            }

            Debug.LogWarning($"[EnemyAnimator] 클립 '{clipName}'을 찾지 못해 기본 길이 {fallback}초를 사용합니다.", this);
            return fallback;
        }
    }
}