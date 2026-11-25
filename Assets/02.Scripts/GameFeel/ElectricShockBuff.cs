using UnityEngine;

/// <summary>
/// 감전 표시: 대상 몸을 감싸는 지직거리는 전기 줄기와 튀는 불꽃. 거는 쪽(마법사 중력장)이 대상이 범위 안에 있는 동안 Keep()을 계속 부르고,
/// 나가면 Release()로 끈다. Keep()이 끊기면(거는 쪽이 갑자기 사라짐) 스스로 꺼진다.
/// 대상의 콜라이더 크기에 맞춰 줄기를 감는다.
/// </summary>
public sealed class ElectricShockBuff : MonoBehaviour
{
    // Keep()이 이만큼 끊기면 스스로 끈다 (연출 여유값)
    private const float OrphanSeconds = 0.6f;

    [SerializeField] private ElectricArcs _arcs;
    [SerializeField] private ParticleSystem _sparks;
    [SerializeField, Min(0.01f)] private float _fadeInSeconds = 0.12f;
    [SerializeField, Min(0.01f)] private float _fadeOutSeconds = 0.2f;

    private float _intensity;
    private float _lastKeep;
    private bool _released;

    public static ElectricShockBuff Attach(ElectricShockBuff prefab, Component target)
    {
        if (prefab == null || target == null) return null;
        Transform host = target.transform;
        ElectricShockBuff buff = Instantiate(prefab, host);
        buff.FitTo(host);
        buff._lastKeep = Time.time;
        return buff;
    }

    public void Keep() => _lastKeep = Time.time;

    public void Release()
    {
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
        if (!_released && Time.time - _lastKeep > OrphanSeconds) Release();
        float target = _released ? 0f : 1f;
        float seconds = _released ? _fadeOutSeconds : _fadeInSeconds;
        _intensity = Mathf.MoveTowards(_intensity, target, Time.deltaTime / seconds);
        if (_arcs != null) _arcs.Intensity = _intensity;
        if (_released && _intensity <= 0f && (_sparks == null || !_sparks.IsAlive(true)))
            Destroy(gameObject);
    }
}
