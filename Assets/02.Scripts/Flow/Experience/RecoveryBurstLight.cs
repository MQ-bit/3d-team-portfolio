using UnityEngine;

namespace BoneBreaker
{
    /// <summary>회복 연출(RecoveryBurst)의 점광원 세기를 정해진 시간 동안 0으로 줄인다.</summary>
    public sealed class RecoveryBurstLight : MonoBehaviour
    {
        private Light _light;
        private float _start;
        private float _seconds;
        private float _intensity;

        public void Begin(float intensity, float seconds)
        {
            _light = GetComponent<Light>();
            _intensity = intensity;
            _seconds = Mathf.Max(0.01f, seconds);
            _start = Time.time;
        }

        private void Update()
        {
            if (_light != null)
            {
                _light.intensity = _intensity * (1f - Mathf.Clamp01((Time.time - _start) / _seconds));
            }
        }
    }
}
