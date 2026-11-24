using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 광전사 E 소용돌이의 도끼 궤적. 도끼에 붙인 지점(도끼날 바깥 끝·도끼날 안쪽 끝·손잡이)마다 빛나는 줄을 하나씩 남긴다.
/// 줄은 두 겹이다: 넓고 옅게 번지는 빛 + 가운데의 가늘고 밝은 심. 방금 지나간 자리는 밝고, 수명이 다할수록 짙은 색으로 옅어진다.
/// 역동성: 오래된 자리일수록 노이즈로 출렁이고, 번지는 빛은 넓어지며 가장자리가 들쭉날쭉해진다.
/// 머티리얼 텍스처(결 무늬)는 u가 궤적을 따라, v가 폭을 가로지르게 붙는다.
/// 줄은 회전축에서 바깥쪽(수평) 방향으로 폭을 가져, 위에서 내려다보는 카메라에 고리처럼 넓게 보인다.
/// 위치는 캐릭터 위치 기준·월드 방향으로 기록해, 이동해도 궤적이 캐릭터를 따라 원을 그리고 캐릭터 정면이 돌아도 궤적은 같이 돌지 않는다.
/// 빠르게 돌면 프레임 사이 간격이 크므로, 루트의 위쪽 축을 중심으로 각도를 나눠 원호로 메운다.
/// 판정은 하지 않는다 (WhirlwindSkill이 Begin·End·AddBlood를 부른다).
/// </summary>
public class WhirlwindAxeTrail : MonoBehaviour
{
    // 프레임 사이를 원호로 나눌 때 한 칸의 최대 각도와 한 프레임에 나누는 최대 칸 수 (연출 파라미터)
    private const float MaxStepDegrees = 6f;
    private const int MaxStepsPerFrame = 24;
    // 지난 기록에서 이보다 적게 돌았으면 기록하지 않는다: 프레임이 높을 때 기록 수가 MaxSamples를 넘어 궤적이 잘리지 않게
    private const float MinStepDegrees = 1.5f;
    private const int MaxSamples = 384;
    // 이보다 루트 축에 가까운 점은 원호 대신 직선으로 잇고, 폭 방향은 루트의 오른쪽을 쓴다 (판정 여유값)
    private const float MinArcRadius = 0.05f;

    [Serializable]
    private struct Line
    {
        [Tooltip("궤적을 남길 지점 (도끼의 자식)")]
        public Transform Point;
        [Tooltip("번지는 빛의 폭(m)")]
        public float Width;
        [Tooltip("가운데 밝은 심의 폭(m)")]
        public float CoreWidth;
        [Tooltip("지점보다 이만큼 바깥(회전축에서 먼 쪽, m)에 그린다. 줄 사이를 벌리고 도끼보다 넓게 그릴 때 쓴다")]
        public float RadiusOffset;
        [Tooltip("방금 지나간 자리 색 (HDR)")]
        [ColorUsage(true, true)] public Color Head;
        [Tooltip("사라지기 직전 색 (HDR)")]
        [ColorUsage(true, true)] public Color Tail;
    }

    [Tooltip("궤적 줄 (도끼날 바깥 끝·도끼날 안쪽 끝·손잡이)")]
    [SerializeField] private Line[] _lines;
    [Tooltip("궤적 머티리얼 (가산, 정점 색 사용)")]
    [SerializeField] private Material _material;
    [Tooltip("궤적이 남는 시간(초)")]
    [SerializeField] private float _lifetime = 0.35f;
    [Tooltip("번지는 빛의 진하기 (심은 1)")]
    [SerializeField, Range(0f, 1f)] private float _haloAlpha = 0.75f;
    [Tooltip("심의 색: 줄 색에 이만큼 흰빛을 섞는다")]
    [SerializeField, Range(0f, 1f)] private float _coreWhiten = 0.25f;
    [Tooltip("적을 벨 때마다 궤적이 이만큼 밝아진다 (배율에 더함)")]
    [SerializeField] private float _flashPerHit = 0.25f;
    [Tooltip("벤 뒤 밝아진 궤적이 초당 돌아오는 양")]
    [SerializeField] private float _flashDecay = 1.5f;
    [Tooltip("밝아지는 최대치 (배율에 더함)")]
    [SerializeField] private float _maxFlash = 0.6f;

    [Header("역동성")]
    [Tooltip("궤적이 출렁이는 최대 폭(m). 방금 지나간 자리는 도끼에 붙어 있고, 오래될수록 크게 출렁인다")]
    [SerializeField, Min(0f)] private float _turbulence = 0.6f;
    [Tooltip("출렁임의 촘촘함 (궤적 1초 분량에 들어가는 물결 수)")]
    [SerializeField, Min(0f)] private float _turbulenceFrequency = 9f;
    [Tooltip("출렁임 모양이 시간에 따라 바뀌는 빠르기")]
    [SerializeField, Min(0f)] private float _turbulenceEvolve = 2.5f;
    [Tooltip("번지는 빛이 오래될수록 넓어지는 비율 (사라지기 직전 폭 = 폭 × (1 + 이 값))")]
    [SerializeField, Min(0f)] private float _haloSpread = 1.6f;
    [Tooltip("결 무늬가 궤적을 따라 반복되는 빈도 (궤적 1초 분량에 반복되는 수)")]
    [SerializeField, Min(0f)] private float _textureRepeat = 4f;

    [Header("어두운 띠 (대비)")]
    [Tooltip("이웃한 빛나는 줄 사이(한가운데)에 깔리는 어두운 띠 머티리얼 (반투명, 정점 색 사용. 비우면 없다). 빛나는 줄보다 먼저 그린다")]
    [SerializeField] private Material _darkMaterial;
    [SerializeField] private Color _darkColor = new(0.02f, 0f, 0.01f, 0.95f);
    [Tooltip("어두운 띠 폭 = 줄의 번지는 빛 폭 × 이 값")]
    [SerializeField, Min(0f)] private float _darkWidthScale = 1f;

    [Header("공간 굴곡")]
    [Tooltip("궤적 자리의 뒤쪽 화면을 휘게 그리는 머티리얼 (BoneBreaker/VFX/DistortionTrail. 비우면 없다)")]
    [SerializeField] private Material _distortMaterial;
    [Tooltip("휘는 띠 폭 = 줄의 번지는 빛 폭 × 이 값")]
    [SerializeField, Min(0f)] private float _distortWidthScale = 1.4f;

    private readonly List<Vector3> _vertices = new();
    private readonly List<Color> _colors = new();
    private readonly List<Vector2> _uvs = new();
    private readonly List<int> _triangles = new();
    private readonly List<int> _darkTriangles = new();
    private readonly List<int> _distortTriangles = new();

    private Vector3[] _samples;
    private Vector3[] _last;
    private float[] _times;
    private int _head;
    private int _count;
    private float _lastTime;
    private bool _hasLast;
    private bool _active;
    private bool _ready;
    private float _opacity = 1f;
    private float _flash;

    private Mesh _mesh;
    private MeshRenderer _renderer;

    /// <summary>궤적을 그리기 시작한다. opacity는 전체 진하기 배율 (동료가 쓸 때 옅게).</summary>
    public void Begin(float opacity = 1f)
    {
        if (!EnsureSetup())
        {
            return;
        }

        _opacity = Mathf.Clamp01(opacity);
        _active = true;
        _hasLast = false;
        _flash = 0f;
    }

    /// <summary>새로 그리지 않는다. 남은 궤적은 수명대로 사라진다.</summary>
    public void End()
    {
        _active = false;
        _hasLast = false;
    }

    /// <summary>적을 한 번 벨 때마다 부른다: 궤적이 잠깐 밝아진다.</summary>
    public void AddBlood()
    {
        _flash = Mathf.Min(_maxFlash, _flash + _flashPerHit);
    }

    private void OnDisable()
    {
        End();
        _count = 0;
        if (_renderer != null)
        {
            _renderer.enabled = false;
        }
    }

    private void OnDestroy()
    {
        if (_mesh != null)
        {
            Destroy(_mesh);
        }
    }

    // 애니메이션과 몸 회전이 끝난 뒤의 도끼 위치를 쓴다
    private void LateUpdate()
    {
        if (!_ready || (!_active && _count == 0))
        {
            return;
        }

        float now = Time.time;
        _flash = Mathf.Max(0f, _flash - _flashDecay * Time.deltaTime);
        if (_active)
        {
            Capture(now);
        }

        while (_count > 0 && now - _times[Oldest] > _lifetime)
        {
            _count--;
        }

        // 궤적은 캐릭터 위치를 따라가되 방향은 월드에 고정한다 (캐릭터 정면이 돌아도 궤적이 같이 돌지 않게)
        _renderer.transform.rotation = Quaternion.identity;
        Rebuild(now);
    }

    private int Oldest => (_head - _count + MaxSamples) % MaxSamples;

    private bool EnsureSetup()
    {
        if (_ready)
        {
            return true;
        }

        if (_lines == null || _lines.Length == 0 || _material == null)
        {
            return false;
        }

        foreach (Line line in _lines)
        {
            if (line.Point == null)
            {
                Debug.LogWarning($"[WhirlwindAxeTrail] {name}: 궤적 지점이 비어 있어 궤적을 그리지 않습니다.", this);
                return false;
            }
        }

        _samples = new Vector3[MaxSamples * _lines.Length];
        _last = new Vector3[_lines.Length];
        _times = new float[MaxSamples];

        var holder = new GameObject("WhirlwindAxeTrail");
        holder.transform.SetParent(transform, false);
        _mesh = new Mesh { name = "WhirlwindAxeTrail" };
        _mesh.MarkDynamic();
        holder.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer = holder.AddComponent<MeshRenderer>();
        _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        // 서브메시 순서 = 머티리얼 순서: 빛나는 줄, (어두운 띠), (공간 굴곡). 그리는 순서는 머티리얼의 렌더 큐가 정한다
        var materials = new List<Material> { _material };
        _darkSubMesh = _darkMaterial != null ? materials.Count : -1;
        if (_darkMaterial != null)
        {
            materials.Add(_darkMaterial);
        }

        _distortSubMesh = _distortMaterial != null ? materials.Count : -1;
        if (_distortMaterial != null)
        {
            materials.Add(_distortMaterial);
        }

        _renderer.sharedMaterials = materials.ToArray();
        _renderer.enabled = false;
        _ready = true;
        return true;
    }

    private int _darkSubMesh = -1;
    private int _distortSubMesh = -1;

    // 지금 위치를 기록한다. 지난 프레임과 사이가 벌어졌으면 루트 축을 중심으로 원호를 따라 나눠 메운다
    private void Capture(float now)
    {
        int count = _lines.Length;
        int steps = 1;
        if (_hasLast)
        {
            Vector3 first = ToTrailSpace(_lines[0].Point.position);
            float delta = Mathf.Abs(Mathf.DeltaAngle(Angle(_last[0]), Angle(first)));
            if (delta < MinStepDegrees)
            {
                return;
            }

            steps = Mathf.Clamp(Mathf.CeilToInt(delta / MaxStepDegrees), 1, MaxStepsPerFrame);
        }

        for (int step = 1; step <= steps; step++)
        {
            float t = step / (float)steps;
            int slot = _head * count;
            for (int i = 0; i < count; i++)
            {
                Vector3 current = ToTrailSpace(_lines[i].Point.position);
                _samples[slot + i] = _hasLast ? Arc(_last[i], current, t) : current;
            }

            _times[_head] = _hasLast ? Mathf.Lerp(_lastTime, now, t) : now;
            _head = (_head + 1) % MaxSamples;
            _count = Mathf.Min(_count + 1, MaxSamples);
        }

        for (int i = 0; i < count; i++)
        {
            _last[i] = ToTrailSpace(_lines[i].Point.position);
        }

        _lastTime = now;
        _hasLast = true;
    }

    // 기록 공간: 캐릭터 위치 기준, 방향은 월드 (캐릭터 정면이 이동·조준으로 돌아도 궤적이 같이 돌지 않는다)
    private Vector3 ToTrailSpace(Vector3 world)
    {
        return world - transform.position;
    }

    private static float Angle(Vector3 local)
    {
        return Mathf.Atan2(local.z, local.x) * Mathf.Rad2Deg;
    }

    // 루트의 위쪽 축을 중심으로 a에서 b까지 원호(각도·반지름·높이를 각각 보간)를 따라 t만큼 간 점
    private static Vector3 Arc(Vector3 a, Vector3 b, float t)
    {
        float radiusA = new Vector2(a.x, a.z).magnitude;
        float radiusB = new Vector2(b.x, b.z).magnitude;
        if (radiusA < MinArcRadius || radiusB < MinArcRadius)
        {
            return Vector3.Lerp(a, b, t);
        }

        float angleA = Angle(a);
        float angle = (angleA + Mathf.DeltaAngle(angleA, Angle(b)) * t) * Mathf.Deg2Rad;
        float radius = Mathf.Lerp(radiusA, radiusB, t);
        return new Vector3(Mathf.Cos(angle) * radius, Mathf.Lerp(a.y, b.y, t), Mathf.Sin(angle) * radius);
    }

    private void Rebuild(float now)
    {
        _vertices.Clear();
        _colors.Clear();
        _uvs.Clear();
        _triangles.Clear();
        _darkTriangles.Clear();
        _distortTriangles.Clear();

        if (_count >= 2)
        {
            float brightness = 1f + _flash;
            for (int i = 0; i < _lines.Length; i++)
            {
                Line line = _lines[i];
                if (_distortSubMesh >= 0)
                {
                    AddRibbon(now, i, i, line.Width * _distortWidthScale, Color.white, Color.white, 1f, true, _distortTriangles);
                }

                // 어두운 띠는 이웃한 두 줄의 한가운데에 깐다
                if (_darkSubMesh >= 0 && i + 1 < _lines.Length)
                {
                    float width = (line.Width + _lines[i + 1].Width) * 0.5f * _darkWidthScale;
                    AddRibbon(now, i, i + 1, width, _darkColor, _darkColor, 1f, true, _darkTriangles);
                }

                AddRibbon(now, i, i, line.Width, line.Head, line.Tail, _haloAlpha * brightness, true, _triangles);
                var coreHead = Color.Lerp(line.Head, Color.white * Mathf.Max(1f, line.Head.maxColorComponent), _coreWhiten);
                AddRibbon(now, i, i, line.CoreWidth, coreHead, line.Tail, brightness, false, _triangles);
            }
        }

        _mesh.Clear();
        bool visible = _triangles.Count > 0;
        _renderer.enabled = visible;
        if (!visible)
        {
            return;
        }

        _mesh.SetVertices(_vertices);
        _mesh.SetColors(_colors);
        _mesh.SetUVs(0, _uvs);
        _mesh.subMeshCount = _renderer.sharedMaterials.Length;
        _mesh.SetTriangles(_triangles, 0, false);
        if (_darkSubMesh >= 0)
        {
            _mesh.SetTriangles(_darkTriangles, _darkSubMesh, false);
        }

        if (_distortSubMesh >= 0)
        {
            _mesh.SetTriangles(_distortTriangles, _distortSubMesh, false);
        }

        _mesh.RecalculateBounds();
    }

    // 한 줄(lineA)이 지나간 자리, 또는 두 줄(lineA·lineB)의 한가운데를 따라 수평 바깥 방향으로 width 폭의 띠를 더한다.
    // 가로로 세 줄(가장자리·가운데·가장자리)의 정점을 두어 가운데만 진하고 가장자리는 투명하게 번지게 한다.
    // 오래된 자리일수록 노이즈로 출렁이고(같은 줄의 띠끼리 같이 움직인다), 번지는 띠는 넓어지며 가장자리가 들쭉날쭉해진다.
    // UV의 u는 그 자리가 기록된 시각을 따라가 결 무늬가 궤적에 붙어 흘러간다
    private void AddRibbon(float now, int lineA, int lineB, float width, Color head, Color tail, float alpha, bool halo,
                           List<int> triangles)
    {
        if (width <= 0f)
        {
            return;
        }

        int start = _vertices.Count;
        float seed = (lineA + lineB) * 0.5f * 17.31f;
        for (int n = 0; n < _count; n++)
        {
            int index = (Oldest + n) % MaxSamples;
            float sampleTime = _times[index];
            float age = Mathf.Clamp01((now - sampleTime) / _lifetime);
            Vector3 center = LineCenter(index, lineA, now, age, out Vector3 outward);
            if (lineB != lineA)
            {
                center = (center + LineCenter(index, lineB, now, age, out _)) * 0.5f;
            }

            float half = width * 0.5f;
            if (halo)
            {
                float wave = sampleTime * _turbulenceFrequency;
                float ragged = Mathf.Lerp(0.7f, 1.3f, Mathf.PerlinNoise(wave * 2.3f, seed + 3.1f + now * _turbulenceEvolve));
                half *= (1f + age * _haloSpread) * ragged;
            }

            float fade = (1f - age) * (1f - age) * _opacity * alpha;
            var color = Color.Lerp(head, tail, age);
            Color edge = color;
            color.a = Mathf.Clamp01(color.a * fade);
            edge.a = 0f;

            float u = sampleTime * _textureRepeat + seed;
            _vertices.Add(center - outward * half);
            _vertices.Add(center);
            _vertices.Add(center + outward * half);
            _colors.Add(edge);
            _colors.Add(color);
            _colors.Add(edge);
            _uvs.Add(new Vector2(u, 0f));
            _uvs.Add(new Vector2(u, 0.5f));
            _uvs.Add(new Vector2(u, 1f));

            if (n == 0)
            {
                continue;
            }

            int v = start + n * 3;
            for (int k = 0; k < 2; k++)
            {
                int a = v - 3 + k;
                int b = v + k;
                triangles.Add(a);
                triangles.Add(a + 1);
                triangles.Add(b);
                triangles.Add(b);
                triangles.Add(a + 1);
                triangles.Add(b + 1);
            }
        }
    }

    // 한 줄의 기록 위치: 줄의 바깥 밀기(RadiusOffset)와 출렁임을 더한 자리. outward는 회전축에서 바깥(수평) 방향
    private Vector3 LineCenter(int index, int line, float now, float age, out Vector3 outward)
    {
        Vector3 center = _samples[index * _lines.Length + line];
        outward = new Vector3(center.x, 0f, center.z);
        outward = outward.sqrMagnitude > MinArcRadius * MinArcRadius ? outward.normalized : Vector3.right;
        center += outward * _lines[line].RadiusOffset;

        float seed = line * 17.31f;
        float wave = _times[index] * _turbulenceFrequency;
        float evolve = now * _turbulenceEvolve;
        float sway = _turbulence * Mathf.Pow(age, 0.7f);
        float radial = (Mathf.PerlinNoise(wave, seed + evolve) - 0.5f) * 2f;
        float lift = (Mathf.PerlinNoise(seed + 7.7f + evolve, wave) - 0.5f) * 2f;
        return center + outward * (radial * sway) + Vector3.up * (lift * sway * 0.6f);
    }
}
