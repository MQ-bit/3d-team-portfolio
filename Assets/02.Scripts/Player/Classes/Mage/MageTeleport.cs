using System.Collections;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary> 이동 성공 시에만 쿨타임과 도착 무적을 시작한다.</summary>
    [DefaultExecutionOrder(ControlOrder.MageTeleport)]
    [RequireComponent(typeof(PlayerMovement), typeof(PlayerAim), typeof(PlayerAnimator))]
    public class MageTeleport : MonoBehaviour, IDamageModifier, IInterruptible
    {
        // 이펙트와 경로를 그리는 높이
        private const float EffectHeight = 0.9f;

        // 도착할 때 몸이 가늘고 길게 나타났다가 제 모양이 되는 시작 비율 (가로, 세로, 가로)
        private static readonly Vector3 AppearStartScale = new Vector3(0.45f, 1.25f, 0.45f);

        // 이동 직후 카메라가 대상을 더 빨리 따라가는 배율과 시간
        private const float CameraBoost = 2.5f;
        private const float CameraBoostSeconds = 0.35f;

        [SerializeField] private ClassStatsData _classStats;

        [Header("연출 (규칙에는 영향이 없다. 비우면 그 연출만 빠진다)")]
        [Tooltip("출발·도착 지점에 한 번씩 내는 입자")]
        [SerializeField] private GameObject _blinkEffect;

        [Tooltip("출발 지점에서 도착 지점까지 이어지는 빛줄기 (TrailRenderer가 달린 프리팹)")]
        [SerializeField] private GameObject _trailPrefab;

        [Tooltip("출발 지점에 남는 잔상에 쓸 가산 발광 재질")]
        [SerializeField] private Material _ghostMaterial;

        [SerializeField] private Color _ghostColor = new Color(0.62f, 0.28f, 1f, 0.7f);

        [Tooltip("잔상이 사라지는 데 걸리는 시간(초)")]
        [SerializeField, Range(0.05f, 0.6f)] private float _ghostSeconds = 0.22f;

        [Tooltip("도착한 뒤 몸이 가늘고 길게 나타났다가 제 모양이 되는 시간(초). 0이면 바로 나타난다")]
        [SerializeField, Range(0f, 0.3f)] private float _appearSeconds = 0.12f;

        [Tooltip("순간이동 직후 카메라가 대상 쪽으로 바로 옮겨 가는 비율. 나머지는 빨라진 속도로 따라간다")]
        [SerializeField, Range(0f, 1f)] private float _cameraSnap = 0.35f;

        private Transform _visual;
        private Vector3 _visualScale = Vector3.one;
        private PlayerMovement _movement;
        private PlayerAim _aim;
        private PlayerAnimator _animator;
        private MageAttack _attack;
        private IHealth _health;
        private IStatusReceiver _status;
        private CharacterControl _control;
        private Health _modifierHost;
        private SkillData _dodge;
        private float _nextUse;
        private float _invulnerableUntil;
        private int _teleportFrame = -1;

        public bool IsTeleporting => _teleportFrame == Time.frameCount;

        private void Awake()
        {
            _movement = GetComponent<PlayerMovement>();
            _aim = GetComponent<PlayerAim>();
            _animator = GetComponent<PlayerAnimator>();
            _attack = GetComponent<MageAttack>();
            _health = GetComponent<IHealth>();
            _status = GetComponent<IStatusReceiver>();
            _control = GetComponent<CharacterControl>();
            // IHealth에는 수정자 등록 API가 없어 등록/해제에만 실제 호스트를 사용한다.
            _modifierHost = GetComponent<Health>();
            _dodge = _classStats.GetSkill(SkillSlot.Dodge);

            Animator modelAnimator = GetComponentInChildren<Animator>();
            if (modelAnimator != null)
            {
                _visual = modelAnimator.transform;
                _visualScale = _visual.localScale;
            }
        }

        private void OnEnable()
        {
            if (_modifierHost != null)
                _modifierHost.AddModifier(this);
        }

        private void OnDisable()
        {
            RestoreVisualScale();
            if (_modifierHost != null)
                _modifierHost.RemoveModifier(this);
            _invulnerableUntil = 0f;
            _teleportFrame = -1;
        }

        private void Update()
        {
            if (_control.Intent.DodgePressed)
                TryTeleport();
        }

        /// <summary>조종이 바뀔 때: 진행 중인 연출(도착 몸 늘어남, 빛줄기)을 끊고 몸 크기를 되돌린다.</summary>
        public void CancelActions()
        {
            StopAllCoroutines();
            RestoreVisualScale();
        }

        public bool TryTeleport()
        {
            // 스킬이 회피를 막는 동안(마법 준비 중)은 순간이동하지 않는다
            if (!isActiveAndEnabled || Time.time < _nextUse || _aim.IsStopped || _movement.IsLeaping ||
                PlayerSkill.BlocksDodge(gameObject) ||
                (_health != null && !_health.IsAlive) ||
                (_status != null && (_status.Has(StatusType.Grabbed) || _status.Has(StatusType.Knockdown))))
            {
                return false;
            }

            Vector3 direction = _movement.HasMoveInput ? _movement.MoveDirection : -_aim.AttackDirection;
            Vector3 from = transform.position;
            if (_movement.Teleport(direction, _dodge.Get("Distance", 1)) <= 0f)
                return false;

            PlayBlink(from, transform.position);
            _teleportFrame = Time.frameCount;
            _nextUse = Time.time + _dodge.Get(Stat.Cooldown, 1);
            _invulnerableUntil = Time.time + _dodge.Get("InvincibleEnd", 1);
            // 피해를 0으로 만드는 것은 위 수정자(Modify)가 하고, 시간 무적도 함께 건다: Rogue 덮치기처럼 피해 없이 붙잡기만 거는 공격은
            // 수정자를 거치지 않고 Health.IsInvulnerable을 직접 보기 때문이다
            if (_modifierHost != null)
                _modifierHost.SetInvulnerable(_dodge.Get("InvincibleEnd", 1));
            if (_attack != null)
                _attack.CancelAttack();
            _aim.CancelFacing();
            _animator.CancelSkill();
            _animator.CancelAttackAnimation();
            _animator.CancelHitReaction();   // 순간이동은 FullBody 모션이 없어서 피격 모션이 도착 뒤까지 이어지지 않게 끊는다
            return true;
        }

        public float Modify(in DamageInfo info, float amount)
        {
            return Time.time < _invulnerableUntil ? 0f : amount;
        }

        // 이동 자체는 즉시이므로 눈이 따라갈 수 있게 연출을 더한다: 출발 지점에 남는 잔상, 출발에서 도착으로 이어지는 빛줄기,
        // 도착할 때 몸이 가늘고 길게 나타났다 제 모양이 되는 것, 카메라가 빠르게 따라붙는 것.
        private void PlayBlink(Vector3 from, Vector3 to)
        {
            if (_blinkEffect != null)
            {
                Instantiate(_blinkEffect, from + Vector3.up * EffectHeight, Quaternion.identity);
                Instantiate(_blinkEffect, to + Vector3.up * EffectHeight, Quaternion.identity);
            }

            // 몸은 이미 도착한 자리에 있으므로 그 모습을 출발 자리로 옮겨 잔상으로 남긴다
            Afterimage.Spawn(transform, from - to, _ghostMaterial, _ghostColor, _ghostSeconds);

            StopAllCoroutines();
            RestoreVisualScale();
            if (_trailPrefab != null)
            {
                GameObject trail = Instantiate(_trailPrefab, from + Vector3.up * EffectHeight, Quaternion.identity);
                Destroy(trail, 1f);
                StartCoroutine(MoveTrail(trail, to + Vector3.up * EffectHeight));
            }

            if (_appearSeconds > 0f && _visual != null)
                StartCoroutine(AppearScale());

            QuarterViewCamera cameraRig = QuarterViewCamera.Current;
            if (cameraRig != null)
            {
                cameraRig.Snap(_cameraSnap);
                cameraRig.Boost(CameraBoost, CameraBoostSeconds);
            }
        }

        // 트레일은 프레임마다 위치를 기록하므로, 한 프레임 뒤에 도착 지점으로 옮기면 출발에서 도착까지 한 줄이 그려진다
        private static IEnumerator MoveTrail(GameObject trail, Vector3 end)
        {
            yield return null;
            if (trail != null)
                trail.transform.position = end;
        }

        private IEnumerator AppearScale()
        {
            for (float t = 0f; t < _appearSeconds; t += Time.deltaTime)
            {
                float k = 1f - Mathf.Pow(1f - t / _appearSeconds, 3f);   // 처음에 빠르게 커지고 끝에서 부드럽게 멈춘다
                _visual.localScale = Vector3.Scale(_visualScale, Vector3.Lerp(AppearStartScale, Vector3.one, k));
                yield return null;
            }

            RestoreVisualScale();
        }

        private void RestoreVisualScale()
        {
            if (_visual != null)
                _visual.localScale = _visualScale;
        }
    }
}
