using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 직사각형 경고(Brute 돌진 경로) 안에 진행 방향 화살표(&gt;&gt;&gt;)를 줄지어 그린다. TelegraphView가 만들고 부른다.
    /// 차오른 길이까지만 보이고, 화살표가 앞으로 흘러간다. 방향이 고정되면 진해지고 빨리 흐른다.
    /// 공용 GroundIndicator에는 화살표가 없어 적 쪽에서 바닥 위에 얇은 메시로 덧그린다. 값은 모두 연출 값이다.
    /// </summary>
    internal sealed class TelegraphArrows
    {
        // 바닥 데칼 위에 겹쳐 보이도록 조금 띄운다
        private const float HeightOffset = 0.05f;
        // 시작·앞머리에서 서서히 나타나고 사라지는 거리(m)
        private const float FadeDistance = 0.5f;
        private const int MaxArrows = 16;
        // 화살표 자리 바닥을 찾을 때 위·아래로 쏘는 범위(m). 기술 여유값
        private const float ProbeUp = 4f;
        private const float ProbeDown = 8f;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        // 크기 1 기준 '>' 모양 (앞 = +Z, 폭 1, 깊이 0.8, 두께 0.25). 모든 화살표가 함께 쓴다
        private static Mesh _chevronMesh;

        private readonly Transform _root;
        private readonly MeshRenderer[] _renderers = new MeshRenderer[MaxArrows];
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private readonly Color _color;
        private readonly float _spacing;
        private readonly float _widthRatio;
        private readonly Vector2 _alpha;
        private readonly Vector2 _flowSpeed;
        private readonly LayerMask _groundMask;
        private float _phase;

        public TelegraphArrows(Transform parent, Material material, Color color, float spacing, float widthRatio,
                               Vector2 alpha, Vector2 flowSpeed, LayerMask groundMask)
        {
            _groundMask = groundMask;
            _color = color;
            _spacing = Mathf.Max(0.2f, spacing);
            _widthRatio = Mathf.Clamp01(widthRatio);
            _alpha = alpha;
            _flowSpeed = flowSpeed;

            _root = new GameObject("TelegraphArrows").transform;
            _root.SetParent(parent, false);
            Mesh mesh = GetChevronMesh();
            for (int i = 0; i < MaxArrows; i++)
            {
                var arrow = new GameObject($"Arrow_{i}");
                arrow.transform.SetParent(_root, false);
                arrow.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer meshRenderer = arrow.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = material;
                meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;
                meshRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                meshRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                meshRenderer.sortingOrder = 2;
                arrow.SetActive(false);
                _renderers[i] = meshRenderer;
            }

            _root.gameObject.SetActive(false);
        }

        /// <summary>경고 동안 매 프레임 부른다. 경로와 같은 값(발밑·방향·폭·길이·차오름·고정)을 받는다.</summary>
        public void Show(Vector3 origin, Vector3 direction, float width, float length, float fill, bool locked)
        {
            direction.y = 0f;
            float visibleLength = length * Mathf.Clamp01(fill);
            if (direction.sqrMagnitude < 0.0001f || width <= 0f || visibleLength <= 0.01f)
            {
                Hide();
                return;
            }

            if (!_root.gameObject.activeSelf)
                _root.gameObject.SetActive(true);

            // timeScale을 따른다 (전술 휠 0.3배에 같이 느려짐)
            _phase = (_phase + (locked ? _flowSpeed.y : _flowSpeed.x) * Time.deltaTime) % _spacing;
            direction.Normalize();
            var rotation = Quaternion.LookRotation(direction);
            Vector3 start = origin + Vector3.up * HeightOffset;
            float size = width * _widthRatio;
            float baseAlpha = locked ? _alpha.y : _alpha.x;

            for (int i = 0; i < MaxArrows; i++)
            {
                MeshRenderer arrow = _renderers[i];
                // 화살표 끝(앞머리)의 경로상 거리. 흐름 위상만큼 앞으로 밀린다
                float along = _phase + i * _spacing + size * 0.8f;
                if (along > visibleLength)
                {
                    if (arrow.gameObject.activeSelf)
                        arrow.gameObject.SetActive(false);
                    continue;
                }

                if (!arrow.gameObject.activeSelf)
                    arrow.gameObject.SetActive(true);

                // 경사에서는 화살표마다 아래 바닥에 붙이고 바닥 기울기에 맞춰 눕힌다 (평평하게 두면 오르막에서 땅에 묻힌다)
                Vector3 position = start + direction * along;
                Quaternion arrowRotation = rotation;
                if (_groundMask != 0
                    && Physics.Raycast(position + Vector3.up * ProbeUp, Vector3.down, out RaycastHit hit, ProbeUp + ProbeDown,
                                       _groundMask, QueryTriggerInteraction.Ignore))
                {
                    position = hit.point + hit.normal * HeightOffset;
                    arrowRotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(direction, hit.normal), hit.normal);
                }

                arrow.transform.SetPositionAndRotation(position, arrowRotation);
                arrow.transform.localScale = new Vector3(size, 1f, size);

                float fade = Mathf.Clamp01(along / FadeDistance) * Mathf.Clamp01((visibleLength - along) / FadeDistance);
                Color color = _color;
                color.a = baseAlpha * fade;
                _block.SetColor(BaseColorId, color);
                arrow.SetPropertyBlock(_block);
            }
        }

        public void Hide()
        {
            _phase = 0f;
            if (_root != null && _root.gameObject.activeSelf)
                _root.gameObject.SetActive(false);
        }

        private static Mesh GetChevronMesh()
        {
            if (_chevronMesh != null)
                return _chevronMesh;

            // 위에서 본 '>' (앞이 +Z). 바깥 V와 두께만큼 뒤로 민 안쪽 V를 이어 양팔을 만든다
            const float halfWidth = 0.5f;
            const float depth = 0.8f;
            const float thickness = 0.25f;
            Vector3[] vertices =
            {
                new Vector3(0f, 0f, 0f), // 0 앞 끝
                new Vector3(halfWidth, 0f, -depth), // 1 오른쪽 바깥
                new Vector3(halfWidth, 0f, -depth - thickness), // 2 오른쪽 안
                new Vector3(0f, 0f, -thickness), // 3 안쪽 끝
                new Vector3(-halfWidth, 0f, -depth - thickness), // 4 왼쪽 안
                new Vector3(-halfWidth, 0f, -depth) // 5 왼쪽 바깥
            };

            // 위에서 내려다볼 때 시계 방향이 앞면
            int[] triangles = { 0, 1, 2, 0, 2, 3, 0, 3, 4, 0, 4, 5 };
            _chevronMesh = new Mesh { name = "TelegraphChevron", vertices = vertices, triangles = triangles };
            _chevronMesh.RecalculateNormals();
            _chevronMesh.RecalculateBounds();
            return _chevronMesh;
        }
    }
}
