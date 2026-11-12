using UnityEngine;

/// <summary>
/// 캐릭터 머리색. 머리카락만 쓰는 머티리얼(_hairMaterial) 슬롯에 색을 곱해 입힌다.
/// 머리 텍스처는 흰색~회색 명암만 갖고 있으므로 어떤 색을 넣어도 위는 밝고 아래는 어두운 음영이 유지된다.
/// MaterialPropertyBlock으로 인스턴스마다 적용하므로 같은 프리팹이라도 캐릭터마다 다른 색을 줄 수 있고, 공용 머티리얼은 바뀌지 않는다.
/// 에디터에서도 인스펙터 값을 바꾸면 바로 보인다.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class HairColor : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    [SerializeField] private Material _hairMaterial;
    [SerializeField] private Color _color = new(1f, 0.72f, 0.81f);

    private MaterialPropertyBlock _block;

    public Color Color
    {
        get => _color;
        set
        {
            _color = value;
            Apply();
        }
    }

    private void OnEnable()
    {
        Apply();
    }

    private void OnValidate()
    {
        Apply();
    }

    /// <summary>자식 렌더러 중 머리 머티리얼을 쓰는 슬롯에 현재 색을 입힌다. 머리 메시를 바꾼 뒤 다시 부르면 된다.</summary>
    public void Apply()
    {
        if (_hairMaterial == null)
        {
            return;
        }

        _block ??= new MaterialPropertyBlock();
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = r.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] != _hairMaterial)
                {
                    continue;
                }

                r.GetPropertyBlock(_block, i);
                _block.SetColor(BaseColorId, _color);
                r.SetPropertyBlock(_block, i);
            }
        }
    }
}
