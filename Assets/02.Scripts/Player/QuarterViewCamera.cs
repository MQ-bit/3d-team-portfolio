using UnityEngine;

/// <summary>
/// 쿼터뷰 카메라. 각도와 거리는 고정하고 대상을 부드럽게 따라간다.
/// </summary>
public class QuarterViewCamera : MonoBehaviour
{
    [SerializeField] private Transform _target;
    [SerializeField] private float _pitch = 52f;
    [SerializeField] private float _yaw = 45f;
    [SerializeField] private float _distance = 20f;
    [SerializeField] private float _targetHeight = 1f;
    [SerializeField] private float _followSharpness = 10f;

    private Vector3 _focus;

    public void SetTarget(Transform target) => _target = target;

    private void Start()
    {
        if (_target != null)
            _focus = _target.position;
    }

    private void LateUpdate()
    {
        if (_target == null)
            return;

        // 프레임 속도와 상관없이 같은 속도로 따라가도록 지수 보간을 쓴다
        float blend = 1f - Mathf.Exp(-_followSharpness * Time.deltaTime);
        _focus = Vector3.Lerp(_focus, _target.position, blend);

        var rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        Vector3 position = _focus + Vector3.up * _targetHeight - rotation * Vector3.forward * _distance;
        transform.SetPositionAndRotation(position, rotation);
    }
}
