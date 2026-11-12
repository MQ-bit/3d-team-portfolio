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

        [Header("Blend (seconds)")]
        [SerializeField] private float _crossFadeSeconds = 0.1f;

        // Awake에서 한 번만 해시로 캐싱한다
        private int _stateLocomotion;
        private int _stateAttack;
        private int _stateHit;
        private int _stateDeath;
        private int _stateSpawn;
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
            _currentState = _stateLocomotion;

            // animationClips는 부를 때마다 배열을 새로 만든다. 한 번만 가져와 나눠 쓴다
            AnimationClip[] clips = _animator != null && _animator.runtimeAnimatorController != null
                ? _animator.runtimeAnimatorController.animationClips
                : null;
            _attackClipLength = FindClipLength(clips, _attackClipName, _fallbackAttackClipLength);
            _hitClipLength = FindClipLength(clips, _hitClipName, _fallbackHitClipLength);
            _spawnClipLength = FindClipLength(clips, _spawnClipName, _fallbackSpawnClipLength);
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

            if (Time.time < _lockedUntil || _currentState == _stateLocomotion)
            {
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
            _animator.Rebind();
            _animator.Update(0f);
            _animator.speed = 1f;
        }

        private void Play(int stateHash)
        {
            _currentState = stateHash;
            _animator.CrossFadeInFixedTime(stateHash, _crossFadeSeconds);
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