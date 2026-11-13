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
        [Tooltip("상체 전용 레이어 (Avatar Mask로 spine 아래만). 돌진 중에만 무게를 1로 올린다. 없으면 상체 자세 없이 달린다")]
        [SerializeField] private string _upperBodyLayerName = "UpperBody";
        [Tooltip("상체 레이어에서 돌진 중 재생할 상태 (도끼를 앞으로 막아 든 자세)")]
        [SerializeField] private string _chargeGuardStateName = "ChargeGuard";
        [Tooltip("돌진 경고 앞부분(조준) 포효 상태 (Brute). 컨트롤러에 없으면 웅크림으로 대신한다")]
        [SerializeField] private string _chargeRoarStateName = "ChargeRoar";
        [Tooltip("돌진 경고 뒷부분(방향 고정) 웅크림 상태 (Brute). 컨트롤러에 없으면 서 있는다")]
        [SerializeField] private string _chargeWindupStateName = "ChargeWindup";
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
        [Tooltip("웅크림 클립 이름. 방향 고정 시간에 맞춰 한 번 재생한다")]
        [SerializeField] private string _chargeWindupClipName = "Crouching";
        [SerializeField] private float _fallbackChargeWindupClipLength = 1.07f;
        [Tooltip("돌진 중 상체를 앞으로 숙이는 각도(도). 아래 본들에 나눠서 애니메이션 위에 덧붙인다")]
        [SerializeField, Range(0f, 60f)] private float _chargeLeanDegrees = 25f;
        [Tooltip("숙일 본 이름 (모델 자식에서 찾는다). 없으면 숙이지 않는다")]
        [SerializeField] private string[] _leanBoneNames = { "spine", "chest" };
        [Tooltip("돌진 자세(상체 숙이기·막는 자세)로 들어가고 풀리는 데 걸리는 시간(초)")]
        [SerializeField, Min(0.01f)] private float _leanBlendSeconds = 0.08f;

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
        private bool _hasChargeRoarState;
        private float _chargeRoarClipLength;

        private int _upperBodyLayer = -1;
        private int _stateChargeGuard;
        private bool _hasChargeGuard;

        // 돌진 자세 0~1: 상체 숙이기 각도와 상체 레이어 무게를 함께 움직인다
        private float _chargePose;
        private float _chargePoseTarget;

        // 상체 숙이기: 본마다 애니메이터가 쓴 회전(기준)과 그 위에 덧붙인 결과를 기억한다
        private Transform[] _leanBones;
        private Quaternion[] _leanBase;
        private Quaternion[] _leanApplied;
        private int _paramSpeed;

        private float _attackClipLength;
        private float _hitClipLength;
        private float _spawnClipLength;
        private float _deathClipLength;
        private float _attackFollowSeconds;
        private float _lockedUntil;
        private bool _isDead;
        private int _currentState;

        private void Awake()
        {
            if (_animator == null)
            {
                _animator = GetComponent<Animator>();
            }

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
            _upperBodyLayer = _animator != null ? _animator.GetLayerIndex(_upperBodyLayerName) : -1;
            _stateChargeGuard = Animator.StringToHash(_chargeGuardStateName);
            _hasChargeGuard = _upperBodyLayer > 0 && _animator.HasState(_upperBodyLayer, _stateChargeGuard);
            FindLeanBones();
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
            if (_isDead)
            {
                return;
            }

            _animator.speed = _hitPlaybackSpeed;
            // 경직 중 다시 맞으면 같은 상태라도 처음부터 다시 보여 준다
            _currentState = _stateHit;
            _animator.CrossFadeInFixedTime(_stateHit, _crossFadeSeconds * 0.5f, 0, 0f);
            _lockedUntil = Time.time + (seconds > 0f ? seconds : _hitClipLength / _hitPlaybackSpeed);
        }

        /// <summary>
        /// 돌진 경고 앞부분: 포효를 seconds(조준 시간)에 맞춰 한 번 재생한다. 상태가 없으면 웅크림으로 대신한다.
        /// </summary>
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
        /// 돌진 달리기를 재생하고 상체를 숙인다 (ChargeState가 돌진을 시작할 때). 끝나면 SetMoveSpeed가 Locomotion으로 되돌린다.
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
            if (_hasChargeGuard)
            {
                _animator.CrossFadeInFixedTime(_stateChargeGuard, 0f, _upperBodyLayer, 0f);
            }

            _chargePoseTarget = 1f;
        }

        /// <summary>돌진 중 속도 배율(1 = 평균 속도)에 맞춰 다리 속도를 바꾼다. 돌진 달리기 중이 아니면 무시한다.</summary>
        public void SetChargePace(float paceMultiplier)
        {
            if (_isDead || _chargePoseTarget <= 0f)
            {
                return;
            }

            _animator.speed = _chargePlaybackSpeed * Mathf.Max(0.1f, paceMultiplier);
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

            _animator.SetFloat(_paramSpeed, v);

            if (Time.time < _lockedUntil)
            {
                return;
            }

            // 돌진 뒤 Locomotion을 빠르게 틀던 경우(Charge 상태 없음)도 속도를 되돌린다
            if (_currentState == _stateLocomotion)
            {
                _animator.speed = 1f;
                return;
            }

            _animator.speed = 1f;
            Play(_stateLocomotion);
        }

        /// <summary>풀에서 재사용하기 전에 호출한다.</summary>
        public void ResetForReuse()
        {
            _isDead = false;
            _lockedUntil = 0f;
            _currentState = _stateLocomotion;
            _chargePoseTarget = 0f;
            _chargePose = 0f;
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
            // 다른 동작으로 바뀌면 돌진 자세를 푼다 (PlayCharge가 다시 켠다)
            _chargePoseTarget = 0f;
            _currentState = stateHash;
            _animator.CrossFadeInFixedTime(stateHash, _crossFadeSeconds);
        }

        private void LateUpdate()
        {
            _chargePose = Mathf.MoveTowards(_chargePose, _chargePoseTarget, Time.deltaTime / _leanBlendSeconds);

            // 상체 레이어 무게 (다음 애니메이터 갱신부터 반영된다)
            if (_hasChargeGuard)
            {
                _animator.SetLayerWeight(_upperBodyLayer, _chargePose);
            }

            // 애니메이터가 이번 프레임 자세를 쓴 뒤에 상체 숙이기를 덧붙인다
            float lean = _chargePose * _chargeLeanDegrees;
            if (_leanBones == null || lean <= 0.01f)
            {
                return;
            }

            // 모델의 오른쪽 축으로 돌리면 앞으로 숙는다. 본 수로 나눠 허리부터 자연스럽게 굽힌다
            var bend = Quaternion.AngleAxis(lean / _leanBones.Length, transform.right);
            for (int i = 0; i < _leanBones.Length; i++)
            {
                Transform bone = _leanBones[i];
                // 화면 밖 컬링 등으로 애니메이터가 이번 프레임 본을 안 썼으면 지난번 기준에서 다시 계산한다(누적 방지)
                Quaternion animated = bone.localRotation == _leanApplied[i] ? _leanBase[i] : bone.localRotation;
                _leanBase[i] = animated;
                bone.localRotation = animated;
                bone.rotation = bend * bone.rotation;
                _leanApplied[i] = bone.localRotation;
            }
        }

        private void FindLeanBones()
        {
            if (_leanBoneNames == null || _leanBoneNames.Length == 0)
            {
                return;
            }

            var found = new System.Collections.Generic.List<Transform>(_leanBoneNames.Length);
            Transform[] all = GetComponentsInChildren<Transform>(true);
            foreach (string boneName in _leanBoneNames)
            {
                foreach (Transform t in all)
                {
                    if (t.name == boneName)
                    {
                        found.Add(t);
                        break;
                    }
                }
            }

            if (found.Count == 0)
            {
                return;
            }

            _leanBones = found.ToArray();
            _leanBase = new Quaternion[_leanBones.Length];
            _leanApplied = new Quaternion[_leanBones.Length];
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