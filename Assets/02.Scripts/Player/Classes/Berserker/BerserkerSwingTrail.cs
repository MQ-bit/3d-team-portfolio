using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 광전사 도끼 베기 잔상. 평타는 매 프레임 이어 그리는 리본(BladeRibbon)으로, 대지 베기는 미리 구운 궤적(BakedSweepData)이 있으면 그걸 재생한다.
/// 도끼날에 단 TrailRenderer는 직접 켜지 않고 날 중심 위치와 재질을 얻는 용도로만 쓴다.
/// </summary>
public sealed class BerserkerSwingTrail
{
    // 대지 베기 궤적: 휘두름 윈도우(타격 시각 기준 앞뒤)와 잔상 수명. 굽기 도구(BerserkerHeavySweepBaker)도 같은 값으로 굽는다.
    public const float HeavyLead = 0.24f;
    public const float HeavyTail = 0.06f;
    public const float HeavyLifetime = 0.45f;

    // 리본이 덮는 띠의 양 끝 (날 중심 기준 날 로컬 오프셋). 도끼 머리(날)가 손잡이를 따라 차지하는 구간(로컬 y 0.48~1.25)만큼 남긴다.
    // 대지 베기는 세로로 내려찍어 위에서 보는 카메라에는 띠가 옆면으로 보여 가늘어지므로, 날 두께 방향(z)으로도 벌려 굵게 보이게 한다
    public static readonly Vector3 BasicBandInner = new Vector3(0f, -0.47f, 0f);
    public static readonly Vector3 BasicBandOuter = new Vector3(0f, 0.30f, 0f);
    public static readonly Vector3 HeavyBandInner = new Vector3(0f, -0.47f, -0.3f);
    public static readonly Vector3 HeavyBandOuter = new Vector3(0f, 0.30f, 0.3f);
    // 3타(마무리 회전 베기)는 띠를 날 바깥·손잡이 쪽으로 더 벌려 1·2타보다 굵게 보이게 한다 (약 1.4배)
    public static readonly Vector3 FinisherBandInner = new Vector3(0f, -0.62f, 0f);
    public static readonly Vector3 FinisherBandOuter = new Vector3(0f, 0.45f, 0f);

    private const float ComboLifetime = 0.3f;
    private const float FinisherLifetime = 0.42f;

    // 띠 양 끝이 사라지는 시점 (수명 대비). 가운데는 수명 끝까지 남아 꼬리처럼 길게 보인다
    private const float EdgeLifeRatio = 0.6f;

    private readonly Transform _owner;
    private readonly TrailRenderer _source;
    private readonly Vector3 _anchor;   // 날 중심의 로컬 위치(프리팹 기본값)
    private readonly BakedSweepData _heavySweep;
    private readonly Gradient _color = CreateGradient();
    private readonly Gradient _finisherColor = CreateFinisherGradient();
    private Gradient _current;
    private BladeRibbon _ribbon;
    private BakedSweepPlayer _baked;
    private bool _active;
    private bool _useBaked;
    private float _from;
    private float _hit;
    private float _until;

    public BerserkerSwingTrail(Transform owner, TrailRenderer[] axeTrails, BakedSweepData heavySweep)
    {
        _owner = owner;
        _heavySweep = heavySweep;
        _source = axeTrails != null && axeTrails.Length > 0 ? axeTrails[0] : null;
        if (_source != null)
            _anchor = _source.transform.localPosition;
    }

    /// <summary>궤적 재질. 날 TrailRenderer가 없으면 null이고 그땐 아무것도 그리지 않는다.</summary>
    public Material Material => _source != null ? _source.sharedMaterial : null;

    /// <summary>날 중심(손잡이 쪽 x 오프셋 제외)의 월드 위치. TrailRenderer가 없으면 false.</summary>
    public bool TryGetBladeCenter(out Vector3 point)
    {
        point = default;
        if (_source == null)
            return false;

        Vector3 center = _anchor;
        center.x = 0f;
        point = _source.transform.parent.TransformPoint(center);
        return true;
    }

    /// <summary>베기 잔상 색: 광전사 색(빨강과 주황 사이)으로, 밝은 주황빛 중심에서 붉은 주황, 검붉은색으로 식는다. 굽기 도구도 같은 색으로 굽는다.</summary>
    public static Gradient CreateGradient()
    {
        var gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.72f, 0.45f), 0f),
                new GradientColorKey(new Color(1f, 0.36f, 0.1f), 0.3f),
                new GradientColorKey(new Color(0.65f, 0.12f, 0.03f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0.95f, 0f),
                new GradientAlphaKey(0.7f, 0.3f),
                new GradientAlphaKey(0.3f, 0.7f),
                new GradientAlphaKey(0f, 1f)
            });
        return gradient;
    }

    /// <summary>3타 잔상 색: 같은 광전사 색이지만 중심이 더 희고 밝게 빛나고, 진하게 오래 남는다.</summary>
    public static Gradient CreateFinisherGradient()
    {
        var gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.93f, 0.78f), 0f),
                new GradientColorKey(new Color(1f, 0.5f, 0.16f), 0.3f),
                new GradientColorKey(new Color(0.75f, 0.16f, 0.04f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.85f, 0.3f),
                new GradientAlphaKey(0.4f, 0.7f),
                new GradientAlphaKey(0f, 1f)
            });
        return gradient;
    }

    /// <summary>새 휘두름을 시작한다. 이전 잔상은 지워 두 공격 사이에 선이 이어지지 않게 한다. from~until 사이에만 그린다. speed는 모션 속도 배율(구운 궤적에만 쓴다).</summary>
    public void Begin(float from, float hit, float until, bool heavy, int swingIndex, float speed = 1f)
    {
        Stop();
        _from = from;
        _hit = hit;
        _until = until;
        _active = true;
        _useBaked = heavy && _heavySweep != null && Material != null;
        if (_useBaked)
        {
            // 구운 궤적은 휘두름 시작(지금)을 0초로 굽혀 있다
            _baked ??= new BakedSweepPlayer(_owner, _heavySweep, Material);
            _baked.Play(Time.time, speed);
        }
        else if (_source != null)
        {
            _ribbon ??= new BladeRibbon(_owner, _source, _anchor);
            bool finisher = !heavy && swingIndex == 2;
            _ribbon.SetLifetime(heavy ? HeavyLifetime : (finisher ? FinisherLifetime : ComboLifetime));
            if (heavy) _ribbon.SetBand(HeavyBandInner, HeavyBandOuter);
            else if (finisher) _ribbon.SetBand(FinisherBandInner, FinisherBandOuter);
            else _ribbon.SetBand(BasicBandInner, BasicBandOuter);
            _current = finisher ? _finisherColor : _color;
        }
    }

    public void Stop()
    {
        _active = false;
        _useBaked = false;
        _baked?.Stop();
        _ribbon?.Clear();
    }

    /// <summary>Animator가 이번 프레임의 날 위치를 갱신한 뒤(LateUpdate) 부른다.</summary>
    public void Tick(float now)
    {
        if (_useBaked)
            _baked.Update(now);
        else
            _ribbon?.Update(_active && now >= _from && now < _until, now, _current ?? _color, _from, _hit, _until);
    }

    public void Dispose()
    {
        _ribbon?.Dispose();
        _baked?.Dispose();
    }

    // 날의 안쪽·바깥쪽을 매 프레임 함께 기록해 두 줄 대신 한 장의 면을 만든다.
    public sealed class BladeRibbon
    {
        private const int Capacity = 192;
        private float _lifetime = 0.22f;
        private Vector3 _bandInner = BasicBandInner;
        private Vector3 _bandOuter = BasicBandOuter;
        private readonly float[] _strengths = new float[Capacity];
        private bool _hasPose;
        private Vector3 _previousPosition;
        private Quaternion _previousRotation;
        private Vector3 _previousScale;
        private float _previousTime;
        private readonly Vector3[] _inner = new Vector3[Capacity];
        private readonly Vector3[] _outer = new Vector3[Capacity];
        private readonly float[] _times = new float[Capacity];
        private readonly List<Vector3> _vertices = new(Capacity * 3);
        private readonly List<Color> _colors = new(Capacity * 3);
        private readonly List<Vector2> _uvs = new(Capacity * 3);
        private readonly List<int> _triangles = new((Capacity - 1) * 12);
        private readonly Transform _blade;
        private readonly Vector3 _anchor;
        private readonly GameObject _object;
        private readonly Mesh _mesh;
        private int _count;

        public BladeRibbon(Transform owner, TrailRenderer source, Vector3 anchor)
        {
            _blade = source.transform.parent;
            // 기존 양쪽 끝 중 하나의 위치를 중앙으로 옮겨 날 중심을 기준으로 삼는다.
            _anchor = new Vector3(0f, anchor.y, anchor.z);
            _object = new GameObject("AxeBladeRibbon");
            _object.transform.SetParent(owner, false);
            _mesh = new Mesh { name = "Axe blade sweep" };
            _mesh.MarkDynamic();
            _object.AddComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer renderer = _object.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = source.sharedMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        /// <summary>지금 그려진 리본 메시 (굽기 도구가 프레임마다 복사한다)</summary>
        public Mesh Mesh => _mesh;

        public void Clear()
        {
            _count = 0;
            _hasPose = false;
            _mesh.Clear();
        }

        public void SetLifetime(float lifetime)
        {
            _lifetime = lifetime;
        }

        /// <summary>리본 띠의 양 끝 (날 중심 기준 날 로컬 오프셋). 벌릴수록 궤적이 굵어진다.</summary>
        public void SetBand(Vector3 inner, Vector3 outer)
        {
            _bandInner = inner;
            _bandOuter = outer;
        }

        public void Update(bool emitting, float now, Gradient gradient, float from, float hit, float until)
        {
            int expired = 0;
            while (expired < _count && now - _times[expired] >= _lifetime)
                expired++;
            if (expired > 0)
            {
                _count -= expired;
                System.Array.Copy(_inner, expired, _inner, 0, _count);
                System.Array.Copy(_outer, expired, _outer, 0, _count);
                System.Array.Copy(_times, expired, _times, 0, _count);
                System.Array.Copy(_strengths, expired, _strengths, 0, _count);
            }

            if (emitting)
            {
                Vector3 position = _blade.position;
                Quaternion rotation = _blade.rotation;
                Vector3 scale = _blade.lossyScale;
                int steps = _hasPose
                    ? Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(
                        Quaternion.Angle(_previousRotation, rotation) / 8f,
                        Vector3.Distance(_previousPosition, position) / 0.1f)), 1, 8)
                    : 1;
                for (int step = 1; step <= steps; step++)
                {
                    float t = (float)step / steps;
                    Vector3 samplePosition = _hasPose ? Vector3.Lerp(_previousPosition, position, t) : position;
                    Quaternion sampleRotation = _hasPose ? Quaternion.Slerp(_previousRotation, rotation, t) : rotation;
                    Vector3 sampleScale = _hasPose ? Vector3.Lerp(_previousScale, scale, t) : scale;
                    float sampleTime = _hasPose ? Mathf.Lerp(_previousTime, now, t) : now;
                    Vector3 inner = samplePosition + sampleRotation * Vector3.Scale(_anchor + _bandInner, sampleScale);
                    Vector3 outer = samplePosition + sampleRotation * Vector3.Scale(_anchor + _bandOuter, sampleScale);
                    if (_count > 0 && (outer - _outer[_count - 1]).sqrMagnitude < 0.0001f)
                        continue;
                    if (_count == Capacity)
                    {
                        // 고주사율에서도 새 궤적이 끊기지 않도록 가장 오래된 점부터 비운다.
                        System.Array.Copy(_inner, 1, _inner, 0, Capacity - 1);
                        System.Array.Copy(_outer, 1, _outer, 0, Capacity - 1);
                        System.Array.Copy(_times, 1, _times, 0, Capacity - 1);
                        System.Array.Copy(_strengths, 1, _strengths, 0, Capacity - 1);
                        _count--;
                    }
                    float pulse = sampleTime <= hit
                        ? Mathf.InverseLerp(from, hit, sampleTime)
                        : 1f - Mathf.InverseLerp(hit, until, sampleTime);
                    _strengths[_count] = Mathf.Lerp(0.2f, 1f, Mathf.SmoothStep(0f, 1f, pulse));
                    _inner[_count] = inner;
                    _outer[_count] = outer;
                    _times[_count++] = sampleTime;
                }
                _previousPosition = position;
                _previousRotation = rotation;
                _previousScale = scale;
                _previousTime = now;
                _hasPose = true;
            }
            else
            {
                _hasPose = false;
            }

            _vertices.Clear();
            _colors.Clear();
            _uvs.Clear();
            _triangles.Clear();
            // 한 줄에 점 셋(안쪽 끝·가운데·바깥쪽 끝). 양 끝은 빨리 좁아지며 사라지고 가운데는 더 오래 남아, 뒤로 갈수록 가운데만 길게 남는 꼬리 모양이 된다
            for (int i = 0; i < _count; i++)
            {
                float age = Mathf.Clamp01((now - _times[i]) / _lifetime);
                Vector3 center = (_inner[i] + _outer[i]) * 0.5f;
                // 막 그은 쪽은 날 길이만큼 굵게 두고, 꼬리 쪽으로 갈수록 양 끝이 급하게 모여 사라진다
                float edgeAge = Mathf.Clamp01(age / EdgeLifeRatio);
                float taper = 1f - edgeAge * edgeAge;
                _vertices.Add(_object.transform.InverseTransformPoint(Vector3.Lerp(center, _inner[i], taper)));
                _vertices.Add(_object.transform.InverseTransformPoint(center));
                _vertices.Add(_object.transform.InverseTransformPoint(Vector3.Lerp(center, _outer[i], taper)));
                Color color = gradient.Evaluate(age);
                color.a *= _strengths[i];
                Color edge = color;
                edge.a *= 1f - edgeAge * edgeAge;
                _colors.Add(edge);
                _colors.Add(color);
                _colors.Add(edge);
                _uvs.Add(new Vector2(age, 0f));
                _uvs.Add(new Vector2(age, 0.5f));
                _uvs.Add(new Vector2(age, 1f));
                if (i == 0)
                    continue;
                int v = i * 3;
                // 앞 줄(v-3, v-2, v-1)과 이번 줄(v, v+1, v+2)을 안쪽 띠·바깥쪽 띠 두 장으로 잇는다
                _triangles.Add(v - 3); _triangles.Add(v - 2); _triangles.Add(v);
                _triangles.Add(v); _triangles.Add(v - 2); _triangles.Add(v + 1);
                _triangles.Add(v - 2); _triangles.Add(v - 1); _triangles.Add(v + 1);
                _triangles.Add(v + 1); _triangles.Add(v - 1); _triangles.Add(v + 2);
            }
            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_colors);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetTriangles(_triangles, 0);
            _mesh.RecalculateBounds();
        }

        public void Dispose()
        {
            // 굽기 도구는 에디터(재생 중이 아님)에서 쓰므로 Destroy가 안 된다
            if (Application.isPlaying)
            {
                Object.Destroy(_mesh);
                Object.Destroy(_object);
            }
            else
            {
                Object.DestroyImmediate(_mesh);
                Object.DestroyImmediate(_object);
            }
        }
    }
}
