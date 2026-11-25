using UnityEngine;

/// <summary>
/// 마법사 중력장 바닥 연출: 보랏빛 바닥 기운, 안쪽으로 조여드는 고리, 테두리에서 중심으로 빨려 드는 알갱이, 바닥을 타고 흐르는 전기 줄기, 튀는 불꽃, 깜빡이는 빛.
/// Begin(radius, seconds)로 크기와 지속 시간을 맞춰 켜고, 시간이 다 되면 스스로 사그라들어 사라진다. 판정은 MageGravityField가 따로 한다.
/// 이 오브젝트의 위쪽(Y)이 바닥 법선이다 (경사면에서는 기울여 놓는다).
/// </summary>
public sealed class MageGravityFieldVfx : MonoBehaviour
{
    [SerializeField] private ParticleSystem _floorGlow;
    [SerializeField] private ParticleSystem _rim;
    [SerializeField] private ParticleSystem _pullRings;
    [SerializeField] private ParticleSystem _inwardMotes;
    [SerializeField] private ParticleSystem _sparks;
    [SerializeField] private ElectricArcs _arcs;
    [SerializeField] private Light _light;
    [Tooltip("반경 대비 바닥 기운 지름 배율")]
    [SerializeField, Min(0f)] private float _glowScale = 2f;
    [Tooltip("반경 대비 테두리 고리 지름 배율 (고리 텍스처의 선이 가장자리보다 안쪽에 있으면 키운다)")]
    [SerializeField, Min(0f)] private float _rimScale = 2.2f;
    [Tooltip("반경 대비 조여드는 고리의 시작 지름 배율")]
    [SerializeField, Min(0f)] private float _pullRingScale = 2.2f;
    [SerializeField, Min(0f)] private float _lightIntensity = 3f;
    [SerializeField, Min(0.01f)] private float _fadeInSeconds = 0.2f;
    [SerializeField, Min(0.01f)] private float _fadeOutSeconds = 0.45f;

    private float _endTime;
    private float _intensity;
    private bool _ending;

    public static MageGravityFieldVfx Play(MageGravityFieldVfx prefab, Vector3 point, Vector3 normal, float radius, float seconds)
    {
        if (prefab == null) return null;
        if (normal.sqrMagnitude < 0.0001f) normal = Vector3.up;
        MageGravityFieldVfx vfx = Instantiate(prefab, point, Quaternion.FromToRotation(Vector3.up, normal));
        vfx.Begin(radius, seconds);
        return vfx;
    }

    private void Begin(float radius, float seconds)
    {
        _endTime = Time.time + seconds;
        SetLifetimeAndSize(_floorGlow, seconds, radius * _glowScale);
        SetLifetimeAndSize(_rim, seconds, radius * _rimScale);
        if (_pullRings != null)
        {
            ParticleSystem.MainModule main = _pullRings.main;
            main.startSize = radius * _pullRingScale;
        }

        if (_inwardMotes != null)
        {
            // 테두리에서 생겨 수명 동안 중심까지 빨려 든다
            ParticleSystem.ShapeModule shape = _inwardMotes.shape;
            shape.radius = radius;
            ParticleSystem.MainModule main = _inwardMotes.main;
            ParticleSystem.VelocityOverLifetimeModule velocity = _inwardMotes.velocityOverLifetime;
            velocity.radial = -radius / Mathf.Max(0.05f, main.startLifetime.constantMax);
        }

        if (_sparks != null)
        {
            ParticleSystem.ShapeModule shape = _sparks.shape;
            shape.radius = radius;
        }

        if (_arcs != null) _arcs.SetSize(radius, 0.35f);
        if (_light != null) _light.range = radius * 1.8f;
        foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>())
        {
            ParticleSystem.MainModule main = ps.main;
            if (main.loop) main.duration = Mathf.Max(0.1f, seconds);
        }

        ApplyIntensity();
        // 크기·수명을 다 맞춘 뒤에 켠다 (프리팹의 파티클은 Play On Awake를 끈다)
        foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>())
            ps.Play(false);
    }

    private static void SetLifetimeAndSize(ParticleSystem ps, float seconds, float size)
    {
        if (ps == null) return;
        ParticleSystem.MainModule main = ps.main;
        main.startLifetime = seconds;
        main.startSize = size;
    }

    private void Update()
    {
        if (!_ending && Time.time >= _endTime)
        {
            _ending = true;
            foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>())
                ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        float target = _ending ? 0f : 1f;
        _intensity = Mathf.MoveTowards(_intensity, target, Time.deltaTime / (_ending ? _fadeOutSeconds : _fadeInSeconds));
        ApplyIntensity();
        // 바닥 기운·테두리는 수명이 지속 시간과 같아 끝에 맞춰 스스로 사그라든다
        if (_ending && _intensity <= 0f && !AnyAlive()) Destroy(gameObject);
    }

    private bool AnyAlive()
    {
        foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>())
        {
            if (ps.IsAlive(false)) return true;
        }

        return false;
    }

    private void ApplyIntensity()
    {
        if (_arcs != null) _arcs.Intensity = _intensity;
        // 전기가 튀는 것처럼 빛이 불규칙하게 깜빡인다
        if (_light != null) _light.intensity = _lightIntensity * _intensity * Random.Range(0.45f, 1f);
    }
}
