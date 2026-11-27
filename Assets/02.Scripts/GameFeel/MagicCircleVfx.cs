using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 시전 준비 마법진. 바닥 데칼(DecalProjector)로 그려 바닥 높이와 상관없이 Z-파이팅 없이 붙는다.
/// Begin으로 시작하면 drawSeconds 동안 문양이 중심부터 디졸브로 드러나며 그려지고, 따라갈 대상(시전자) 발밑을 따라다니며 천천히 돈다.
/// Vanish로 끝내면 문양 선 위의 점들에서 입자가 떠올라 흩어지고, 데칼은 빠르게 디졸브되어 사라진다.
/// 취소(aborted)일 때는 더 빠르고 어둡게 흩어진다. 다 끝나면 스스로 삭제된다.
/// 디졸브는 데칼 셰이더를 고치지 않고 처리한다: 디졸브 셰이더로 RenderTexture에 그린 결과를 데칼 머티리얼의 Base_Map으로 쓴다.
/// 프리팹 조건: 자식 DecalProjector(아래를 향하게 눕힘), 흩어지는 입자용 World 공간 ParticleSystem(방출 0), 문양 텍스처는 Read/Write 켬.
/// </summary>
public class MagicCircleVfx : MonoBehaviour
{
    private static readonly int BaseMapId = Shader.PropertyToID("Base_Map");
    private static readonly int ProgressId = Shader.PropertyToID("_Progress");
    private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
    private const int TextureSize = 512;
    // 문양에서 입자를 뿌릴 점을 고를 때 이 알파 이상인 픽셀만 쓴다
    private const float PointAlpha = 0.6f;
    private const int MaxPoints = 1500;

    [SerializeField] private DecalProjector _projector;
    [Tooltip("문양(알파)과 노이즈가 들어간 디졸브 머티리얼 (VFX_MagicCircleDissolve). 인스턴스로 복사해 쓴다")]
    [SerializeField] private Material _dissolveMaterial;
    [Tooltip("문양 텍스처. 흩어질 때 입자를 뿌릴 선 위치를 여기서 뽑는다 (Read/Write 필요)")]
    [SerializeField] private Texture2D _pattern;
    [SerializeField] private ParticleSystem _particles;
    [Tooltip("마법진 지름(m)")]
    [SerializeField] private float _size = 3.2f;
    [Tooltip("초당 회전 각도(도)")]
    [SerializeField] private float _spinSpeed = 35f;
    [SerializeField] private float _vanishSeconds = 0.28f;
    [SerializeField] private float _abortVanishSeconds = 0.18f;
    [SerializeField] private int _burstCount = 220;
    [SerializeField] private int _abortBurstCount = 140;
    [SerializeField] private Color _burstColor = new(0.78f, 0.45f, 1f, 1f);
    [SerializeField] private Color _abortBurstColor = new(0.32f, 0.08f, 0.48f, 1f);

    [Header("빠른 준비 (영창 시간이 줄었을 때)")]
    [Tooltip("준비가 빨라진 비율(기본 ÷ 이번)에서 1을 뺀 값에 곱해 회전을 빠르게 한다. 1.43배 빠르면 1 + 0.43 × 이 값 배로 돈다")]
    [SerializeField] private float _hasteSpinGain = 6f;
    [Tooltip("빨라진 준비 동안 테두리를 따라 초당 피어오르는 빛 입자 수")]
    [SerializeField] private float _rimRate = 120f;
    [SerializeField] private Color _rimColor = new(0.92f, 0.7f, 1f, 1f);

    private static readonly Dictionary<Texture2D, Vector2[]> PointCache = new();

    private Material _dissolve;
    private Material _decal;
    private RenderTexture _target;
    private Transform _follow;
    private float _drawSeconds;
    private float _elapsed;
    private float _yaw;
    private float _progress;
    private float _opacity = 1f;
    private float _vanishFrom;
    private float _vanishTime = -1f;
    private float _vanishDuration;
    private float _destroyAt = -1f;
    private bool _hasted;
    private float _rimDebt;

    /// <summary>follow 발밑에서 drawSeconds 동안 마법진을 그리기 시작한다.</summary>
    public void Begin(Transform follow, float drawSeconds)
    {
        Begin(follow, drawSeconds, _size);
    }

    /// <summary>지름 size(m)로 그린다 (마력 폭풍처럼 판정 범위를 바닥에 보여 줄 때).</summary>
    public void Begin(Transform follow, float drawSeconds, float size)
    {
        _size = size;
        _follow = follow;
        _drawSeconds = Mathf.Max(0.01f, drawSeconds);
        _yaw = Random.Range(0f, 360f);
        _target = new RenderTexture(TextureSize, TextureSize, 0, RenderTextureFormat.ARGB32);
        _dissolve = new Material(_dissolveMaterial);
        _decal = new Material(_projector.material);
        _decal.SetTexture(BaseMapId, _target);
        _projector.material = _decal;
        _projector.pivot = Vector3.zero;
        _projector.size = new Vector3(_size, _size, _projector.size.z);
        Place();
        Draw();
    }

    /// <summary>
    /// 준비가 빨라진 비율(기본 준비 시간 ÷ 이번 준비 시간). 1보다 크면 마법진이 그만큼 더 빨리 돌고, 그리는 동안 테두리를 따라 빛 입자가 감돈다.
    /// </summary>
    public void SetHaste(float haste)
    {
        if (haste <= 1.01f)
        {
            return;
        }

        _hasted = true;
        _spinSpeed *= 1f + (haste - 1f) * _hasteSpinGain;
    }

    /// <summary>마법진을 거둔다. 선 위에서 입자가 흩어지고 데칼은 디졸브로 사라진다.</summary>
    public void Vanish(bool aborted)
    {
        if (_vanishTime >= 0f)
        {
            return;
        }

        Place();
        _follow = null;
        _vanishTime = 0f;
        _vanishFrom = _progress;
        _vanishDuration = aborted ? _abortVanishSeconds : _vanishSeconds;
        Burst(aborted ? _abortBurstCount : _burstCount, aborted ? _abortBurstColor : _burstColor, aborted);
        _destroyAt = _vanishDuration + (_particles != null ? _particles.main.startLifetime.constantMax : 0f) + 0.1f;
    }

    private void Update()
    {
        _yaw += _spinSpeed * Time.deltaTime;
        if (_vanishTime < 0f)
        {
            _elapsed += Time.deltaTime;
            // 처음엔 빠르게, 끝에서 천천히 다 그려진다
            float t = Mathf.Clamp01(_elapsed / _drawSeconds);
            _progress = 1f - (1f - t) * (1f - t);
            Place();
            EmitRim();
        }
        else
        {
            _vanishTime += Time.deltaTime;
            float t = Mathf.Clamp01(_vanishTime / _vanishDuration);
            _progress = _vanishFrom * (1f - t);
            _opacity = 1f - t * t;
            if (_vanishTime >= _destroyAt)
            {
                Destroy(gameObject);
                return;
            }
        }

        transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
        Draw();
    }

    private void OnDestroy()
    {
        if (_target != null)
        {
            _target.Release();
            Destroy(_target);
        }

        Destroy(_dissolve);
        Destroy(_decal);
    }

    private void Place()
    {
        if (_follow != null)
        {
            transform.position = _follow.position;
        }
    }

    private void Draw()
    {
        if (_dissolve == null)
        {
            return;
        }

        _dissolve.SetFloat(ProgressId, _progress);
        _dissolve.SetFloat(OpacityId, _opacity);
        Graphics.Blit(_pattern, _target, _dissolve);
        _projector.enabled = _progress > 0.001f && _opacity > 0.001f;
    }

    // 빨라진 준비: 테두리 위에서 회전 방향으로 스치며 떠오르는 빛 입자 (그려진 만큼만)
    private void EmitRim()
    {
        if (!_hasted || _particles == null)
        {
            return;
        }

        _rimDebt += _rimRate * Time.deltaTime;
        int count = (int)_rimDebt;
        _rimDebt -= count;
        float radius = _size * 0.5f * Mathf.Lerp(0.6f, 0.98f, _progress);
        var emit = new ParticleSystem.EmitParams { startColor = _rimColor, applyShapeToPosition = false };
        float tangentSpeed = _spinSpeed * Mathf.Deg2Rad * radius;
        for (int i = 0; i < count; i++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            // 위에서 볼 때 yaw가 늘면 시계 방향으로 돈다: 접선도 같은 방향
            var tangent = new Vector3(outward.z, 0f, -outward.x);
            emit.position = transform.position + outward * radius + Vector3.up * 0.05f;
            emit.velocity = Vector3.up * Random.Range(0.6f, 1.6f) + tangent * (tangentSpeed * Random.Range(0.3f, 0.6f));
            emit.startSize = Random.Range(0.05f, 0.11f);
            _particles.Emit(emit, 1);
        }
    }

    // 문양 선 위의 점에서 입자를 띄운다: 위로 떠오르며 바깥으로 퍼진다
    private void Burst(int count, Color color, bool aborted)
    {
        if (_particles == null)
        {
            return;
        }

        Vector2[] points = GetPoints(_pattern);
        if (points.Length == 0)
        {
            return;
        }

        Transform decal = _projector.transform;
        var emit = new ParticleSystem.EmitParams { startColor = color, applyShapeToPosition = false };
        float speed = aborted ? 1.4f : 1f;
        for (int i = 0; i < count; i++)
        {
            Vector2 uv = points[Random.Range(0, points.Length)];
            Vector3 local = new((uv.x - 0.5f) * _size, (uv.y - 0.5f) * _size, 0f);
            Vector3 position = decal.TransformPoint(local);
            position.y = transform.position.y + 0.05f;
            Vector3 outward = position - transform.position;
            outward.y = 0f;
            emit.position = position;
            emit.velocity = (Vector3.up * Random.Range(1.2f, 3f) + outward.normalized * Random.Range(0.3f, 1.4f)) * speed;
            emit.startSize = Random.Range(0.05f, 0.14f);
            _particles.Emit(emit, 1);
        }
    }

    // 문양에서 진한 픽셀의 UV를 골라 둔다 (텍스처마다 한 번)
    private static Vector2[] GetPoints(Texture2D pattern)
    {
        if (pattern == null)
        {
            return System.Array.Empty<Vector2>();
        }

        if (PointCache.TryGetValue(pattern, out Vector2[] cached))
        {
            return cached;
        }

        var points = new List<Vector2>();
        if (pattern.isReadable)
        {
            Color32[] pixels = pattern.GetPixels32();
            int width = pattern.width;
            int height = pattern.height;
            byte threshold = (byte)(PointAlpha * 255f);
            for (int y = 0; y < height; y += 2)
            {
                for (int x = 0; x < width; x += 2)
                {
                    if (pixels[y * width + x].a >= threshold)
                    {
                        points.Add(new Vector2((x + 0.5f) / width, (y + 0.5f) / height));
                    }
                }
            }
        }

        // 너무 많으면 고르게 줄인다
        if (points.Count > MaxPoints)
        {
            var reduced = new List<Vector2>(MaxPoints);
            float step = points.Count / (float)MaxPoints;
            for (float i = 0f; i < points.Count && reduced.Count < MaxPoints; i += step)
            {
                reduced.Add(points[(int)i]);
            }

            points = reduced;
        }

        Vector2[] result = points.ToArray();
        PointCache[pattern] = result;
        return result;
    }
}
