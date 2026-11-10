using UnityEngine;
using UnityEngine.Serialization;

public class CameraMove : MonoBehaviour
{
    [SerializeField] private Transform _playerTransform;
    [SerializeField] private Vector3 _offset = new Vector3(0, 2, -10);
    [SerializeField] private float _smoothSpeed = 5f;

    private void LateUpdate()
    {
        Move();
    }

    private void Move()
    {
        Vector3 targetPosition = _playerTransform.position + _offset;
        transform.position = Vector3.Lerp(
            transform.position,
            targetPosition,
            _smoothSpeed * Time.deltaTime
        );
    }
}