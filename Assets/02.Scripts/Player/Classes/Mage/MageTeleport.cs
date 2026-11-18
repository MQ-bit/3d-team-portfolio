using System.Collections;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 마법사 순간이동의 연출. 규칙(조건·쿨타임·충전·무적·이동)은 PlayerDodge(순간이동 방식)가 맡고, 이 컴포넌트는
    /// PlayerDodge.Teleported(출발, 도착)를 받아 보이는 것만 만든다: 출발 지점의 잔상, 출발에서 도착으로 이어지는 빛줄기,
    /// 도착할 때 몸이 가늘고 길게 나타났다 제 모양이 되는 것, 카메라가 빠르게 따라붙는 것. 그리고 공격 준비를 끊는다.
    /// </summary>
    [RequireComponent(typeof(PlayerDodge))]
    public class MageTeleport : MonoBehaviour, IInterruptible
    {
        // 이펙트와 경로를 그리는 높이
        private const float EffectHeight = 0.9f;

        // 도착할 때 몸이 가늘고 길게 나타났다가 제 모양이 되는 시작 비율 (가로, 세로, 가로)
        private static readonly Vector3 AppearStartScale = new Vector3(0.45f, 1.25f, 0.45f);

        // 이동 직후 카메라가 대상을 더 빨리 따라가는 배율과 시간
        private const float CameraBoost = 2.5f;
        private const float CameraBoostSeconds = 0.35f;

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
        private PlayerDodge _dodge;
        private MageAttack _attack;

        private void Awake()
        {
            _dodge = GetComponent<PlayerDodge>();
            _attack = GetComponent<MageAttack>();

            Animator modelAnimator = GetComponentInChildren<Animator>();
            if (modelAnimator != null)
            {
                _visual = modelAnimator.transform;
                _visualScale = _visual.localScale;
            }
        }

        private void OnEnable()
        {
            _dodge.Teleported += OnTeleported;
        }

        private void OnDisable()
        {
            _dodge.Teleported -= OnTeleported;
            RestoreVisualScale();
        }

        /// <summary>조종이 바뀔 때: 진행 중인 연출(도착 몸 늘어남, 빛줄기)을 끊고 몸 크기를 되돌린다.</summary>
        public void CancelActions()
        {
            StopAllCoroutines();
            RestoreVisualScale();
        }

        // 순간이동하면 준비 중이던 공격을 끊고 연출을 낸다
        private void OnTeleported(Vector3 from, Vector3 to)
        {
            if (_attack != null)
                _attack.CancelAttack();

            PlayBlink(from, to);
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
