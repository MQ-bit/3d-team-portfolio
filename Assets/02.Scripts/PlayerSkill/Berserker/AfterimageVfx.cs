using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 잔상. Spawn을 부른 순간의 모델 모습(스킨 메시는 그 자세로 구운 메시)을 반투명 머티리얼로 그 자리에 남기고, 서서히 사라지게 한다.
/// 머티리얼 에셋은 바꾸지 않고 MaterialPropertyBlock으로 알파만 낮춘다. 다 사라지면 구운 메시와 함께 스스로 지워진다.
/// </summary>
public class AfterimageVfx : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private readonly List<Renderer> _renderers = new();
    private readonly List<Mesh> _bakedMeshes = new();
    private MaterialPropertyBlock _block;
    private Color _color;
    private float _seconds;
    private float _elapsed;

    /// <summary>root 아래 켜져 있는 메시 렌더러들의 지금 모습을 잔상으로 남긴다.</summary>
    public static void Spawn(Transform root, Material material, float seconds)
    {
        if (root == null || material == null || seconds <= 0f)
        {
            return;
        }

        var holder = new GameObject("Afterimage");
        AfterimageVfx vfx = holder.AddComponent<AfterimageVfx>();
        vfx._seconds = seconds;
        vfx._color = material.HasProperty(BaseColorId) ? material.GetColor(BaseColorId) : Color.white;
        vfx._block = new MaterialPropertyBlock();

        foreach (Renderer source in root.GetComponentsInChildren<Renderer>())
        {
            Mesh mesh;
            Vector3 scale;
            if (source is SkinnedMeshRenderer skinned)
            {
                // 지금 자세 그대로 굽는다. 구운 메시에는 모델 크기가 들어가지 않으므로 오브젝트 크기로 맞춘다
                mesh = new Mesh();
                skinned.BakeMesh(mesh, true);
                vfx._bakedMeshes.Add(mesh);
                scale = source.transform.lossyScale;
            }
            else if (source is MeshRenderer && source.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
            {
                mesh = filter.sharedMesh;
                scale = source.transform.lossyScale;
            }
            else
            {
                continue;
            }

            var copy = new GameObject(source.name);
            copy.transform.SetParent(holder.transform, false);
            copy.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            copy.transform.localScale = scale;
            copy.AddComponent<MeshFilter>().sharedMesh = mesh;

            MeshRenderer renderer = copy.AddComponent<MeshRenderer>();
            var materials = new Material[mesh.subMeshCount];
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = material;
            }

            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            vfx._renderers.Add(renderer);
        }
    }

    private void Update()
    {
        _elapsed += Time.deltaTime;
        if (_elapsed >= _seconds)
        {
            Destroy(gameObject);
            return;
        }

        Color color = _color;
        color.a *= 1f - _elapsed / _seconds;
        _block.SetColor(BaseColorId, color);
        foreach (Renderer renderer in _renderers)
        {
            renderer.SetPropertyBlock(_block);
        }
    }

    private void OnDestroy()
    {
        foreach (Mesh mesh in _bakedMeshes)
        {
            Destroy(mesh);
        }
    }
}
