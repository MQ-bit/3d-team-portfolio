using BoneBreaker;
using UnityEngine;

/// <summary>
/// 마법 중독에 걸린 적 몸에 붙는 보라 기운 연출 (IStatusVfx, 프리팹 루트에 둔다). 적의 자식으로 붙어 함께 움직인다.
/// 마법 중독 효과(StatusDef)의 유지 연출로 연결해 두면 대상의 StatusVfxPresenter가 켜고, 중독이 풀리면(시간 만료·폭발·사망) 방출을 멈추고 사그라든 뒤 지운다.
/// </summary>
public class MagicPoisonMark : MonoBehaviour, IStatusVfx
{
    [Tooltip("중독이 풀린 뒤 기운이 사그라들어 지워지기까지 (연출)")]
    [SerializeField] private float _fadeSeconds = 0.6f;

    [Tooltip("중첩이 가장 적을 때(세기 0)와 최대일 때(세기 1)의 크기 배율 (연출)")]
    [SerializeField] private Vector2 _scaleByIntensity = new Vector2(0.75f, 1.35f);
    [Tooltip("중첩이 가장 적을 때와 최대일 때의 파티클 방출량 배율 (연출)")]
    [SerializeField] private Vector2 _emissionByIntensity = new Vector2(0.6f, 2f);

    private bool _ending;
    private Vector3 _baseScale;
    private ParticleSystem[] _particles;
    private float[] _baseRates;

    public void Begin(in StatusVfxContext context)
    {
        if (context.Target == null)
        {
            Destroy(gameObject);
            return;
        }

        Vector3 center = context.Target.TryGetComponent(out IDamageable target)
            ? SkillTargeting.GetCenter(target)
            : context.Target.position;
        transform.SetPositionAndRotation(center, Quaternion.identity);
        transform.SetParent(context.Target, true);

        _baseScale = transform.localScale;
        _particles = GetComponentsInChildren<ParticleSystem>();
        _baseRates = new float[_particles.Length];
        for (int i = 0; i < _particles.Length; i++)
        {
            _baseRates[i] = _particles[i].emission.rateOverTimeMultiplier;
        }

        SetIntensity(context.Intensity);
    }

    // 세기 = 중첩 수 / 최대 중첩 (MagicPoison). 중첩이 쌓일수록 기운이 커지고 짙어진다
    public void SetIntensity(float intensity)
    {
        if (_particles == null || _ending)
        {
            return;
        }

        intensity = Mathf.Clamp01(intensity);
        transform.localScale = _baseScale * Mathf.Lerp(_scaleByIntensity.x, _scaleByIntensity.y, intensity);
        float emission = Mathf.Lerp(_emissionByIntensity.x, _emissionByIntensity.y, intensity);
        for (int i = 0; i < _particles.Length; i++)
        {
            if (_particles[i] != null)
            {
                ParticleSystem.EmissionModule module = _particles[i].emission;
                module.rateOverTimeMultiplier = _baseRates[i] * emission;
            }
        }
    }

    public void End(bool immediate)
    {
        if (immediate)
        {
            Destroy(gameObject);
            return;
        }

        if (_ending)
        {
            return;
        }

        _ending = true;
        foreach (ParticleSystem particles in GetComponentsInChildren<ParticleSystem>())
        {
            particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        Destroy(gameObject, _fadeSeconds);
    }
}
