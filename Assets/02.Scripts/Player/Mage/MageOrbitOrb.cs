
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>구슬이 캐릭터 둘레를 수평으로 돈다. 구슬마다 시작 각도(_phase)를 다르게 주면 간격을 두고 같이 돈다.</summary>
    public class MageOrbitOrb : MonoBehaviour
    {
        [SerializeField] private Transform _center;
        [SerializeField] private float _radius = 1f;
        [SerializeField] private float _height = 1.7f;
        [SerializeField] private float _degreesPerSecond = 90f;
        [SerializeField] private float _phase;
        [SerializeField] private float _bobHeight = 0.05f;
        [SerializeField] private float _bobSpeed = 2f;

        private void LateUpdate()
        {
            if (_center == null)
                return;

            float angle = (_phase + Time.time * _degreesPerSecond) * Mathf.Deg2Rad;
            var offset = new Vector3(Mathf.Cos(angle) * _radius, _height + Mathf.Sin(Time.time * _bobSpeed + _phase) * _bobHeight, Mathf.Sin(angle) * _radius);
            transform.position = _center.position + offset;
        }
    }
}
