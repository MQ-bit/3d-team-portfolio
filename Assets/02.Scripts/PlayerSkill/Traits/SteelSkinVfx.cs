using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 몸이 서서히 흑철로 변하는 재질 연출 (IStatusVfx, 파티클 없음). 보호 버프 효과(StatusDef, 예: 철갑 구르기)의 유지 연출로 연결한다.
/// 켜지면 대상 몸·무기(URP Lit)의 색·금속성·매끄러움을 흑철 재질 값 쪽으로 섞고, 끝나면 원래대로 되돌린 뒤 스스로 지운다.
/// MaterialPropertyBlock으로 섞어서 원래 재질 에셋은 바꾸지 않는다. 판정·수치는 건드리지 않는다.
/// </summary>
public sealed class SteelSkinVfx : MonoBehaviour, IStatusVfx
{
    // 흑철로 서서히 변하는 시간과 원래대로 돌아오는 시간(초). 회피 모션 안에 다 변하도록 짧게 둔다 (연출 파라미터)
    private const float FadeIn = 0.35f;
    private const float FadeOut = 0.2f;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int MetallicId = Shader.PropertyToID("_Metallic");
    private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

    [Tooltip("흑철 재질. 몸·무기의 색·금속성·매끄러움을 이 재질 값으로 옮긴다")]
    [SerializeField] private Material _steelMaterial;

    private struct Target
    {
        public Renderer Renderer;
        public Color BaseColor;
        public float Metallic;
        public float Smoothness;
    }

    private readonly List<Target> _targets = new();
    private MaterialPropertyBlock _block;
    private bool _active;
    private float _weight;

    public void Begin(in StatusVfxContext context)
    {
        if (context.Target == null || _steelMaterial == null)
        {
            Destroy(gameObject);
            return;
        }

        foreach (Renderer body in context.Target.GetComponentsInChildren<Renderer>(false))
        {
            // 캐릭터 몸·무기(URP Lit)만. 이펙트 렌더러(파티클·빛 껍질·다른 상태 연출 등)는 건드리지 않는다
            Material material = body.sharedMaterial;
            if ((body is not SkinnedMeshRenderer && body is not MeshRenderer) || material == null
                || !material.HasProperty(BaseColorId) || !material.HasProperty(MetallicId)
                || body.GetComponentInParent<ParticleSystem>() != null || body.GetComponentInParent<IStatusVfx>() != null)
            {
                continue;
            }

            _targets.Add(new Target
            {
                Renderer = body,
                BaseColor = material.GetColor(BaseColorId),
                Metallic = material.GetFloat(MetallicId),
                Smoothness = material.HasProperty(SmoothnessId) ? material.GetFloat(SmoothnessId) : 0.5f,
            });
        }

        _active = true;
    }

    public void SetIntensity(float intensity)
    {
    }

    public void End(bool immediate)
    {
        _active = false;
        if (immediate)
        {
            Restore();
            Destroy(gameObject);
        }
    }

    private void Update()
    {
        float speed = 1f / (_active ? FadeIn : FadeOut);
        _weight = Mathf.MoveTowards(_weight, _active ? 1f : 0f, speed * Time.deltaTime);
        if (!_active && _weight <= 0f)
        {
            Restore();
            Destroy(gameObject);
            return;
        }

        Apply(Mathf.SmoothStep(0f, 1f, _weight));
    }

    private void OnDestroy()
    {
        Restore();
    }

    private void Apply(float weight)
    {
        _block ??= new MaterialPropertyBlock();
        Color steelColor = _steelMaterial.GetColor(BaseColorId);
        float steelMetallic = _steelMaterial.GetFloat(MetallicId);
        float steelSmoothness = _steelMaterial.GetFloat(SmoothnessId);
        foreach (Target target in _targets)
        {
            if (target.Renderer == null)
            {
                continue;
            }

            target.Renderer.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, Color.Lerp(target.BaseColor, steelColor, weight));
            _block.SetFloat(MetallicId, Mathf.Lerp(target.Metallic, steelMetallic, weight));
            _block.SetFloat(SmoothnessId, Mathf.Lerp(target.Smoothness, steelSmoothness, weight));
            target.Renderer.SetPropertyBlock(_block);
        }
    }

    private void Restore()
    {
        foreach (Target target in _targets)
        {
            if (target.Renderer != null)
            {
                target.Renderer.SetPropertyBlock(null);
            }
        }

        _targets.Clear();
    }
}
