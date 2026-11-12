using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 광전사 도약(구르기) 연출: 몸에서 튀는 불씨와 불꽃 트레일.
    /// 입자와 트레일은 프리팹에 자식으로 만들어 두고 이 컴포넌트가 켜고 끈다. 규칙(거리·무적·쿨타임)에는 관여하지 않는다.
    /// 가운데 가슴 높이의 메인 트레일(DodgeTrail)은 PlayerAnimator가 회피 중에 켜고 끄고, 여기서는 위아래의 보조 트레일만 같이 켠다.
    /// </summary>
    [RequireComponent(typeof(PlayerMovement))]
    public class BerserkerTrail : MonoBehaviour
    {
        [Header("입자 (비우면 그 연출만 빠진다)")]
        [Tooltip("구르는 동안 몸에서 튀는 붉은 불씨")]
        [SerializeField] private ParticleSystem _embers;

        [Header("트레일")]
        [Tooltip("구르는 동안 메인 트레일(가슴 높이) 위아래에 같이 켜는 보조 트레일. 폭과 시간은 각 TrailRenderer에서 정한다")]
        [SerializeField] private TrailRenderer[] _extraTrails;

        private PlayerMovement _movement;
        private bool _wasLeaping;

        private void Awake()
        {
            _movement = GetComponent<PlayerMovement>();
        }

        private void OnEnable()
        {
            _movement.LeapFinished += OnLeapFinished;
            SetTrails(false);
        }

        private void OnDisable()
        {
            _movement.LeapFinished -= OnLeapFinished;
            Stop(_embers);
            SetTrails(false);
            _wasLeaping = false;
        }

        private void LateUpdate()
        {
            bool leaping = _movement.IsLeaping;
            if (leaping && !_wasLeaping)
                OnLeapStarted();
            _wasLeaping = leaping;
        }

        private void OnLeapStarted()
        {
            Play(_embers);
            SetTrails(true);
        }

        private void OnLeapFinished()
        {
            Stop(_embers);
            SetTrails(false);
        }

        // 켜는 순간 이전 구르기의 궤적이 남아 있으면 지우고 시작한다 (도착 지점에서 출발 지점으로 선이 그려지지 않게)
        private void SetTrails(bool on)
        {
            if (_extraTrails == null)
                return;

            foreach (TrailRenderer trail in _extraTrails)
            {
                if (trail == null)
                    continue;
                if (on)
                    trail.Clear();
                trail.emitting = on;
            }
        }

        private static void Play(ParticleSystem system)
        {
            if (system != null)
                system.Play();
        }

        // 이미 나온 입자는 끝까지 보여 주고 새로 나오는 것만 멈춘다
        private static void Stop(ParticleSystem system)
        {
            if (system != null)
                system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }
    }
}
