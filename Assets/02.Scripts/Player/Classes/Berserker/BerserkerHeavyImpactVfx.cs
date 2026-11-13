using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// 한 장의 불규칙한 크랙이 타격점에서 전방으로 드러나고 그 위에 먼지가 피어난다.
public sealed class BerserkerHeavyImpactVfx : MonoBehaviour
{
    public const float SpreadDuration = 0.36f;
    private const float Lifetime = 1.6f;
    private Vector2[] _samples;
    private Mesh _lightMesh;
    private Color[] _lightColors;
    private float[] _lightBirths;
    private DecalProjector _crack;
    private DecalProjector _heat;
    private ParticleSystem _dust;
    private ParticleSystem _dustLayer;
    private Vector2 _size;
    private float _waveAngle;
    private float _started;
    private int _next;

    public static void Spawn(Vector3 origin, Quaternion facing, float distance, float angle,
        Material dust, Material crack, Material heat, Vector2[] samples, Vector4[] lightSegments, Material light)
    {
        if (dust == null || crack == null)
            return;
        var root = new GameObject("Berserker spreading ground crack");
        root.transform.SetPositionAndRotation(origin, facing);
        BerserkerHeavyImpactVfx effect = root.AddComponent<BerserkerHeavyImpactVfx>();
        effect._started = Time.time;
        effect._samples = samples;
        float length = Mathf.Max(1.5f, distance);
        float width = Mathf.Max(1.5f, distance * 1.7f * Mathf.Sin(angle * 0.5f * Mathf.Deg2Rad));
        effect._size = new Vector2(width, length);
        effect._waveAngle = angle;
        effect._dust = effect.CreateDust(dust);
        effect._dustLayer = effect.CreateDust(dust, groundLayer: true);
        if (light != null && lightSegments != null)
            effect.CreateCrackRibbons(light, lightSegments);
        var ground = new GameObject("Spreading crack surface");
        ground.transform.SetParent(root.transform, false);
        ground.transform.localPosition = Vector3.up * 0.04f;
        ground.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        effect._crack = ground.AddComponent<DecalProjector>();
        effect._crack.material = crack;
        effect._crack.pivot = new Vector3(0f, 0f, 0.3f);
        if (heat != null)
        {
            var glow = new GameObject("Brief warmth inside opening cracks");
            glow.transform.SetParent(root.transform, false);
            glow.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            effect._heat = glow.AddComponent<DecalProjector>();
            effect._heat.material = heat;
            effect._heat.pivot = new Vector3(0f, 0f, 0.3f);
            effect._heat.fadeFactor = 0f;
        }
        effect.ApplyCrack(0.04f, 1f);
        effect._next = 0;
        Destroy(root, Lifetime);
    }

    private ParticleSystem CreateDust(Material material, bool groundLayer = false)
    {
        var obj = new GameObject(groundLayer ? "Low drifting dust layer" : "Dust over opening cracks");
        obj.transform.SetParent(transform, false);
        obj.SetActive(false);
        ParticleSystem particles = obj.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = particles.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.5f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 160;
        main.startLifetime = groundLayer
            ? new ParticleSystem.MinMaxCurve(0.25f, 0.45f)
            : new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
        main.startSize = groundLayer
            ? new ParticleSystem.MinMaxCurve(0.7f, 1.15f)
            : new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        ParticleSystem.EmissionModule emission = particles.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = particles.shape;
        shape.enabled = false;
        ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = groundLayer ? ParticleSystemRenderMode.HorizontalBillboard : ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        ParticleSystem.ColorOverLifetimeModule fade = particles.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.5f, 0.1f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;
        ParticleSystem.SizeOverLifetimeModule size = particles.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.5f));
        obj.SetActive(true);
        particles.Play();
        return particles;
    }

    private void CreateCrackRibbons(Material material, Vector4[] segments)
    {
        var obj = new GameObject("Continuous light along crack lines");
        obj.transform.SetParent(transform, false);
        var vertices = new Vector3[segments.Length * 8];
        var uv = new Vector2[vertices.Length];
        int[] triangles = new int[segments.Length * 12];
        _lightColors = new Color[vertices.Length];
        _lightBirths = new float[segments.Length];
        for (int i = 0; i < segments.Length; i++)
        {
            Vector4 segment = segments[i];
            var a = new Vector2(segment.x, segment.y);
            var b = new Vector2(segment.z, segment.w);
            var from = new Vector3(a.x * _size.x, 0.085f, a.y * _size.y);
            var to = new Vector3(b.x * _size.x, 0.085f, b.y * _size.y);
            var side = Vector3.Cross(Vector3.up, (to - from).normalized);
            float reveal = Mathf.Clamp01(Mathf.Max(SampleReveal(a), SampleReveal(b)));
            _lightBirths[i] = InsideWave(a) && InsideWave(b)
                ? SpreadDuration * (1f - Mathf.Sqrt(1f - Mathf.Clamp01((reveal - 0.04f) / 0.96f)))
                : float.PositiveInfinity;
            for (int layer = 0; layer < 2; layer++)
            {
                // 평타와 같은 가산 재질. 넓고 얇은 주황 잔상 안에 금빛 중심을 넣는다.
                float halfWidth = layer == 0 ? 0.065f : 0.022f;
                Vector3 lift = Vector3.up * (layer * 0.003f);
                int v = i * 8 + layer * 4;
                vertices[v] = from - side * halfWidth + lift;
                vertices[v + 1] = from + side * halfWidth + lift;
                vertices[v + 2] = to - side * halfWidth + lift;
                vertices[v + 3] = to + side * halfWidth + lift;
                // 분절마다 텍스처를 다시 시작하지 않아 점선처럼 끊어지지 않게 한다.
                uv[v] = new Vector2(0.15f + a.y * 0.7f, 0f); uv[v + 1] = new Vector2(0.15f + a.y * 0.7f, 1f);
                uv[v + 2] = new Vector2(0.15f + b.y * 0.7f, 0f); uv[v + 3] = new Vector2(0.15f + b.y * 0.7f, 1f);
                int t = i * 12 + layer * 6;
                triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
                triangles[t + 3] = v + 2; triangles[t + 4] = v + 1; triangles[t + 5] = v + 3;
            }
        }
        _lightMesh = new Mesh { name = "Crack-following attack ribbons" };
        _lightMesh.MarkDynamic();
        _lightMesh.vertices = vertices;
        _lightMesh.uv = uv;
        _lightMesh.colors = _lightColors;
        _lightMesh.triangles = triangles;
        _lightMesh.RecalculateBounds();
        obj.AddComponent<MeshFilter>().sharedMesh = _lightMesh;
        MeshRenderer renderer = obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private void UpdateCrackRibbons(float elapsed)
    {
        if (_lightMesh == null)
            return;
        for (int i = 0; i < _lightBirths.Length; i++)
        {
            float age = (elapsed - _lightBirths[i]) / 0.3f;
            float alpha = age < 0f || age >= 1f ? 0f
                : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / 0.06f)) * (1f - age);
            var edge = Color.Lerp(new Color(1.25f, 0.62f, 0.18f), new Color(0.65f, 0.16f, 0.04f), Mathf.Clamp01(age));
            edge.a = alpha * 0.8f;
            var core = new Color(1.6f, 1.35f, 0.85f, alpha * 0.95f);
            for (int k = 0; k < 4; k++)
            {
                _lightColors[i * 8 + k] = edge;
                _lightColors[i * 8 + 4 + k] = core;
            }
        }
        _lightMesh.colors = _lightColors;
    }

    private void OnDestroy()
    {
        if (_lightMesh != null)
            Destroy(_lightMesh);
    }

    private static float SampleReveal(Vector2 sample)
    {
        float width = Mathf.Max(0f, (Mathf.Abs(sample.x) * 2f - 0.12f) / 0.88f);
        return Mathf.Max(sample.y, width * width);
    }

    private bool InsideWave(Vector2 sample)
    {
        var local = new Vector3(sample.x * _size.x, 0f, sample.y * _size.y);
        return local.magnitude <= _size.y - 0.08f
            && Vector3.Angle(Vector3.forward, local) <= Mathf.Max(0f, _waveAngle * 0.5f - 2f);
    }

    private void EmitAtCrack(Vector2 sample)
    {
        if (!InsideWave(sample))
            return;
        // 샘플은 실제 텍스처의 균열 알파에서 추출되어 데칼과 같은 UV 좌표를 쓴다.
        var local = new Vector3(sample.x * _size.x, 0.06f, sample.y * _size.y);
        Vector3 point = transform.TransformPoint(local);
        _dust.Emit(new ParticleSystem.EmitParams
        {
            position = point,
            velocity = transform.forward * Random.Range(0.1f, 0.2f) + Vector3.up * Random.Range(0.15f, 0.3f),
            startSize = Random.Range(0.32f, 0.55f),
            startColor = new Color(0.58f, 0.49f, 0.37f, 0.65f)
        }, 1);
        if (_next % 3 == 0)
        {
            _dustLayer.Emit(new ParticleSystem.EmitParams
            {
                position = point + Vector3.up * 0.025f,
                velocity = transform.forward * Random.Range(0.3f, 0.5f),
                startColor = new Color(0.55f, 0.46f, 0.35f, 0.28f)
            }, 1);
        }
    }

    private void ApplyCrack(float reveal, float fade)
    {
        // 원본 크랙의 중심부터 앞쪽 절반만 사용한다. UV도 함께 잘라 무늬가 늘어나지 않게 한다.
        // 텍스처 자체의 들쭉날쭉한 가지가 외곽을 만들며, 부채꼴 선이나 테두리는 그리지 않는다.
        float widthReveal = 0.12f + 0.88f * Mathf.Sqrt(reveal);
        float length = _size.y * reveal;
        _crack.transform.localPosition = new Vector3(0f, 0.04f, length * 0.5f);
        _crack.size = new Vector3(_size.x * widthReveal, length, 0.6f);
        _crack.uvScale = new Vector2(widthReveal, reveal * 0.5f);
        _crack.uvBias = new Vector2((1f - widthReveal) * 0.5f, 0.5f);
        _crack.fadeFactor = fade;
    }

    private void Update()
    {
        if (_dust == null)
            return;
        float elapsed = Time.time - _started;
        UpdateCrackRibbons(elapsed);
        float reveal = Mathf.Lerp(0.04f, 1f, 1f - Mathf.Pow(1f - Mathf.Clamp01(elapsed / SpreadDuration), 2f));
        while (_samples != null && _next < _samples.Length && SampleReveal(_samples[_next]) <= reveal)
        {
            EmitAtCrack(_samples[_next]);
            _next++;
        }
        float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, Lifetime, elapsed));
        ApplyCrack(reveal, fade);
        if (_heat != null)
        {
            // 새로 벌어지는 좁은 구간만 잠깐 달아오른다. 전체 크랙을 빛으로 덮지 않는다.
            float behind = Mathf.Max(0f, reveal - 0.18f);
            float band = reveal - behind;
            float widthReveal = 0.12f + 0.88f * Mathf.Sqrt(reveal);
            _heat.transform.localPosition = new Vector3(0f, 0.045f, _size.y * (behind + reveal) * 0.5f);
            _heat.size = new Vector3(_size.x * widthReveal, _size.y * band, 0.6f);
            _heat.uvScale = new Vector2(widthReveal, band * 0.5f);
            _heat.uvBias = new Vector2((1f - widthReveal) * 0.5f, 0.5f + behind * 0.5f);
            float cool = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(SpreadDuration, SpreadDuration + 0.3f, elapsed));
            _heat.fadeFactor = 0.25f * cool;
        }
    }
}


// 두 판정의 합집합 바깥쪽에만 짧은 균열 조각을 놓는다. 완성된 부채꼴 선은 그리지 않는다.
public sealed class BerserkerHeavyRangeCue : MonoBehaviour
{
    private Mesh _mesh;
    private Color[] _colors;
    private bool _preview;
    private float _started;
    private readonly System.Collections.Generic.List<Vector3> _vertices = new();
    private readonly System.Collections.Generic.List<Vector2> _uv = new();
    private readonly System.Collections.Generic.List<int> _triangles = new();

    public static BerserkerHeavyRangeCue Spawn(Vector3 origin, Quaternion facing, Vector3 impact,
        float range, float angle, float waveRange, float waveAngle, Material material, bool preview)
    {
        if (material == null)
            return null;
        var obj = new GameObject(preview ? "Heavy range anticipation" : "Heavy outer crack accents");
        obj.transform.SetPositionAndRotation(origin, facing);
        BerserkerHeavyRangeCue cue = obj.AddComponent<BerserkerHeavyRangeCue>();
        cue._preview = preview;
        cue._started = Time.time;
        cue._mesh = new Mesh { name = "Broken ground range accents" };
        obj.AddComponent<MeshFilter>().sharedMesh = cue._mesh;
        MeshRenderer renderer = obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        cue.SetRange(origin, facing, impact, range, angle, waveRange, waveAngle);
        Destroy(obj, preview ? 0.2f : BerserkerHeavyImpactVfx.SpreadDuration + 0.26f);
        return cue;
    }

    public void SetRange(Vector3 origin, Quaternion facing, Vector3 impact,
        float range, float angle, float waveRange, float waveAngle)
    {
        transform.SetPositionAndRotation(origin, facing);
        Vector3 waveOrigin = transform.InverseTransformPoint(impact);
        waveOrigin.y = 0f;
        _vertices.Clear(); _uv.Clear(); _triangles.Clear();
        AddBoundary(Vector3.zero, range, angle, waveOrigin, waveRange, waveAngle);
        AddBoundary(waveOrigin, waveRange, waveAngle, Vector3.zero, range, angle);
        _mesh.Clear();
        _mesh.SetVertices(_vertices);
        _mesh.SetUVs(0, _uv);
        _mesh.SetTriangles(_triangles, 0);
        _colors = new Color[_vertices.Count];
        _mesh.colors = _colors;
        _mesh.RecalculateBounds();
    }

    private static bool Inside(Vector3 point, Vector3 origin, float radius, float angle)
    {
        Vector3 delta = point - origin;
        delta.y = 0f;
        return delta.magnitude < radius - 0.025f
            && Vector3.Angle(Vector3.forward, delta) < angle * 0.5f;
    }

    private void AddBoundary(Vector3 center, float radius, float angle,
        Vector3 other, float otherRadius, float otherAngle)
    {
        if (radius <= 0f)
            return;
        for (int i = 0; i <= 20; i++)
        {
            float degrees = Mathf.Lerp(-angle * 0.5f, angle * 0.5f, (i + 0.25f) / 21f);
            Vector3 direction = Quaternion.Euler(0f, degrees, 0f) * Vector3.forward;
            Vector3 outer = center + direction * (radius - 0.09f);
            if (Inside(outer, other, otherRadius, otherAngle))
                continue;
            // 안쪽으로 꺾인 짧은 균열 조각으로 끝부분을 강조한다.
            float inset = 0.14f + 0.16f * Mathf.Abs(Mathf.Sin(i * 2.3f));
            Vector3 start = center + direction * (radius - inset - 0.08f);
            var tangent = Vector3.Cross(Vector3.up, direction);
            Vector3 middle = Vector3.Lerp(start, outer, 0.55f) + tangent * (Mathf.Sin(i * 4.1f) * 0.045f);
            AddStrip(start, middle); AddStrip(middle, outer);
        }
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 direction = Quaternion.Euler(0f, side * Mathf.Max(0f, angle * 0.5f - 4f), 0f) * Vector3.forward;
            for (int i = 1; i <= 10; i++)
            {
                float r = radius * i / 11f;
                Vector3 point = center + direction * r;
                if (Inside(point, other, otherRadius, otherAngle))
                    continue;
                AddStrip(center + direction * Mathf.Max(0f, r - 0.16f), point);
            }
        }
    }

    private void AddStrip(Vector3 from, Vector3 to)
    {
        Vector3 side = Vector3.Cross(Vector3.up, (to - from).normalized) * 0.018f;
        Vector3 lift = Vector3.up * 0.075f;
        int v = _vertices.Count;
        _vertices.Add(from - side + lift); _vertices.Add(from + side + lift);
        _vertices.Add(to - side * 0.25f + lift); _vertices.Add(to + side * 0.25f + lift);
        _uv.Add(new Vector2(0.25f, 0f)); _uv.Add(new Vector2(0.25f, 1f));
        _uv.Add(new Vector2(0.75f, 0f)); _uv.Add(new Vector2(0.75f, 1f));
        _triangles.Add(v); _triangles.Add(v + 1); _triangles.Add(v + 2);
        _triangles.Add(v + 2); _triangles.Add(v + 1); _triangles.Add(v + 3);
    }

    private void Update()
    {
        float elapsed = Time.time - _started;
        // 타격 직후 끝이 먼저 번쩍이지 않고, 균열이 도달했을 때만 마지막 잔상을 강조한다.
        float arrival = elapsed - BerserkerHeavyImpactVfx.SpreadDuration;
        float alpha = _preview ? 0.08f + Mathf.Clamp01(elapsed / 0.12f) * 0.08f
            : (arrival < 0f ? 0f : (1f - Mathf.Clamp01(arrival / 0.26f)) * 0.75f);
        Color color = _preview ? new Color(0.65f, 0.4f, 0.2f, alpha)
            : new Color(1.6f, 1.05f, 0.4f, alpha);
        for (int i = 0; i < _colors.Length; i++)
            _colors[i] = color;
        _mesh.colors = _colors;
    }

    private void OnDestroy()
    {
        if (_mesh != null)
            Destroy(_mesh);
    }
}
