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
    private float _boostMultiplier = 1f;
    private float _boostUntil;

    /// <summary>켜져 있는 쿼터뷰 카메라 (씬에 하나). 대상을 바꾸는 쪽이 씬을 뒤지지 않고 이것을 쓴다.</summary>
    public static QuarterViewCamera Current { get; private set; }

    public void SetTarget(Transform target) => _target = target;

    private void OnEnable()
    {
        Current = this;
    }

    private void OnDisable()
    {
        if (Current == this)
            Current = null;
    }

    /// <summary>seconds 동안 따라가는 속도를 multiplier배로 올린다. 순간이동처럼 대상이 멀리 옮겨 갔을 때 화면이 뒤늦게 길게 미끄러지지 않고 빠르게 따라붙게 한다.</summary>
    public void Boost(float multiplier, float seconds)
    {
        _boostMultiplier = Mathf.Max(multiplier, 1f);
        _boostUntil = Time.time + Mathf.Max(seconds, 0f);
    }

    /// <summary>대상이 순간이동했을 때 초점을 대상 쪽으로 fraction(0~1)만큼 바로 옮긴다. 남은 거리만 부드럽게 따라가서 화면이 뒤늦게 미끄러지지 않는다.</summary>
    public void Snap(float fraction)
    {
        if (_target != null)
            _focus = Vector3.Lerp(_focus, _target.position, Mathf.Clamp01(fraction));
    }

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
        float sharpness = _followSharpness * (Time.time < _boostUntil ? _boostMultiplier : 1f);
        float blend = 1f - Mathf.Exp(-sharpness * Time.deltaTime);
        _focus = Vector3.Lerp(_focus, _target.position, blend);

        var rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        Vector3 position = _focus + Vector3.up * _targetHeight - rotation * Vector3.forward * _distance;
        transform.SetPositionAndRotation(position, rotation);
    }
}
