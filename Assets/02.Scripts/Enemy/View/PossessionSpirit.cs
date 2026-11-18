using System;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 마법사가 버프를 걸 때 지팡이 끝에서 버프 받는 적에게 날아가는 해골 혼령 (Docs/PossessionVFX.md 데모 타임라인).
    /// 위로 휘는 곡선으로 날아가 대상의 머리 높이에 닿으면 onArrive를 부르고 꺼진다. 대상이 도중에 죽거나 꺼지면 그냥 사라진다.
    /// 마법사가 몇 개를 만들어 두고 다시 쓴다(WizardBehaviour). 꼬리 입자는 World 공간이라 지나간 자리에 남는다. 시간·높이는 연출 값.
    /// </summary>
    public sealed class PossessionSpirit : MonoBehaviour
    {
        [Tooltip("비행 시간(초). 데모 0.75")]
        [SerializeField, Min(0.05f)] private float _flightSeconds = 0.75f;
        [Tooltip("곡선이 위로 휘는 높이(m)")]
        [SerializeField, Min(0f)] private float _arcHeight = 1.8f;
        [Tooltip("도착 지점 높이(m, 대상 발밑 기준). 머리 쯤")]
        [SerializeField, Min(0f)] private float _arriveHeight = 1.6f;
        [Tooltip("해골 머리 모양 (GhostFade 재질). 날아가는 방향을 본다")]
        [SerializeField] private Transform _skull;
        [Tooltip("꼬리 입자들 (World). 도착하면 내보내기를 멈추고 남은 입자는 수명대로 사라진다")]
        [SerializeField] private ParticleSystem[] _trails;

        private Transform _target;
        private Func<bool> _isTargetValid;
        private Action _onArrive;
        private Vector3 _from;
        private float _delay;
        private float _elapsed;
        private bool _flying;

        public bool IsBusy => gameObject.activeSelf;

        /// <summary>from에서 delay초 뒤 출발해 target으로 날아간다. 도착하면 onArrive (대상이 그때 유효할 때만).</summary>
        public void Launch(Vector3 from, Transform target, float delay, Func<bool> isTargetValid, Action onArrive)
        {
            _from = from;
            _target = target;
            _delay = Mathf.Max(0f, delay);
            _isTargetValid = isTargetValid;
            _onArrive = onArrive;
            _elapsed = 0f;
            _flying = false;
            transform.position = from;
            gameObject.SetActive(true);
            SetSkullVisible(false);
            foreach (ParticleSystem trail in _trails)
            {
                trail.Clear(true);
                trail.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        private void Update()
        {
            if (_target == null || !_target.gameObject.activeInHierarchy || (_isTargetValid != null && !_isTargetValid()))
            {
                Finish(false);
                return;
            }

            _elapsed += Time.deltaTime;
            if (!_flying)
            {
                if (_elapsed < _delay)
                    return;

                _elapsed -= _delay;
                _flying = true;
                SetSkullVisible(true);
                foreach (ParticleSystem trail in _trails)
                {
                    trail.Play(true);
                }
            }

            float t = Mathf.Clamp01(_elapsed / _flightSeconds);
            Vector3 to = _target.position + Vector3.up * _arriveHeight;
            // 2차 베지어: 가운데 조절점을 위로 올려 곡선을 만든다
            Vector3 control = (_from + to) * 0.5f + Vector3.up * _arcHeight;
            Vector3 position = Bezier(_from, control, to, t);
            Vector3 ahead = Bezier(_from, control, to, Mathf.Min(1f, t + 0.05f)) - position;
            transform.position = position;
            if (_skull != null && ahead.sqrMagnitude > 0.0001f)
                _skull.rotation = Quaternion.LookRotation(ahead);

            if (t >= 1f)
                Finish(true);
        }

        private void Finish(bool arrived)
        {
            if (arrived)
                _onArrive?.Invoke();
            _onArrive = null;
            _isTargetValid = null;
            _target = null;
            SetSkullVisible(false);
            foreach (ParticleSystem trail in _trails)
            {
                trail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            // 꼬리가 다 사라질 때까지 오브젝트는 켜 둔다
            enabled = false;
            Invoke(nameof(Deactivate), 0.8f);
        }

        private void Deactivate()
        {
            enabled = true;
            gameObject.SetActive(false);
        }

        private void SetSkullVisible(bool visible)
        {
            if (_skull != null)
                _skull.gameObject.SetActive(visible);
        }

        private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, float t)
        {
            float u = 1f - t;
            return u * u * a + 2f * u * t * b + t * t * c;
        }
    }
}
