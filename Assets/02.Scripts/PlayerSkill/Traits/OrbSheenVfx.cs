using UnityEngine;

/// <summary>
/// 구슬 광택 연출: 다시 차오른 구슬 표면에 빛이 비친 듯 반사광이 생겨 표면을 가로질러 미끄러지고, 그동안 구슬이 반들반들하게 빛난다.
/// 구슬 렌더러(URP Lit)의 매끄러움·금속성·밝기를 잠깐 올리고(MaterialPropertyBlock), 카메라 쪽 표면 위에 반사광(_highlight)을 띄워 옮긴다.
/// 반짝임(터지는 빛)이 아니라 빛을 받아 윤이 나는 느낌이라 크기·밝기를 천천히 올렸다 내린다. 판정·수치는 건드리지 않는다.
/// </summary>
public sealed class OrbSheenVfx : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
    private static readonly int MetallicId = Shader.PropertyToID("_Metallic");

    [Tooltip("연출 길이(초)")]
    [SerializeField, Min(0.1f)] private float _duration = 0.9f;
    [Tooltip("표면 위를 미끄러지는 반사광 (이 프리팹의 자식, Local 공간 파티클)")]
    [SerializeField] private Transform _highlight;
    [Tooltip("반사광이 지나가는 가로 범위 (카메라 오른쪽 기준 -값 → +값, 구슬 반지름 비율)")]
    [SerializeField] private float _sweep = 0.7f;
    [Tooltip("반사광이 뜨는 위쪽 기울기 (구슬 반지름 비율). 빛이 위에서 비치는 느낌")]
    [SerializeField] private float _lift = 0.55f;
    [Tooltip("가장 빛날 때 구슬 표면 밝기 배율")]
    [SerializeField, Min(1f)] private float _brighten = 1.6f;

    private Transform _orb;
    private Renderer _renderer;
    private MaterialPropertyBlock _block;
    private Color _baseColor = Color.white;
    private float _baseSmoothness = 0.5f;
    private float _baseMetallic;
    private float _radius = 0.15f;
    private float _elapsed;

    public void Play(Transform orb)
    {
        _orb = orb;
        _renderer = orb.GetComponent<MeshRenderer>();
        if (_renderer != null)
        {
            Material material = _renderer.sharedMaterial;
            if (material != null)
            {
                _baseColor = material.HasProperty(BaseColorId) ? material.GetColor(BaseColorId) : Color.white;
                _baseSmoothness = material.HasProperty(SmoothnessId) ? material.GetFloat(SmoothnessId) : 0.5f;
                _baseMetallic = material.HasProperty(MetallicId) ? material.GetFloat(MetallicId) : 0f;
            }

            _radius = _renderer.bounds.extents.x;
            _block = new MaterialPropertyBlock();
        }

        if (_highlight != null)
        {
            // 반사광 크기를 구슬 크기에 맞춘다 (프리팹은 반지름 1m 기준)
            _highlight.localScale = Vector3.one * _radius;
        }

        Place(0f);
    }

    private void LateUpdate()
    {
        if (_orb == null)
        {
            Destroy(gameObject);
            return;
        }

        _elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(_elapsed / _duration);
        Place(t);
        if (t >= 1f)
        {
            Restore();
            Destroy(gameObject);
        }
    }

    private void OnDestroy()
    {
        Restore();
    }

    // t(0~1)일 때 구슬 광택과 반사광 위치
    private void Place(float t)
    {
        Vector3 center = _orb.position;
        transform.position = center;

        // 빛을 받는 정도: 천천히 차올랐다가 길게 빠진다
        float glow = t < 0.3f ? Mathf.SmoothStep(0f, 1f, t / 0.3f) : Mathf.SmoothStep(1f, 0f, (t - 0.3f) / 0.7f);
        if (_renderer != null && _block != null && _renderer.enabled)
        {
            _renderer.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, Color.Lerp(_baseColor, _baseColor * _brighten, glow));
            _block.SetFloat(SmoothnessId, Mathf.Lerp(_baseSmoothness, 0.97f, glow));
            _block.SetFloat(MetallicId, Mathf.Lerp(_baseMetallic, Mathf.Max(_baseMetallic, 0.35f), glow));
            _renderer.SetPropertyBlock(_block);
        }

        Camera view = Camera.main;
        if (_highlight == null || view == null)
        {
            return;
        }

        // 카메라를 향한 표면 위, 왼쪽 위에서 오른쪽으로 미끄러진다
        Vector3 toCamera = (view.transform.position - center).normalized;
        float slide = Mathf.Lerp(-_sweep, _sweep, Mathf.SmoothStep(0f, 1f, t));
        Vector3 direction = (toCamera + view.transform.up * _lift + view.transform.right * slide).normalized;
        _highlight.position = center + direction * (_radius * 0.92f);
    }

    private void Restore()
    {
        if (_renderer != null)
        {
            _renderer.SetPropertyBlock(null);
        }

        _renderer = null;
    }
}
