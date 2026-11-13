using UnityEngine;

/// <summary>
/// 횃불·화로 빛의 일렁임. 같은 오브젝트의 Light 세기와 범위를 노이즈로 흔들고, 빛 위치를 조금씩 흔들어 그림자가 떨리게 한다.
/// 불빛마다 시작 위치를 달리해 여러 횃불이 같은 박자로 깜빡이지 않게 한다.
/// </summary>
[RequireComponent(typeof(Light))]
public class LightFlicker : MonoBehaviour
{
    [Tooltip("세기가 흔들리는 비율 (0.25면 기준의 75~125%)")]
    [SerializeField, Range(0f, 1f)] private float _intensityAmount = 0.25f;
    [SerializeField, Range(0f, 0.5f)] private float _rangeAmount = 0.08f;
    [SerializeField] private float _speed = 7f;
    [Tooltip("빛 위치가 흔들리는 거리(m)")]
    [SerializeField] private float _wobble = 0.05f;

    private Light _light;
    private float _baseIntensity;
    private float _baseRange;
    private Vector3 _basePosition;
    private float _seed;

    private void Awake()
    {
        _light = GetComponent<Light>();
        _baseIntensity = _light.intensity;
        _baseRange = _light.range;
        _basePosition = transform.localPosition;
        _seed = Random.Range(0f, 100f);
    }

    private void Update()
    {
        float t = Time.time * _speed + _seed;
        // 느린 숨결 + 빠른 깜빡임을 섞는다
        float slow = Mathf.PerlinNoise(t * 0.3f, 0.5f) - 0.5f;
        float fast = Mathf.PerlinNoise(t, 3.7f) - 0.5f;
        float flicker = (slow * 0.6f + fast * 0.9f) * 2f;
        _light.intensity = _baseIntensity * (1f + flicker * _intensityAmount);
        _light.range = _baseRange * (1f + flicker * _rangeAmount);
        transform.localPosition = _basePosition + new Vector3(Mathf.PerlinNoise(t, 9.1f) - 0.5f, Mathf.PerlinNoise(t, 5.3f) - 0.5f,
                                                              Mathf.PerlinNoise(t, 1.9f) - 0.5f) * (_wobble * 2f);
    }
}
