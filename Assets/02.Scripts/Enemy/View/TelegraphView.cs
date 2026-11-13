using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 바닥 경고 표시 (기획 7.3·10장). 지금은 Brute 돌진 경로 직사각형만 그린다 (Rogue 착지 원은 HJ16에서 추가).
    /// 바닥에 눕힌 Quad 두 장: 전체 경로(옅게) + 적 발밑에서부터 차오르는 부분. 방향이 고정되면 차오른 부분이 진하게 깜빡인다.
    /// 언제 보이고 숨길지는 상태(ChargeState)가 정한다: 경고 동안 매 프레임 ShowRect, 끝나거나 끊기면 Hide.
    /// 색·투명도·깜빡임은 연출 값이라 여기 둔다. 폭·길이는 부르는 쪽이 EnemyData에서 읽어 넘긴다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TelegraphView : MonoBehaviour
    {
        // 바닥과 같은 높이면 깜빡인다(Z-fighting). 차오르는 부분은 그 위에 조금 더 띄운다
        private const float GroundOffset = 0.03f;
        private const float FillOffset = 0.005f;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("반투명 Unlit 머티리얼 (M_Enemy_Telegraph). 색은 아래 값으로 덮어쓴다")]
        [SerializeField] private Material _material;
        [SerializeField] private Color _color = new Color(0.95f, 0.15f, 0.1f, 1f);
        [Tooltip("전체 경로(아직 안 차오른 곳)의 투명도")]
        [SerializeField, Range(0f, 1f)] private float _areaAlpha = 0.25f;
        [Tooltip("조준 중 차오른 부분의 투명도")]
        [SerializeField, Range(0f, 1f)] private float _fillAlpha = 0.5f;
        [Tooltip("방향 고정 뒤 깜빡임의 최소·최대 투명도")]
        [SerializeField, Range(0f, 1f)] private float _lockedAlphaMin = 0.6f;
        [SerializeField, Range(0f, 1f)] private float _lockedAlphaMax = 0.9f;
        [Tooltip("방향 고정 뒤 초당 깜빡임 횟수")]
        [SerializeField, Min(0.1f)] private float _blinkPerSecond = 6f;

        private Transform _root;
        private Transform _areaQuad;
        private Transform _fillQuad;
        private MeshRenderer _areaRenderer;
        private MeshRenderer _fillRenderer;
        private MaterialPropertyBlock _block;
        private bool _wasLocked;
        private float _lockedTime;

        public bool IsVisible => _root != null && _root.gameObject.activeSelf;

        private void Awake()
        {
            if (_material == null)
            {
                Debug.LogWarning($"[TelegraphView] {name}: 머티리얼이 없어 경고 표시를 그리지 않습니다.", this);
                enabled = false;
                return;
            }

            _block = new MaterialPropertyBlock();
            _root = new GameObject("Telegraph").transform;
            _root.SetParent(transform, false);
            _areaQuad = CreateQuad("Area", out _areaRenderer, 0);
            _fillQuad = CreateQuad("Fill", out _fillRenderer, 1);
            _root.gameObject.SetActive(false);
        }

        private void OnDisable()
        {
            Hide();
        }

        /// <summary>
        /// 직사각형 경로를 그린다 (경고 동안 매 프레임 부른다).
        /// origin = 적 발밑, direction = 수평 방향, fill = 0~1 (발밑에서부터 차오른 비율), locked = 방향 고정 뒤(진하게 깜빡임).
        /// </summary>
        public void ShowRect(Vector3 origin, Vector3 direction, float width, float length, float fill, bool locked)
        {
            if (_root == null)
                return;

            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f || width <= 0f || length <= 0f)
            {
                Hide();
                return;
            }

            if (!_root.gameObject.activeSelf)
                _root.gameObject.SetActive(true);

            // 부모(적) 회전·크기와 상관없이 월드 기준으로 놓는다
            _root.SetPositionAndRotation(origin + Vector3.up * GroundOffset, Quaternion.LookRotation(direction));
            PlaceQuad(_areaQuad, width, length, 0f);
            float fillLength = length * Mathf.Clamp01(fill);
            _fillQuad.gameObject.SetActive(fillLength > 0.001f);
            PlaceQuad(_fillQuad, width, fillLength, FillOffset);

            if (locked && !_wasLocked)
                _lockedTime = 0f;
            _wasLocked = locked;

            float fillAlpha = _fillAlpha;
            if (locked)
            {
                // 고정 순간 가장 진하게 시작해서 깜빡인다. timeScale을 따른다(전술 휠 0.3배에 같이 느려짐)
                _lockedTime += Time.deltaTime;
                float wave = 0.5f + 0.5f * Mathf.Cos(_lockedTime * _blinkPerSecond * 2f * Mathf.PI);
                fillAlpha = Mathf.Lerp(_lockedAlphaMin, _lockedAlphaMax, wave);
            }

            SetAlpha(_areaRenderer, _areaAlpha);
            SetAlpha(_fillRenderer, fillAlpha);
        }

        public void Hide()
        {
            _wasLocked = false;
            if (_root != null && _root.gameObject.activeSelf)
                _root.gameObject.SetActive(false);
        }

        private Transform CreateQuad(string quadName, out MeshRenderer meshRenderer, int sortingOrder)
        {
            var quad = new GameObject(quadName);
            quad.transform.SetParent(_root, false);
            // 기본 Quad는 XY 평면에 -Z를 본다. X축 90도로 눕히면 위를 보고, 로컬 Y가 앞(진행 방향)이 된다
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quad.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            meshRenderer = quad.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = _material;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            // 반투명끼리 겹칠 때 차오른 부분이 항상 위에 그려지게
            meshRenderer.sortingOrder = sortingOrder;
            return quad.transform;
        }

        // 발밑(로컬 원점)에서 앞으로 length만큼 덮도록 놓는다
        private static void PlaceQuad(Transform quad, float width, float length, float height)
        {
            quad.localPosition = new Vector3(0f, height, length * 0.5f);
            quad.localScale = new Vector3(width, Mathf.Max(length, 0.0001f), 1f);
        }

        private void SetAlpha(MeshRenderer meshRenderer, float alpha)
        {
            // renderer.material을 건드리면 머티리얼 복사본이 생기므로 PropertyBlock으로 바꾼다
            Color color = _color;
            color.a = alpha;
            _block.SetColor(BaseColorId, color);
            meshRenderer.SetPropertyBlock(_block);
        }
    }
}
