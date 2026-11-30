using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Rogue 은신 연출. 은신 중에는 몸 모양대로 뒤 배경이 일렁이고(화면 굴절) 윤곽선만 희미하게 빛난다 (Enemy_StealthCloak 셰이더).
    /// 들어가고 나올 때는 몸이 노이즈 무늬로 군데군데 투명해지며 바뀐다. 언제 숨을지는 RogueBehaviour가 정한다(SetCloaked).
    /// 원래 재질은 건드리지 않는다: 렌더러마다 은신 재질 사본(원래 색 텍스처를 옮겨 담음)을 끼웠다가, 다 드러나거나 꺼질 때(풀 반환) 되돌린다.
    /// 피격 번쩍임(HitFlash)도 재질 배열을 잠깐 바꿨다 되돌리므로, 번쩍임 재질이 끼워져 있으면 건드리지 않고
    /// 번쩍임이 끝난 뒤 엉뚱한 배열로 돌아가 있으면 다음 프레임에 바로잡는다.
    /// 시간·세기는 모두 연출 값이다.
    /// </summary>
    public sealed class RogueStealthView : MonoBehaviour
    {
        private static readonly int CloakId = Shader.PropertyToID("_Cloak");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [Tooltip("은신 재질 (M_Enemy_StealthCloak, Enemy_StealthCloak 셰이더). 비우면 은신해도 모습이 바뀌지 않는다")]
        [SerializeField] private Material _cloakMaterial;
        [Tooltip("숨는 데 걸리는 시간(초)")]
        [SerializeField, Min(0.01f)] private float _cloakSeconds = 0.35f;
        [Tooltip("드러나는 데 걸리는 시간(초). 덮치기 경고와 함께 보이므로 짧게 둔다")]
        [SerializeField, Min(0.01f)] private float _revealSeconds = 0.2f;

        private readonly Dictionary<Material, Material> _copies = new Dictionary<Material, Material>();
        private readonly List<Material> _copyList = new List<Material>();
        private Renderer[] _renderers;
        private Material[][] _originals;
        private Material[][] _swapped;
        private bool _wantCloak;
        private bool _isSwapped;
        // 켜진 뒤 처음 정하는 상태는 페이드 없이 바로 맞춘다 (은신한 채로 나타나게)
        private bool _snapNext = true;
        private float _cloak;
        // 재질 사본에 마지막으로 넣은 값. 완전히 숨어 있는 동안 매 프레임 같은 값을 다시 넣지 않는다
        private float _appliedCloak = -1f;

        /// <summary>
        /// 처음 한 번: 숨길 몸 렌더러(메시·스킨 메시)를 modelRoot 아래에서 찾는다. 경고 원 등 모델 밖 렌더러는 숨기지 않는다.
        /// </summary>
        public void Bind(Transform modelRoot)
        {
            if (_renderers != null || modelRoot == null || _cloakMaterial == null)
                return;

            var found = new List<Renderer>();
            foreach (Renderer renderer in modelRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is MeshRenderer or SkinnedMeshRenderer)
                    found.Add(renderer);
            }

            _renderers = found.ToArray();
            _originals = new Material[_renderers.Length][];
            _swapped = new Material[_renderers.Length][];
            for (int i = 0; i < _renderers.Length; i++)
            {
                Material[] originals = _renderers[i].sharedMaterials;
                _originals[i] = originals;
                _swapped[i] = new Material[originals.Length];
                for (int m = 0; m < originals.Length; m++)
                    _swapped[i][m] = GetCopy(originals[m]);
            }
        }

        /// <summary>숨는 중이거나 숨어 있으면 true (11/27 송재현: 플레이어 스킬 조준이 은신한 도적을 드러내지 않게 읽는다).</summary>
        public bool IsCloaked => _wantCloak;

        /// <summary>숨을지 정한다. 바뀌면 _cloakSeconds·_revealSeconds 동안 전환한다.</summary>
        public void SetCloaked(bool cloaked)
        {
            bool changed = cloaked != _wantCloak;
            _wantCloak = cloaked;
            if (!_snapNext)
            {
                if (changed)
                    SoundManager.Play(cloaked ? SoundId.Enemy_RogueStealth : SoundId.Enemy_RogueReveal, transform.position);
                return;
            }

            _snapNext = false;
            _cloak = cloaked ? 1f : 0f;
        }

        /// <summary>페이드 없이 바로 드러낸다 (사망: 사망 디졸브가 원래 재질을 읽기 전에 되돌려 둔다).</summary>
        public void RevealInstantly()
        {
            _wantCloak = false;
            _cloak = 0f;
            ApplyOriginals();
        }

        private void OnEnable()
        {
            _snapNext = true;
        }

        private void OnDisable()
        {
            _wantCloak = false;
            _cloak = 0f;
            ApplyOriginals();
        }

        private void OnDestroy()
        {
            foreach (Material copy in _copyList)
                Destroy(copy);
            _copyList.Clear();
            _copies.Clear();
        }

        private void LateUpdate()
        {
            if (_renderers == null)
                return;

            float seconds = _wantCloak ? _cloakSeconds : _revealSeconds;
            _cloak = Mathf.MoveTowards(_cloak, _wantCloak ? 1f : 0f, Time.deltaTime / seconds);

            if (_cloak <= 0f)
            {
                if (_isSwapped)
                    ApplyOriginals();
                else
                    Heal(_swapped, _originals);
                return;
            }

            if (!_isSwapped)
                ApplySwapped();
            else
                Heal(_originals, _swapped);

            if (Mathf.Approximately(_appliedCloak, _cloak))
                return;

            _appliedCloak = _cloak;
            foreach (Material copy in _copyList)
                copy.SetFloat(CloakId, _cloak);
        }

        private void ApplySwapped()
        {
            _isSwapped = true;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null)
                    _renderers[i].sharedMaterials = _swapped[i];
            }
        }

        private void ApplyOriginals()
        {
            _isSwapped = false;
            if (_renderers == null)
                return;

            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null)
                    _renderers[i].sharedMaterials = _originals[i];
            }
        }

        // 피격 번쩍임이 전환 전의 배열(stale)로 되돌려 놓은 렌더러만 지금 배열(wanted)로 바로잡는다.
        // 번쩍임 재질이 끼워져 있는 동안은 건드리지 않는다. sharedMaterial(첫 칸)만 비교해 할당 없이 확인한다
        private void Heal(Material[][] stale, Material[][] wanted)
        {
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer renderer = _renderers[i];
                if (renderer == null || stale[i].Length == 0)
                    continue;

                if (renderer.sharedMaterial == stale[i][0])
                    renderer.sharedMaterials = wanted[i];
            }
        }

        private Material GetCopy(Material original)
        {
            if (original == null)
                return _cloakMaterial;
            if (_copies.TryGetValue(original, out Material copy))
                return copy;

            copy = new Material(_cloakMaterial) { name = original.name + " (Stealth)" };
            Texture texture = original.HasProperty(BaseMapId) ? original.GetTexture(BaseMapId)
                : original.HasProperty(MainTexId) ? original.GetTexture(MainTexId) : null;
            Color color = original.HasProperty(BaseColorId) ? original.GetColor(BaseColorId)
                : original.HasProperty(ColorId) ? original.GetColor(ColorId) : Color.white;
            copy.SetTexture(BaseMapId, texture);
            copy.SetColor(BaseColorId, color);
            _copies.Add(original, copy);
            _copyList.Add(copy);
            return copy;
        }
    }
}
