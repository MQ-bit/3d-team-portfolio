using System.Collections.Generic;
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
                // 감옥 자물쇠처럼 도중에 사라지는 자식이 있을 수 있다
                if (r != null)
                {
                    r.SetPropertyBlock(_block);
                }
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
                // 꺼져 있는 모델도 담는다 (감옥의 열린 문틀은 구출 전엔 꺼져 있다).
                // 이펙트(파티클·선)는 벽 재질로 바꾸면 안 되므로 모델 렌더러만 담는다
                var models = new List<Renderer>();
                foreach (Renderer candidate in GetComponentsInChildren<Renderer>(true))
                {
                    // 감옥 자물쇠(JailPadlock)는 터져서 사라지는 연출 소품이라 벽 재질로 바꾸지 않는다
                    if ((candidate is MeshRenderer || candidate is SkinnedMeshRenderer) && candidate.GetComponentInParent<JailPadlock>() == null)
                    {
                        models.Add(candidate);
                    }
                }

                _renderers = models.ToArray();
                _originals = new Material[_renderers.Length][];
                for (int i = 0; i < _renderers.Length; i++)
                {
                    _originals[i] = _renderers[i].sharedMaterials;
                }
            }

            foreach (Renderer r in _renderers)
            {
                if (r == null)
                {
                    continue;
                }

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
                if (_renderers[i] == null)
                {
                    continue;
                }

                _renderers[i].SetPropertyBlock(null);
                _renderers[i].sharedMaterials = _originals[i];
            }

            _swapped = false;
        }
    }
}
