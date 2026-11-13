using UnityEngine;

/// <summary>
/// 흡혈 이펙트. 맞은 적 위치에서 핏방울을 터뜨린 뒤, 시간이 지날수록 강하게 시전자 가슴 쪽으로 끌어당긴다.
/// 파티클은 World 공간이어야 하고, 시전자에 닿은 입자는 바로 지운다. 다 끝나면 스스로 사라진다.
/// </summary>
[RequireComponent(typeof(ParticleSystem))]
public class BloodDrainVfx : MonoBehaviour
{
    [Tooltip("끌어당길 지점 높이(시전자 발밑 기준, m)")]
    [SerializeField] private float _targetHeight = 1f;
    [Tooltip("다 끌려왔을 때의 속도(m/초)")]
    [SerializeField] private float _pullSpeed = 14f;
    [Tooltip("이 거리 안에 들어오면 흡수된 것으로 보고 지운다(m)")]
    [SerializeField] private float _absorbDistance = 0.35f;
    [Tooltip("처음 흩어지는 시간 비율. 이 뒤부터 끌려가기 시작한다")]
    [Range(0f, 1f)]
    [SerializeField] private float _scatterRatio = 0.2f;

    private ParticleSystem _system;
    private ParticleSystem.Particle[] _particles;
    private Transform _target;

    private void Awake()
    {
        _system = GetComponent<ParticleSystem>();
        _particles = new ParticleSystem.Particle[_system.main.maxParticles];
    }

    /// <summary>끌려갈 대상을 정하고 재생한다.</summary>
    public void Play(Transform target)
    {
        _target = target;
        _system.Play(true);
    }

    private void LateUpdate()
    {
        if (_target == null)
        {
            if (!_system.IsAlive(true))
            {
                Destroy(gameObject);
            }

            return;
        }

        Vector3 goal = _target.position + Vector3.up * _targetHeight;
        int count = _system.GetParticles(_particles);
        for (int i = 0; i < count; i++)
        {
            ParticleSystem.Particle particle = _particles[i];
            float age = 1f - particle.remainingLifetime / particle.startLifetime;
            Vector3 toGoal = goal - particle.position;
            float distance = toGoal.magnitude;
            if (distance < _absorbDistance)
            {
                particle.remainingLifetime = 0f;
            }
            else if (age > _scatterRatio)
            {
                float pull = Mathf.InverseLerp(_scatterRatio, 1f, age);
                Vector3 desired = toGoal / distance * _pullSpeed;
                particle.velocity = Vector3.Lerp(particle.velocity, desired, Mathf.Clamp01(pull * pull + Time.deltaTime * 8f));
            }

            _particles[i] = particle;
        }

        _system.SetParticles(_particles, count);
        if (!_system.IsAlive(true))
        {
            Destroy(gameObject);
        }
    }
}
