using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 동료 몸 테두리 빛 (11/26 송재현). 동료가 적(해골)과 생김새가 비슷해 무리 속에서 안 보이던 문제를 막는다.
    /// 몸(Model 아래 메시) 렌더러마다 외곽선 재질(Companion_Outline 셰이더)을 하나 더 붙이고, 직업색을 MaterialPropertyBlock으로 준다.
    /// 플레이어가 조종 중인 캐릭터는 끈다 (조종이 바뀌면 PartyControl.ControlledChanged로 다시 정한다).
    /// CompanionSpawner가 동료를 만들 때 붙인다.
    /// </summary>
    public sealed class CompanionOutline : MonoBehaviour
    {
        // 외곽선을 붙일 몸 메시를 찾는 자식 이름 (영웅 프리팹 공통)
        private const string ModelChild = "Model";
        private static readonly int ColorId = Shader.PropertyToID("_OutlineColor");

        private readonly List<(Renderer renderer, Material[] original)> _renderers = new List<(Renderer, Material[])>();
        private Material _material;
        private Color _color;
        private bool _shown;
        private MaterialPropertyBlock _block;

        /// <param name="material">Companion_Outline 셰이더 재질 (04.Art/VFX/Materials/M_CompanionOutline)</param>
        /// <param name="color">직업색 (HDR 배율은 호출하는 쪽이 곱한다)</param>
        public void Init(Material material, Color color)
        {
            _material = material;
            _color = color;
            Transform model = transform.Find(ModelChild);
            if (model == null || _material == null)
            {
                return;
            }

            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is SkinnedMeshRenderer || renderer is MeshRenderer)
                {
                    _renderers.Add((renderer, renderer.sharedMaterials));
                }
            }

            Refresh();
        }

        private void OnEnable()
        {
            PartyControl.ControlledChanged += OnControlledChanged;
            Refresh();
        }

        private void OnDisable()
        {
            PartyControl.ControlledChanged -= OnControlledChanged;
        }

        private void OnDestroy()
        {
            Show(false);
        }

        private void OnControlledChanged(GameObject previous, GameObject next) => Refresh();

        private void Refresh()
        {
            Show(_material != null && PartyControl.Controlled != gameObject);
        }

        private void Show(bool show)
        {
            if (show == _shown)
            {
                return;
            }

            _shown = show;
            _block ??= new MaterialPropertyBlock();
            foreach ((Renderer renderer, Material[] original) in _renderers)
            {
                if (renderer == null)
                {
                    continue;
                }

                if (!show)
                {
                    renderer.sharedMaterials = original;
                    continue;
                }

                var materials = new Material[original.Length + 1];
                original.CopyTo(materials, 0);
                materials[original.Length] = _material;
                renderer.sharedMaterials = materials;
                renderer.GetPropertyBlock(_block);
                _block.SetColor(ColorId, _color);
                renderer.SetPropertyBlock(_block);
            }
        }
    }
}
