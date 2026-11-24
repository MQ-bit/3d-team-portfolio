using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 바닥 데칼 연출 (균열, 착지 그림자 등). 켜지는 순간부터 Lifetime 동안 데칼 크기와 투명도를 곡선대로 바꾼다.
/// 데칼은 바닥 표면에 투영되므로 캐릭터 발 높이·바닥 높이와 상관없이 Z-파이팅 없이 바닥에 붙는다
/// (바닥에 평평하게 눕힌 파티클은 바닥과 같은 높이가 되면 깜빡인다).
/// 여러 층(Layer)을 겹쳐 색이 바뀌는 연출을 만든다: 데칼 셰이더에는 색 곱하기가 없어, 색마다 텍스처를 따로 두고 투명도를 교차시킨다.
/// 층들은 이 오브젝트의 자식 DecalProjector이고(아래를 향하게 눕혀 둔다), 회전·크기는 이 오브젝트가 함께 정한다.
/// 끝나면 데칼만 끈다. 오브젝트 삭제는 프리팹 루트(파티클 Stop Action 등)가 맡는다.
/// </summary>
public class GroundDecalVfx : MonoBehaviour
{
    [Serializable]
    private struct Layer
    {
        public DecalProjector Projector;
        [Tooltip("수명(0~1)에 따른 투명도")]
        public AnimationCurve Opacity;
    }

    [SerializeField, Min(0.01f)] private float _lifetime = 1f;
    [Tooltip("데칼 한 변의 길이(m)")]
    [SerializeField, Min(0.01f)] private float _size = 4f;
    [Tooltip("수명(0~1)에 따른 크기 배율")]
    [SerializeField] private AnimationCurve _sizeOverLife = AnimationCurve.Constant(0f, 1f, 1f);
    [Tooltip("켜질 때마다 바닥 위에서 무작위로 돌린다 (균열 모양이 매번 다르게 보이게)")]
    [SerializeField] private bool _randomYaw = true;
    [Tooltip("투영 깊이(m). 이 오브젝트 위아래로 절반씩 덮어 오르막·내리막 경사에서도 끊기지 않게 한다. " +
             "데칼은 바닥 렌더링 레이어(Ground)가 붙은 표면에만 그려져 캐릭터·벽에 묻지 않는다. 층 높이(2m)의 두 배보다는 작게 둔다")]
    [SerializeField, Min(0.05f)] private float _projectionDepth = 3f;
    [SerializeField] private Layer[] _layers;

    [Serializable]
    private struct GlowLayer
    {
        [Tooltip("빛나는 데칼(GlowDecal 셰이더)을 그리는 단위 큐브. 이 오브젝트의 자식으로 눕히지 않고 둔다")]
        public Renderer Renderer;
        [Tooltip("수명(0~1)에 따른 밝기")]
        public AnimationCurve Opacity;
    }

    [Tooltip("스스로 빛나는 층 (불씨 등). URP 데칼은 조명을 받아 어두운 곳에서 빛나지 않아 따로 둔다")]
    [SerializeField] private GlowLayer[] _glowLayers;

    private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
    private MaterialPropertyBlock _block;
    private float _elapsed;
    private bool _playing;

    private void OnEnable()
    {
        _elapsed = 0f;
        _playing = true;
        if (_randomYaw)
        {
            transform.rotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
        }

        Apply(0f);
    }

    private void Update()
    {
        if (!_playing)
        {
            return;
        }

        _elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(_elapsed / _lifetime);
        Apply(t);
        if (t >= 1f)
        {
            _playing = false;
            foreach (Layer layer in _layers)
            {
                if (layer.Projector != null)
                {
                    layer.Projector.enabled = false;
                }
            }

            foreach (GlowLayer glow in _glowLayers ?? Array.Empty<GlowLayer>())
            {
                if (glow.Renderer != null)
                {
                    glow.Renderer.enabled = false;
                }
            }
        }
    }

    private void Apply(float t)
    {
        float size = _size * _sizeOverLife.Evaluate(t);
        foreach (Layer layer in _layers)
        {
            if (layer.Projector == null)
            {
                continue;
            }

            layer.Projector.size = new Vector3(size, size, _projectionDepth);
            layer.Projector.pivot = Vector3.zero;
            layer.Projector.fadeFactor = Mathf.Clamp01(layer.Opacity.Evaluate(t));
        }

        if (_glowLayers == null)
        {
            return;
        }

        _block ??= new MaterialPropertyBlock();
        foreach (GlowLayer glow in _glowLayers)
        {
            if (glow.Renderer == null)
            {
                continue;
            }

            glow.Renderer.transform.localScale = new Vector3(size, _projectionDepth, size);
            float opacity = Mathf.Clamp01(glow.Opacity.Evaluate(t));
            glow.Renderer.enabled = opacity > 0.001f;
            glow.Renderer.GetPropertyBlock(_block);
            _block.SetFloat(OpacityId, opacity);
            glow.Renderer.SetPropertyBlock(_block);
        }
    }
}
