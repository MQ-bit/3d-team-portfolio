using UnityEngine;
using UnityEngine.Rendering;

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
