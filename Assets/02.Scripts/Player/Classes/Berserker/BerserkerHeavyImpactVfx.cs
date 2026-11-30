using BoneBreaker;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// 한 장의 불규칙한 크랙이 타격점에서 전방으로 드러나고 그 위에 먼지가 피어난다.
// 오브젝트·메시·배열은 Create에서 한 번만 만들고 Play가 다시 시작시킨다 (내려칠 때마다 새로 만들지 않는다).
public sealed class BerserkerHeavyImpactVfx : MonoBehaviour
{
    public const float SpreadDuration = 0.36f;
    private const float Lifetime = 1.6f;
    private const int VerticesPerSegment = 8;

    // 균열 데칼이 지면을 덮는 깊이(m). 타격점 위아래로 절반씩 덮어 오르막·내리막 경사에서도 끊기지 않게 한다.
    // 바닥 렌더링 레이어(Ground)가 붙은 표면에만 그려지므로 벽·캐릭터에 묻을 걱정 없이 넉넉히 둔다. 층 높이(2m)의 두 배보다는 작게
    private const float CrackDepth = 3f;

    // 이 각도(도)부터 끝 각도까지 위를 보지 않는 면(계단 옆면·턱)에서 균열을 흐리게 지운다. 인디케이터의 위를 보는 면 판정과 같은 범위
    private const float SideFadeStartAngle = 40f;
    private const float SideFadeEndAngle = 60f;

    // 지면을 찾는 레이: 내려친 지점 위 ProbeUp에서 ProbeLength만큼 아래로 쏜다. 이 값 이상 위를 보는 면만 바닥으로 본다(약 60도 경사까지)
    private const float ProbeUp = 2.5f;
    private const float ProbeLength = 6f;
    private const float MinGroundNormalY = 0.5f;

    // 경사에서 균열을 늘이는 배율의 상한 (판정은 수평 거리라 경사면 길이는 거리 / 수평 성분이다)
    private const float MinFlatLength = 0.5f;

    private Vector2[] _samples;
    private Vector4[] _lightSegments;
    private Mesh _lightMesh;
    private Vector3[] _lightVertices;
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

    /// <summary>효과 오브젝트를 한 번 만들어 꺼 둔다. 재질이 없으면 null.</summary>
    public static BerserkerHeavyImpactVfx Create(Material dust, Material crack, Material heat,
        Vector2[] samples, Vector4[] lightSegments, Material light)
    {
        if (dust == null || crack == null)
            return null;
        var root = new GameObject("Berserker spreading ground crack");
        root.SetActive(false);
        BerserkerHeavyImpactVfx effect = root.AddComponent<BerserkerHeavyImpactVfx>();
        effect._samples = samples;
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
        effect._crack.pivot = Vector3.zero;
        effect._crack.renderingLayerMask = GameLayers.GroundRenderingLayerMask;
        effect._crack.startAngleFade = SideFadeStartAngle;
        effect._crack.endAngleFade = SideFadeEndAngle;
        if (heat != null)
        {
            var glow = new GameObject("Brief warmth inside opening cracks");
            glow.transform.SetParent(root.transform, false);
            glow.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            effect._heat = glow.AddComponent<DecalProjector>();
            effect._heat.material = heat;
            effect._heat.pivot = Vector3.zero;
            effect._heat.renderingLayerMask = GameLayers.GroundRenderingLayerMask;
            effect._heat.startAngleFade = SideFadeStartAngle;
            effect._heat.endAngleFade = SideFadeEndAngle;
            effect._heat.fadeFactor = 0f;
        }
        return effect;
    }

    /// <summary>
    /// 타격점 origin에서 facing 방향으로 distance·angle 만큼 펼쳐지는 균열을 처음부터 다시 재생한다.
    /// 타격점 아래에 지면이 있으면 효과 전체를 그 지면 위에 두고 법선에 맞춰 기울여 경사면에 붙인다 (판정은 수평 기준 그대로다).
    /// </summary>
    public void Play(Vector3 origin, Quaternion facing, float distance, float angle)
    {
        float lengthScale = 1f;
        if (TryGround(origin, out Vector3 ground, out Vector3 normal))
        {
            origin = ground;
            facing = Quaternion.FromToRotation(Vector3.up, normal) * facing;
            Vector3 along = facing * Vector3.forward;
            lengthScale = 1f / Mathf.Max(new Vector2(along.x, along.z).magnitude, MinFlatLength);
        }

        transform.SetPositionAndRotation(origin, facing);
        _started = Time.time;
        _next = 0;
        float length = Mathf.Max(1.5f, distance * lengthScale);
        float width = Mathf.Max(1.5f, distance * 1.7f * Mathf.Sin(angle * 0.5f * Mathf.Deg2Rad));
        _size = new Vector2(width, length);
        _waveAngle = angle;
        if (_lightMesh != null)
            LayoutCrackRibbons();
        ApplyCrack(0.04f, 1f);
        if (_heat != null)
            _heat.fadeFactor = 0f;
        gameObject.SetActive(true);
        // 켠 뒤에 재생해야 한다 (꺼진 오브젝트의 파티클은 재생되지 않는다). 남아 있던 입자는 지운다.
        _dust.Clear();
        _dust.Play();
        _dustLayer.Clear();
        _dustLayer.Play();
    }

    public void Stop()
    {
        gameObject.SetActive(false);
    }

    // 내려친 지점 아래의 걸을 수 있는 지면(위치·법선). 벽 옆면이거나 지면이 없으면 false라 수평 배치로 대신한다
    private static bool TryGround(Vector3 point, out Vector3 ground, out Vector3 normal)
    {
        if (Physics.Raycast(point + Vector3.up * ProbeUp, Vector3.down, out RaycastHit hit, ProbeLength, GameLayers.TerrainMask, QueryTriggerInteraction.Ignore)
            && hit.normal.y >= MinGroundNormalY)
        {
            ground = hit.point;
            normal = hit.normal;
            return true;
        }

        ground = point;
        normal = Vector3.up;
        return false;
    }

    private ParticleSystem CreateDust(Material material, bool groundLayer = false)
    {
        var obj = new GameObject(groundLayer ? "Low drifting dust layer" : "Dust over opening cracks");
        obj.transform.SetParent(transform, false);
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
        return particles;
    }

    // 균열 선을 따라가는 빛 리본. UV와 삼각형은 균열 데이터에만 따라 변하지 않아 여기서 한 번만 만들고,
    // 효과 크기에 따라 달라지는 정점 위치와 생성 시각은 Play마다 LayoutCrackRibbons가 같은 배열에 다시 채운다.
    private void CreateCrackRibbons(Material material, Vector4[] segments)
    {
        _lightSegments = segments;
        var obj = new GameObject("Continuous light along crack lines");
        obj.transform.SetParent(transform, false);
        _lightVertices = new Vector3[segments.Length * VerticesPerSegment];
        var uv = new Vector2[_lightVertices.Length];
        int[] triangles = new int[segments.Length * 12];
        _lightColors = new Color[_lightVertices.Length];
        _lightBirths = new float[segments.Length];
        for (int i = 0; i < segments.Length; i++)
        {
            Vector4 segment = segments[i];
            for (int layer = 0; layer < 2; layer++)
            {
                int v = i * VerticesPerSegment + layer * 4;
                // 분절마다 텍스처를 다시 시작하지 않아 점선처럼 끊어지지 않게 한다.
                uv[v] = new Vector2(0.15f + segment.y * 0.7f, 0f); uv[v + 1] = new Vector2(0.15f + segment.y * 0.7f, 1f);
                uv[v + 2] = new Vector2(0.15f + segment.w * 0.7f, 0f); uv[v + 3] = new Vector2(0.15f + segment.w * 0.7f, 1f);
                int t = i * 12 + layer * 6;
                triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
                triangles[t + 3] = v + 2; triangles[t + 4] = v + 1; triangles[t + 5] = v + 3;
            }
        }
        _lightMesh = new Mesh { name = "Crack-following attack ribbons" };
        _lightMesh.MarkDynamic();
        _lightMesh.vertices = _lightVertices;
        _lightMesh.uv = uv;
        _lightMesh.colors = _lightColors;
        _lightMesh.triangles = triangles;
        obj.AddComponent<MeshFilter>().sharedMesh = _lightMesh;
        MeshRenderer renderer = obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    // 지금 효과 크기(_size)와 부채꼴 각도로 리본 정점 위치와 생성 시각을 다시 계산한다.
    private void LayoutCrackRibbons()
    {
        for (int i = 0; i < _lightSegments.Length; i++)
        {
            Vector4 segment = _lightSegments[i];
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
                int v = i * VerticesPerSegment + layer * 4;
                _lightVertices[v] = from - side * halfWidth + lift;
                _lightVertices[v + 1] = from + side * halfWidth + lift;
                _lightVertices[v + 2] = to - side * halfWidth + lift;
                _lightVertices[v + 3] = to + side * halfWidth + lift;
            }
        }
        _lightMesh.SetVertices(_lightVertices);
        _lightMesh.RecalculateBounds();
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
                _lightColors[i * VerticesPerSegment + k] = edge;
                _lightColors[i * VerticesPerSegment + 4 + k] = core;
            }
        }
        _lightMesh.SetColors(_lightColors);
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
        _crack.size = new Vector3(_size.x * widthReveal, length, CrackDepth);
        _crack.uvScale = new Vector2(widthReveal, reveal * 0.5f);
        _crack.uvBias = new Vector2((1f - widthReveal) * 0.5f, 0.5f);
        _crack.fadeFactor = fade;
    }

    private void Update()
    {
        if (_dust == null)
            return;
        float elapsed = Time.time - _started;
        if (elapsed >= Lifetime)
        {
            Stop();
            return;
        }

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
            _heat.size = new Vector3(_size.x * widthReveal, _size.y * band, CrackDepth);
            _heat.uvScale = new Vector2(widthReveal, band * 0.5f);
            _heat.uvBias = new Vector2((1f - widthReveal) * 0.5f, 0.5f + behind * 0.5f);
            float cool = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(SpreadDuration, SpreadDuration + 0.3f, elapsed));
            _heat.fadeFactor = 0.25f * cool;
        }
    }
}
