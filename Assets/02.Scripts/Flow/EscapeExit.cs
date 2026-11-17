using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 탈출구 문 건너편 트리거 (JH28). 플레이어가 문을 지나 여기에 들어오면 부모 EscapeZone에 탈출을 요청한다.
    /// 문이 열리기 전에 들어와 서 있어도, 열리는 순간 탈출하도록 머무는 동안에도 요청한다.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class EscapeExit : MonoBehaviour
    {
        private EscapeZone _zone;

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void Awake()
        {
            _zone = GetComponentInParent<EscapeZone>();
            if (_zone == null)
            {
                Debug.LogError($"[EscapeExit] {name}: 부모에 EscapeZone이 없습니다.", this);
            }
        }

        private void OnTriggerEnter(Collider other) => Request(other);
        private void OnTriggerStay(Collider other) => Request(other);

        private void Request(Collider other)
        {
            if (_zone != null)
            {
                _zone.TryExit(other);
            }
        }
    }
}
