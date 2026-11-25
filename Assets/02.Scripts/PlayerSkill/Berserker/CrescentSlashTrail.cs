using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 광전사 E 베기 궤적: 캐릭터를 중심으로 휘두른 도끼날이 지나간 자리에 초승달 띠 하나를 남긴다.
/// 띠는 도끼날 구간(날 안쪽 끝 ~ 바깥 끝)에만 두고, 회전축에서 바깥쪽(수평)으로 폭을 가져 위에서 보는 카메라에 넓게 보인다.
/// 입체감을 위해 세 겹으로 그린다 (아래부터): 뒤 화면을 휘게 하는 굴절 띠(가장 넓다) → 검은 띠(빛 띠보다 조금 넓고 오래 남는다) → 빨강·주황 빛 띠.
/// 꼬리 쪽으로 갈수록 안쪽 가장자리가 날 바깥쪽으로 모여, 날 쪽이 굵고 꼬리가 뾰족한 초승달이 된다.
/// 위치는 캐릭터 위치 기준 각도·반지름으로 기록해 이동해도 궤적이 캐릭터를 따라 원호를 그린다. 빠르게 돌아도 프레임 사이를 원호로 메운다.
/// WhirlwindSkill이 Begin·End·AddBlood를 부른다. 판정은 하지 않는다.
/// </summary>
public sealed class CrescentSlashTrail : MonoBehaviour
{
    // 프레임 사이를 원호로 메울 때 한 칸의 최대 각도, 기록을 남기는 최소 각도, 최대 기록 수 (연출 파라미터)
    private const float MaxStepDegrees = 4f;
    private const float MinStepDegrees = 1f;
    private const int MaxSamples = 256;

    [Tooltip("도끼날 안쪽 끝 (도끼의 자식). 띠 안쪽 반지름의 기준")]
    [SerializeField] private Transform _bladeInner;
    [Tooltip("도끼날 바깥 끝 (도끼의 자식). 띠 바깥 반지름·각도의 기준")]
    [SerializeField] private Transform _bladeOuter;
    [Tooltip("띠 안쪽을 날 안쪽 끝보다 이만큼(m) 안쪽으로 / 바깥을 날 바깥 끝보다 이만큼(m) 바깥으로")]
    [SerializeField, Min(0f)] private float _innerExtend = 0.05f;
    [SerializeField, Min(0f)] private float _outerExtend = 0.15f;
    [Tooltip("빛 띠가 남는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _lifetime = 0.28f;
    [Tooltip("꼬리 쪽에서 안쪽 가장자리가 날 바깥쪽으로 모이는 정도 (1이면 끝이 바깥 가장자리 한 점으로 모인다)")]
    [SerializeField, Range(0f, 1f)] private float _taper = 0.85f;

    [Header("빛 띠")]
    [SerializeField] private Material _glowMaterial;
    [SerializeField] private Color _head = new(1f, 0.85f, 0.55f, 1f);
    [SerializeField] private Color _mid = new(1f, 0.4f, 0.1f, 0.9f);
    [SerializeField] private Color _tail = new(0.65f, 0.1f, 0.03f, 0f);

    [Header("검은 띠 (대비)")]
    [SerializeField] private Material _darkMaterial;
    [SerializeField] private Color _darkColor = new(0.03f, 0f, 0.01f, 0.85f);
    [Tooltip("검은 띠가 빛 띠보다 안팎으로 더 넓은 정도(m)와 더 오래 남는 비율")]
    [SerializeField, Min(0f)] private float _darkExtra = 0.12f;
    [SerializeField, Min(1f)] private float _darkLifeScale = 1.25f;

    [Header("공간 굴곡")]
    [SerializeField] private Material _distortMaterial;
    [SerializeField, Min(0f)] private float _distortExtra = 0.3f;
    [SerializeField, Min(1f)] private float _distortLifeScale = 1.1f;

    [Header("타격")]
    [Tooltip("적을 벨 때마다 빛 띠가 밝아지는 양과 초당 돌아오는 양")]
    [SerializeField] private float _flashPerHit = 0.2f;
    [SerializeField] private float _flashDecay = 2f;

    private struct Sample
    {
        public float Time;
        public float Angle;   // 캐릭터 기준 월드 각도(도, 위에서 볼 때)
        public float Inner;
        public float Outer;
        public float Height;  // 캐릭터 위치 기준 높이
    }

    private readonly List<Sample> _samples = new();
    private readonly List<Vector3> _vertices = new();
    private readonly List<Color> _colors = new();
    private readonly List<Vector2> _uvs = new();
    private readonly List<int> _glowTriangles = new();
    private readonly List<int> _darkTriangles = new();
    private readonly List<int> _distortTriangles = new();
    private Mesh _mesh;
    private GameObject _holder;
    private MeshRenderer _renderer;
    private int _darkSub = -1, _distortSub = -1, _glowSub;
    private bool _active;
    private bool _hasLast;
    private Sample _last;
    private float _opacity = 1f;
    private float _flash;

    public void Begin(float opacity = 1f)
    {
        if (_bladeInner == null || _bladeOuter == null || _glowMaterial == null)
            return;
        EnsureMesh();
        _opacity = Mathf.Clamp01(opacity);
        _active = true;
        _hasLast = false;
        _flash = 0f;
    }

    public void End()
    {
        _active = false;
        _hasLast = false;
    }

    public void AddBlood()
    {
        _flash = Mathf.Min(1f, _flash + _flashPerHit);
    }

    // 아래 겹부터 그리도록 굴절 → 검은 띠 → 빛 띠 순서로 서브메시를 둔다
    private void EnsureMesh()
    {
        if (_mesh != null)
            return;
        _holder = new GameObject("CrescentSlashTrail");
        _mesh = new Mesh { name = "Crescent slash" };
        _mesh.MarkDynamic();
        _holder.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer = _holder.AddComponent<MeshRenderer>();
        _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        var materials = new List<Material>();
        if (_distortMaterial != null) { _distortSub = materials.Count; materials.Add(_distortMaterial); }
        if (_darkMaterial != null) { _darkSub = materials.Count; materials.Add(_darkMaterial); }
        _glowSub = materials.Count; materials.Add(_glowMaterial);
        _renderer.sharedMaterials = materials.ToArray();
    }

    private Sample Measure(float now)
    {
        Vector3 center = transform.position;
        Vector3 inner = _bladeInner.position - center;
        Vector3 outer = _bladeOuter.position - center;
        var flatOuter = new Vector2(outer.x, outer.z);
        var flatInner = new Vector2(inner.x, inner.z);
        float rOuter = flatOuter.magnitude + _outerExtend;
        float rInner = Mathf.Max(0.05f, Mathf.Min(flatInner.magnitude, flatOuter.magnitude) - _innerExtend);
        return new Sample
        {
            Time = now,
            Angle = Mathf.Atan2(flatOuter.x, flatOuter.y) * Mathf.Rad2Deg,
            Inner = rInner,
            Outer = Mathf.Max(rOuter, rInner + 0.1f),
            Height = (inner.y + outer.y) * 0.5f
        };
    }

    private void LateUpdate()
    {
        if (_mesh == null)
            return;
        float now = Time.time;
        _flash = Mathf.Max(0f, _flash - _flashDecay * Time.deltaTime);
        if (_active)
            Record(now);

        float maxLife = _lifetime * Mathf.Max(_darkLifeScale, _distortLifeScale);
        _samples.RemoveAll(s => now - s.Time > maxLife);
        Build(now);
    }

    private void Record(float now)
    {
        Sample current = Measure(now);
        if (!_hasLast)
        {
            _samples.Add(current);
            _last = current;
            _hasLast = true;
            return;
        }

        float delta = Mathf.DeltaAngle(_last.Angle, current.Angle);
        if (Mathf.Abs(delta) < MinStepDegrees)
            return;
        // 빠르게 돌면 프레임 사이 간격이 크므로 원호를 따라 나눠 채운다
        int steps = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(delta) / MaxStepDegrees), 1, 40);
        for (int i = 1; i <= steps; i++)
        {
            float u = (float)i / steps;
            _samples.Add(new Sample
            {
                Time = Mathf.Lerp(_last.Time, now, u),
                Angle = _last.Angle + delta * u,
                Inner = Mathf.Lerp(_last.Inner, current.Inner, u),
                Outer = Mathf.Lerp(_last.Outer, current.Outer, u),
                Height = Mathf.Lerp(_last.Height, current.Height, u)
            });
        }

        if (_samples.Count > MaxSamples)
            _samples.RemoveRange(0, _samples.Count - MaxSamples);
        _last = current;
    }

    private Color Glow(float age)
    {
        Color c = age < 0.35f ? Color.Lerp(_head, _mid, age / 0.35f) : Color.Lerp(_mid, _tail, (age - 0.35f) / 0.65f);
        float glow = 1f + _flash;
        return new Color(c.r * glow, c.g * glow, c.b * glow, c.a * _opacity);
    }

    private void Build(float now)
    {
        _vertices.Clear();
        _colors.Clear();
        _uvs.Clear();
        _glowTriangles.Clear();
        _darkTriangles.Clear();
        _distortTriangles.Clear();
        if (_distortSub >= 0)
            AddBand(now, _lifetime * _distortLifeScale, _distortExtra, age => new Color(1f, 1f, 1f, (1f - age) * _opacity), _distortTriangles);
        if (_darkSub >= 0)
            AddBand(now, _lifetime * _darkLifeScale, _darkExtra, age => new Color(_darkColor.r, _darkColor.g, _darkColor.b, _darkColor.a * (1f - age * age) * _opacity), _darkTriangles);
        AddBand(now, _lifetime, 0f, Glow, _glowTriangles);

        _mesh.Clear();
        _renderer.enabled = _glowTriangles.Count > 0;
        if (!_renderer.enabled)
            return;
        _mesh.SetVertices(_vertices);
        _mesh.SetColors(_colors);
        _mesh.SetUVs(0, _uvs);
        _mesh.subMeshCount = _renderer.sharedMaterials.Length;
        _mesh.SetTriangles(_glowTriangles, _glowSub, false);
        if (_darkSub >= 0) _mesh.SetTriangles(_darkTriangles, _darkSub, false);
        if (_distortSub >= 0) _mesh.SetTriangles(_distortTriangles, _distortSub, false);
        _mesh.RecalculateBounds();
    }

    // 띠 한 겹: extra만큼 안팎으로 넓히고, 꼬리 쪽에서 안쪽 가장자리가 바깥쪽으로 모인다
    private void AddBand(float now, float life, float extra, System.Func<float, Color> color, List<int> triangles)
    {
        Vector3 center = transform.position;
        int start = _vertices.Count;
        int rows = 0;
        foreach (Sample sample in _samples)
        {
            float age = (now - sample.Time) / life;
            if (age >= 1f)
                continue;
            float rOut = sample.Outer + extra;
            float rIn = Mathf.Max(0.05f, sample.Inner - extra);
            rIn = Mathf.Lerp(rIn, rOut, _taper * age * age);
            float a = sample.Angle * Mathf.Deg2Rad;
            var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            Vector3 up = Vector3.up * sample.Height;
            _vertices.Add(center + up + dir * rOut);
            _vertices.Add(center + up + dir * rIn);
            Color c = color(age);
            _colors.Add(c);
            _colors.Add(c);
            _uvs.Add(new Vector2(age, 0f));
            _uvs.Add(new Vector2(age, 1f));
            if (rows > 0)
            {
                int v = start + rows * 2;
                triangles.Add(v - 2); triangles.Add(v - 1); triangles.Add(v);
                triangles.Add(v); triangles.Add(v - 1); triangles.Add(v + 1);
            }

            rows++;
        }
    }

    private void OnDestroy()
    {
        if (_holder != null)
            Destroy(_holder);
        if (_mesh != null)
            Destroy(_mesh);
    }
}
