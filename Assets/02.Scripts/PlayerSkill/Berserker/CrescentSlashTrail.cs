using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 광전사 E 베기 궤적 (초승달 베기): 캐릭터를 중심으로 휘두른 도끼날이 지나간 자리에 여러 겹의 띠를 남긴다 (아래부터).
/// 1. 공간 굴곡: 날 구간 전체를 덮는 넓은 초승달. 뒤 화면을 휘게 한다.
/// 2. 검붉은 그림자: 빛 띠 아래에 얇게 깔리는 어두운 그라데이션 (어두운 바닥에서도 빛과 대비되게).
/// 3. 빛 띠: 바깥 테두리에서 안쪽으로 결을 남기며 옅어지는 반투명 채움. 머리는 하얗게 달아오르고, 꼬리로 갈수록 붉게 식으며 바깥 테두리 쪽으로 가늘어진다.
/// 4. 심지: 바깥 테두리를 따라 하얗게 타는 가는 선.
/// 연기·빛줄기 텍스처는 궤적 길이(m)로 감아 궤적에 붙어 있고, 굽이침도 궤적 위치로 정해 흐르지 않는다.
/// 위치는 캐릭터 위치 기준 각도·반지름으로 기록해 이동해도 궤적이 캐릭터를 따라 원호를 그린다. 빠르게 돌아도 프레임 사이를 원호로 메운다.
/// WhirlwindSkill이 Begin·End·AddBlood를 부른다. 판정은 하지 않는다.
/// </summary>
public sealed class CrescentSlashTrail : MonoBehaviour
{
    // 프레임 사이를 원호로 메울 때 한 칸의 최대 각도, 기록을 남기는 최소 각도, 최대 기록 수 (연출 파라미터)
    private const float MaxStepDegrees = 4f;
    private const float MinStepDegrees = 1f;
    private const int MaxSamples = 256;
    // 궤적 시작에서 폭이 다 차오르기까지의 길이(m) (연출 파라미터)
    private const float StartTaperLength = 0.5f;

    [Tooltip("도끼날 안쪽 끝 (도끼의 자식). 띠 안쪽 반지름의 기준")]
    [SerializeField] private Transform _bladeInner;
    [Tooltip("도끼날 바깥 끝 (도끼의 자식). 띠 바깥 반지름·각도의 기준")]
    [SerializeField] private Transform _bladeOuter;
    [Tooltip("띠 안쪽을 날 안쪽 끝보다 이만큼(m) 안쪽으로 / 바깥을 날 바깥 끝보다 이만큼(m) 바깥으로")]
    [SerializeField, Min(0f)] private float _innerExtend = 0.05f;
    [SerializeField, Min(0f)] private float _outerExtend = 0.15f;
    [Tooltip("빛줄기가 남는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _lifetime = 0.28f;
    [Tooltip("굴곡 띠 꼬리 쪽에서 안쪽 가장자리가 날 바깥쪽으로 모이는 정도")]
    [SerializeField, Range(0f, 1f)] private float _taper = 0.85f;
    [Tooltip("연기·빛줄기 텍스처 한 장이 덮는 궤적 길이(m)")]
    [SerializeField, Min(0.1f)] private float _textureLength = 2.5f;
    [Tooltip("굽이침: 궤적 1m당 물결 수, 꼬리 끝에서의 흔들림 폭(날 구간 대비)")]
    [SerializeField, Min(0f)] private float _wobbleFrequency = 1.6f;
    [SerializeField, Min(0f)] private float _wobbleAmount = 0.22f;

    [Header("빛줄기")]
    [SerializeField] private Material _glowMaterial;
    [Tooltip("하얗게 달아오른 머리 → 식은 몸통 → 꼬리 색 (1보다 크면 더 밝다)")]
    [SerializeField] private Color _head = new(1.6f, 1.25f, 1.05f, 1f);
    [SerializeField] private Color _mid = new(1.3f, 0.36f, 0.12f, 0.95f);
    [SerializeField] private Color _tail = new(0.7f, 0.04f, 0.02f, 0f);
    [Tooltip("빛줄기를 붙이는 위치 (0 = 날 안쪽 끝, 1 = 바깥 끝)")]
    [SerializeField, Range(0f, 1.2f)] private float _glowCenter = 0.72f;
    [Tooltip("붙이는 방식: 0 = 그 위치를 띠 가운데로 / 1 = 그 위치를 띠 바깥 테두리로 두고 안쪽으로 채운다 (빛줄기·심지·연기 공통)")]
    [SerializeField, Range(0f, 1f)] private float _glowAnchor;
    [Tooltip("켜면 빛 띠 텍스처 한 장(꼬리→머리 초승달)을 궤적 처음부터 끝까지 늘려 입힌다. 끄면 궤적 길이로 반복해 감는다")]
    [SerializeField] private bool _stretchGlowTexture;
    [Tooltip("빛줄기 폭 (날 구간 대비): x = 머리 섬광, y = 몸통, z = 꼬리 끝")]
    [SerializeField] private Vector3 _glowWidth = new(0.75f, 0.32f, 0.06f);

    [Header("심지 (하얗게 타는 가는 선)")]
    [Tooltip("심지를 붙이는 위치 (날 구간 비율)")]
    [SerializeField, Range(0f, 1.2f)] private float _coreEdge = 0.72f;
    [SerializeField] private Color _coreHead = new(2.4f, 1.9f, 1.4f, 1f);
    [SerializeField] private Color _coreTail = new(1.6f, 0.5f, 0.12f, 0f);
    [Tooltip("심지 폭 (날 구간 대비): x = 머리, y = 몸통, z = 꼬리 끝")]
    [SerializeField] private Vector3 _coreWidth = new(0.3f, 0.12f, 0.02f);
    [Tooltip("심지가 남는 시간 (빛줄기 수명 대비)")]
    [SerializeField, Range(0.1f, 1f)] private float _coreLifeScale = 0.6f;

    [Header("검붉은 연기 (대비)")]
    [SerializeField] private Material _darkMaterial;
    [SerializeField] private Color _darkColor = new(0.07f, 0f, 0.01f, 0.85f);
    [Tooltip("연기 중심의 위치 (날 구간 비율), 폭 (날 구간 대비: x = 처음, y = 사라질 때)")]
    [SerializeField, Range(0f, 1.2f)] private float _darkCenter = 0.6f;
    [SerializeField] private Vector2 _darkWidth = new(0.9f, 1.5f);
    [Tooltip("연기가 빛줄기보다 더 오래 남는 비율")]
    [SerializeField, Min(1f)] private float _darkLifeScale = 1.6f;

    [Header("공간 굴곡")]
    [SerializeField] private Material _distortMaterial;
    [SerializeField, Min(0f)] private float _distortExtra = 0.3f;
    [SerializeField, Min(1f)] private float _distortLifeScale = 1.1f;

    [Header("타격")]
    [Tooltip("적을 벨 때마다 빛줄기가 밝아지는 양과 초당 돌아오는 양")]
    [SerializeField] private float _flashPerHit = 0.2f;
    [SerializeField] private float _flashDecay = 2f;

    private struct Sample
    {
        public float Time;
        public float Angle;   // 캐릭터 기준 월드 각도(도, 위에서 볼 때)
        public float Inner;
        public float Outer;
        public float Height;  // 캐릭터 위치 기준 높이
        public float Length;  // 이번 궤적의 시작부터 날 바깥 끝이 지나온 거리(m). 텍스처·굽이침이 궤적에 붙게 한다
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
    private float _phase;   // 시전마다 굽이침 모양을 바꾼다

    public void Begin(float opacity = 1f)
    {
        if (_bladeInner == null || _bladeOuter == null || _glowMaterial == null)
            return;
        EnsureMesh();
        _opacity = Mathf.Clamp01(opacity);
        _active = true;
        _hasLast = false;
        _flash = 0f;
        _phase = Random.Range(0f, 100f);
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

    // 아래 겹부터 그리도록 굴절 → 연기 → 빛줄기 순서로 서브메시를 둔다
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
            current.Length = 0f;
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
        Sample previous = _last;
        for (int i = 1; i <= steps; i++)
        {
            float u = (float)i / steps;
            var sample = new Sample
            {
                Time = Mathf.Lerp(_last.Time, now, u),
                Angle = _last.Angle + delta * u,
                Inner = Mathf.Lerp(_last.Inner, current.Inner, u),
                Outer = Mathf.Lerp(_last.Outer, current.Outer, u),
                Height = Mathf.Lerp(_last.Height, current.Height, u)
            };
            sample.Length = previous.Length + Mathf.Abs(delta / steps) * Mathf.Deg2Rad * sample.Outer;
            _samples.Add(sample);
            previous = sample;
        }

        if (_samples.Count > MaxSamples)
            _samples.RemoveRange(0, _samples.Count - MaxSamples);
        _last = previous;
    }

    // 머리(막 그은 자리)는 하얗게 달아오르고, 몸통은 붉은 주황, 꼬리는 검붉게 식으며 사라진다
    private Color Glow(float age)
    {
        Color c = age < 0.12f ? Color.Lerp(_head, _mid, age / 0.12f) : Color.Lerp(_mid, _tail, Mathf.Pow((age - 0.12f) / 0.88f, 0.8f));
        float glow = 1f + _flash;
        return new Color(c.r * glow, c.g * glow, c.b * glow, c.a * _opacity);
    }

    private float GlowWidth(float age)
    {
        // 머리 섬광은 아주 짧게 굵고, 곧 몸통 폭으로 줄었다가 꼬리 끝에서 실처럼 가늘어진다
        float head = Mathf.Exp(-age * 16f);
        float body = Mathf.Lerp(_glowWidth.y, _glowWidth.z, age * age);
        return Mathf.Lerp(body, _glowWidth.x, head);
    }

    private Color Core(float age)
    {
        var c = Color.Lerp(_coreHead, _coreTail, age);
        float glow = 1f + _flash;
        return new Color(c.r * glow, c.g * glow, c.b * glow, c.a * _opacity);
    }

    private float CoreWidth(float age)
    {
        return Mathf.Lerp(Mathf.Lerp(_coreWidth.y, _coreWidth.z, age), _coreWidth.x, Mathf.Exp(-age * 16f));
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
            AddCrescent(now, _lifetime * _distortLifeScale, _distortExtra, _distortTriangles);
        if (_darkSub >= 0)
        {
            // 연기는 빛줄기와 같은 선을 따라가 붉은 빛 양옆을 검게 감싼다 (굽이침도 같은 모양)
            AddRibbon(now, _lifetime * _darkLifeScale, _darkCenter, _glowAnchor, age => Mathf.Lerp(_darkWidth.x, _darkWidth.y, age),
                age => new Color(_darkColor.r, _darkColor.g, _darkColor.b, _darkColor.a * Mathf.Pow(1f - age, 1.4f) * _opacity), _darkTriangles);
        }

        AddRibbon(now, _lifetime, _glowCenter, _glowAnchor, GlowWidth, Glow, _glowTriangles, _stretchGlowTexture);
        // 바깥 테두리를 따라 하얗게 타는 가는 선을 한 겹 더 (같은 가산 재질이라 겹칠수록 밝다). 폭이 0이면 그리지 않는다
        if (_coreWidth.x > 0f)
            AddRibbon(now, _lifetime * _coreLifeScale, _coreEdge, _glowAnchor, CoreWidth, Core, _glowTriangles);

        _mesh.Clear();
        _renderer.enabled = _glowTriangles.Count > 0 || _darkTriangles.Count > 0;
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

    // 굴곡 띠: 날 구간 전체(안팎으로 extra만큼 더)를 덮고, 꼬리 쪽에서 안쪽 가장자리가 바깥쪽으로 모인다
    private void AddCrescent(float now, float life, float extra, List<int> triangles)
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
            AddRow(center, sample, rIn, rOut, new Color(1f, 1f, 1f, (1f - age) * _opacity), age, triangles, start, ref rows);
        }
    }

    // 리본 한 겹: 날 구간의 edgeRatio 지점에 width(age)×날 구간 폭으로 붙인다. 나이 들수록 궤적 위치에 따라 굽이친다.
    // anchor 0 = 그 지점을 가운데로 / 1 = 그 지점을 바깥 테두리로 두고 안쪽으로 채운다 (가늘어져도 바깥 테두리는 제자리)
    // stretch: 텍스처 한 장을 이번 궤적의 처음(꼬리, u=0)부터 지금 날 위치(머리, u=1)까지 늘려 입힌다. 아니면 궤적 길이(m)로 반복해 감는다
    private void AddRibbon(float now, float life, float edgeRatio, float anchor, System.Func<float, float> width,
        System.Func<float, Color> color, List<int> triangles, bool stretch = false)
    {
        Vector3 center = transform.position;
        float headLength = _samples.Count > 0 ? Mathf.Max(0.01f, _samples[^1].Length) : 1f;
        int start = _vertices.Count;
        int rows = 0;
        foreach (Sample sample in _samples)
        {
            float age = (now - sample.Time) / life;
            if (age >= 1f)
                continue;
            float span = sample.Outer - sample.Inner;
            float wave = Mathf.PerlinNoise(sample.Length * _wobbleFrequency + _phase, _phase) * 2f - 1f;
            float edge = sample.Inner + span * edgeRatio + wave * _wobbleAmount * span * Mathf.Sqrt(age);
            // 궤적 시작 부분은 폭을 0에서 키운다: 베기 첫 순간 도끼가 거의 제자리일 때 넓은 머리 섬광이 한곳에 쌓여 몸에서 뻗는 막대처럼 보이지 않게
            float grow = Mathf.SmoothStep(0.1f, 1f, sample.Length / StartTaperLength);
            float half = width(age) * span * 0.5f * grow;
            float rOut = edge + half * (1f - anchor);
            float rIn = edge - half * (1f + anchor);
            float u = stretch ? Mathf.Clamp01(sample.Length / headLength) : sample.Length / _textureLength;
            AddRow(center, sample, Mathf.Max(0.05f, rIn), rOut, color(age), u, triangles, start, ref rows);
        }
    }

    private void AddRow(Vector3 center, Sample sample, float rIn, float rOut, Color color, float u, List<int> triangles, int start, ref int rows)
    {
        float a = sample.Angle * Mathf.Deg2Rad;
        var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
        Vector3 up = Vector3.up * sample.Height;
        _vertices.Add(center + up + dir * rOut);
        _vertices.Add(center + up + dir * rIn);
        _colors.Add(color);
        _colors.Add(color);
        _uvs.Add(new Vector2(u, 0f));
        _uvs.Add(new Vector2(u, 1f));
        if (rows > 0)
        {
            int v = start + rows * 2;
            triangles.Add(v - 2); triangles.Add(v - 1); triangles.Add(v);
            triangles.Add(v); triangles.Add(v - 1); triangles.Add(v + 1);
        }

        rows++;
    }

    private void OnDestroy()
    {
        if (_holder != null)
            Destroy(_holder);
        if (_mesh != null)
            Destroy(_mesh);
    }
}
