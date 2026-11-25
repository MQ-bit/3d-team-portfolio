using UnityEngine;

/// <summary>
/// 지직거리는 전기 줄기. LineRenderer 여러 개의 꺾인 경로를 짧은 간격으로 새로 그리고 켜고 끄며 번쩍이게 한다.
/// Ground: 이 오브젝트의 XZ 평면(바닥) 위 원 안에서 원을 따라 흐르는 줄기 (자기장 결). Body: 세로 원기둥 표면을 감싸는 줄기 (감전).
/// 줄기는 이 오브젝트의 로컬 공간에 그려지므로 경사면에 맞춰 기울이거나 대상을 따라다니게 하려면 이 오브젝트를 옮긴다.
/// </summary>
public sealed class ElectricArcs : MonoBehaviour
{
    private enum ArcShape
    {
        Ground = 0,
        Body = 1
    }

    [SerializeField] private ArcShape _shape;
    [SerializeField] private Material _material;
    [SerializeField, Min(1)] private int _count = 6;
    [SerializeField, Min(3)] private int _segments = 10;
    [Tooltip("Ground: 원 반경 / Body: 원기둥 반경 (m)")]
    [SerializeField, Min(0.01f)] private float _radius = 1f;
    [Tooltip("Ground: 줄기가 바닥에서 뜨는 최대 높이 / Body: 원기둥 높이 (m)")]
    [SerializeField, Min(0f)] private float _height = 0.3f;
    [Tooltip("꺾임 정도 (반경 대비가 아니라 m)")]
    [SerializeField, Min(0f)] private float _jitter = 0.12f;
    [Tooltip("한 줄기가 원을 따라 도는 각도 범위 (도)")]
    [SerializeField] private Vector2 _sweepDegrees = new(25f, 70f);
    [Tooltip("한 줄기를 다시 그리는 간격 범위 (초)")]
    [SerializeField] private Vector2 _flickerSeconds = new(0.04f, 0.1f);
    [Tooltip("다시 그릴 때 켜져 있을 확률")]
    [SerializeField, Range(0f, 1f)] private float _onChance = 0.7f;
    [SerializeField, Min(0f)] private float _width = 0.05f;
    [SerializeField, ColorUsage(true, true)] private Color _color = new(1.6f, 0.9f, 3f, 1f);

    private LineRenderer[] _lines;
    private float[] _nextFlicker;
    private Vector3[] _points;

    /// <summary>0이면 안 보이고 1이면 원래 밝기·굵기. 켜고 끌 때 부드럽게 바꾼다.</summary>
    public float Intensity { get; set; } = 1f;

    public void SetSize(float radius, float height)
    {
        _radius = Mathf.Max(0.01f, radius);
        _height = Mathf.Max(0f, height);
    }

    private void Awake()
    {
        _points = new Vector3[_segments];
        _lines = new LineRenderer[_count];
        _nextFlicker = new float[_count];
        for (int i = 0; i < _count; i++)
        {
            var go = new GameObject("Arc " + i);
            go.transform.SetParent(transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.sharedMaterial = _material;
            line.positionCount = _segments;
            line.textureMode = LineTextureMode.Stretch;
            line.numCapVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0.2f));
            line.enabled = false;
            _lines[i] = line;
        }
    }

    private void Update()
    {
        float now = Time.time;
        for (int i = 0; i < _lines.Length; i++)
        {
            LineRenderer line = _lines[i];
            if (now >= _nextFlicker[i])
            {
                _nextFlicker[i] = now + Random.Range(_flickerSeconds.x, _flickerSeconds.y);
                line.enabled = Intensity > 0.01f && Random.value < _onChance;
                if (line.enabled) Redraw(line);
            }

            if (!line.enabled) continue;
            // 켜져 있는 동안에도 밝기가 떨려 지직거린다
            float flicker = Intensity * Random.Range(0.55f, 1f);
            Color color = _color;
            color.a *= flicker;
            line.startColor = line.endColor = color;
            line.widthMultiplier = _width * Mathf.Lerp(0.4f, 1f, Intensity);
        }
    }

    private void Redraw(LineRenderer line)
    {
        float sweep = Random.Range(_sweepDegrees.x, _sweepDegrees.y) * Mathf.Deg2Rad * (Random.value < 0.5f ? -1f : 1f);
        float start = Random.value * Mathf.PI * 2f;
        int last = _points.Length - 1;
        if (_shape == ArcShape.Ground)
        {
            // 원 안의 한 반경을 따라 휘어 흐르는 줄기. 일부는 바깥으로 뻗어 나가 중심과 테두리를 잇는다
            float ring = _radius * Mathf.Sqrt(Random.Range(0.08f, 1f));
            float radial = Random.value < 0.3f ? Random.Range(-0.5f, 0.5f) * _radius : 0f;
            float lift = Random.Range(0.2f, 1f) * _height;
            for (int p = 0; p <= last; p++)
            {
                float t = (float)p / last;
                float angle = start + sweep * t;
                float r = Mathf.Clamp(ring + radial * t, 0.05f, _radius);
                float arch = Mathf.Sin(t * Mathf.PI);
                var point = new Vector3(Mathf.Cos(angle) * r, 0.04f + lift * arch, Mathf.Sin(angle) * r);
                if (p > 0 && p < last) point += Vector3.Scale(Random.insideUnitSphere, new Vector3(1f, 0.5f, 1f)) * _jitter;
                point.y = Mathf.Max(0.03f, point.y);
                _points[p] = point;
            }
        }
        else
        {
            // 몸을 비스듬히 감아 도는 줄기: 아래쪽 한 점에서 옆 위쪽 한 점까지
            float from = Random.Range(0.05f, 0.7f) * _height;
            float to = Mathf.Clamp(from + Random.Range(-0.4f, 0.6f) * _height, 0.05f * _height, _height);
            for (int p = 0; p <= last; p++)
            {
                float t = (float)p / last;
                float angle = start + sweep * t;
                float r = _radius * (1f + 0.15f * Mathf.Sin(t * Mathf.PI));
                var point = new Vector3(Mathf.Cos(angle) * r, Mathf.Lerp(from, to, t), Mathf.Sin(angle) * r);
                if (p > 0 && p < last) point += Random.insideUnitSphere * _jitter;
                _points[p] = point;
            }
        }

        line.SetPositions(_points);
    }
}
