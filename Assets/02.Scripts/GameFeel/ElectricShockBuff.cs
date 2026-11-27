using BoneBreaker;
using UnityEngine;

/// <summary>
/// 감전 표시: 대상 몸을 감싸는 지직거리는 전기 줄기와 튀는 불꽃 (IStatusVfx).
/// 중력장 둔화 효과(StatusDef)의 유지 연출로 연결해 두면, 둔화가 걸린 동안 StatusVfxPresenter가 켜고 풀리면 끈다.
/// 대상의 콜라이더 크기에 맞춰 줄기를 감는다.
/// </summary>
public sealed class ElectricShockBuff : MonoBehaviour, IStatusVfx
{
    [SerializeField] private ElectricArcs _arcs;
    [SerializeField] private ParticleSystem _sparks;
    [SerializeField, Min(0.01f)] private float _fadeInSeconds = 0.12f;
    [SerializeField, Min(0.01f)] private float _fadeOutSeconds = 0.2f;

    private float _intensity;
    private bool _released;

    public void Begin(in StatusVfxContext context)
    {
        if (context.Target == null)
        {
            Destroy(gameObject);
            return;
        }

        transform.SetParent(context.Target, false);
        FitTo(context.Target);
    }

    public void SetIntensity(float intensity)
    {
    }

    public void End(bool immediate)
    {
        if (immediate)
        {
            Destroy(gameObject);
            return;
        }

        if (_released) return;
        _released = true;
        if (_sparks != null) _sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    // 대상 콜라이더를 모두 합친 크기로 원기둥을 잡는다. 콜라이더가 없으면 사람 크기로 둔다
    private void FitTo(Transform host)
    {
        Collider[] colliders = host.GetComponentsInChildren<Collider>();
        bool found = false;
        var bounds = new Bounds(host.position, Vector3.zero);
        foreach (Collider c in colliders)
        {
            if (c.isTrigger || !c.enabled) continue;
            if (!found) bounds = c.bounds;
            else bounds.Encapsulate(c.bounds);
            found = true;
        }

        float radius = found ? Mathf.Max(bounds.extents.x, bounds.extents.z) * 1.1f : 0.45f;
        float height = found ? bounds.size.y : 1.7f;
        float bottom = found ? bounds.min.y : host.position.y;
        transform.position = new Vector3(bounds.center.x, bottom, bounds.center.z);
        transform.rotation = Quaternion.identity;
        // 부모 크기가 1이 아니어도 줄기·불꽃 크기를 월드 기준으로 맞춘다
        Vector3 lossy = host.lossyScale;
        transform.localScale = new Vector3(1f / Mathf.Max(0.0001f, lossy.x), 1f / Mathf.Max(0.0001f, lossy.y), 1f / Mathf.Max(0.0001f, lossy.z));
        if (_arcs != null) _arcs.SetSize(radius, height);
        if (_sparks != null)
        {
            ParticleSystem.ShapeModule shape = _sparks.shape;
            shape.radius = radius;
            shape.position = new Vector3(0f, height * 0.5f, 0f);
            // 구 모양 방출을 세로로 늘려 몸통 표면에서 튀게 한다
            shape.scale = new Vector3(1f, height * 0.5f / Mathf.Max(0.01f, radius), 1f);
        }
    }

    private void Update()
    {
        float target = _released ? 0f : 1f;
        float seconds = _released ? _fadeOutSeconds : _fadeInSeconds;
        _intensity = Mathf.MoveTowards(_intensity, target, Time.deltaTime / seconds);
        if (_arcs != null) _arcs.Intensity = _intensity;
        if (_released && _intensity <= 0f && (_sparks == null || !_sparks.IsAlive(true)))
            Destroy(gameObject);
    }
}
