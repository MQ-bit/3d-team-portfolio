using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 카메라와 플레이어 사이를 가리면 반투명해지는 벽·기둥. OcclusionFader가 매 프레임 Tick을 부른다.
    /// 가리는 동안에는 반투명 재질로 바꾸고 투명도만 MaterialPropertyBlock으로 조절하며, 다 돌아오면 원래 재질로 되돌린다.
    /// </summary>
    public class FadeableWall : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static MaterialPropertyBlock _block;

        private Renderer[] _renderers;
        private Material[][] _originals;
        private float _fade;   // 0 = 불투명, 1 = 가장 투명
        private bool _swapped;

        /// <summary>완전히 불투명으로 돌아와 더 처리할 게 없는 상태.</summary>
        public bool Idle => !_swapped && _fade <= 0f;

        public void Tick(bool occluding, Material fadeMaterial, float fadedAlpha, float speed, float deltaTime)
        {
            _fade = Mathf.MoveTowards(_fade, occluding ? 1f : 0f, speed * deltaTime);
            if (_fade > 0f && !_swapped)
            {
                Swap(fadeMaterial);
            }

            if (!_swapped)
            {
                return;
            }

            if (_fade <= 0f)
            {
                Restore();
                return;
            }

            _block ??= new MaterialPropertyBlock();
            _block.SetColor(BaseColorId, new Color(1f, 1f, 1f, Mathf.Lerp(1f, fadedAlpha, _fade)));
            foreach (Renderer r in _renderers)
            {
                r.SetPropertyBlock(_block);
            }
        }

        private void Swap(Material fadeMaterial)
        {
            if (fadeMaterial == null)
            {
                return;
            }

            if (_renderers == null)
            {
                _renderers = GetComponentsInChildren<Renderer>();
                _originals = new Material[_renderers.Length][];
                for (int i = 0; i < _renderers.Length; i++)
                {
                    _originals[i] = _renderers[i].sharedMaterials;
                }
            }

            foreach (Renderer r in _renderers)
            {
                var faded = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < faded.Length; i++)
                {
                    faded[i] = fadeMaterial;
                }

                r.sharedMaterials = faded;
            }

            _swapped = true;
        }

        private void Restore()
        {
            for (int i = 0; i < _renderers.Length; i++)
            {
                _renderers[i].SetPropertyBlock(null);
                _renderers[i].sharedMaterials = _originals[i];
            }

            _swapped = false;
        }
    }
}
