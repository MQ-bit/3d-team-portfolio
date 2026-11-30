using BoneBreaker.Indicators;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 바닥 경고 표시 (기획 7.3·10장). Brute 돌진 경로 직사각형(ShowRect)과 Rogue 착지 원(ShowCircle, HJ16).
    /// 바닥에 눕힌 도형 두 장: 전체 범위(옅게) + 차오르는 부분. 직사각형은 적 발밑에서 앞으로, 원은 가운데서 바깥으로 차오른다.
    /// 방향·지점이 고정되면 차오른 부분이 진하게 깜빡인다.
    /// 언제 보이고 숨길지는 상태(ChargeState·PounceState)가 정한다: 경고 동안 매 프레임 Show…, 끝나거나 끊기면 Hide.
    /// 색·투명도·깜빡임은 연출 값이라 여기 둔다. 폭·길이는 부르는 쪽이 EnemyData에서 읽어 넘긴다.
    /// 스타일(IndicatorStyle_Enemy_Brute·Rogue·Bomber)을 넣으면 팀 공용 바닥 표시(GroundIndicator, 데칼·거친 테두리)로 그린다.
    /// 적마다 특색: 폭탄병은 차오를수록 주황→빨강(_tintWithFill), Brute는 경로 안에 진행 방향 화살표(TelegraphArrows).
    /// 비우면 아래 머티리얼로 그리는 예전 방식이다 (Test_Indicator 씬의 전후 비교가 이 방식을 쓴다).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TelegraphView : MonoBehaviour
    {
        // 바닥과 같은 높이면 깜빡인다(Z-fighting). 차오르는 부분은 그 위에 조금 더 띄운다
        private const float GroundOffset = 0.03f;
        private const float FillOffset = 0.005f;
        // 원 둘레를 나누는 조각 수. 쿼터뷰 크기(반지름 1~2m)에서 모서리가 보이지 않을 만큼
        private const int CircleSegments = 48;
        // 경사 높이를 잴 때 경로를 나누는 간격(m)과 위·아래로 쏘는 범위(m). 기술 여유값
        private const float SlopeProbeStep = 1f;
        private const float SlopeProbeUp = 4f;
        private const float SlopeProbeDown = 8f;
        // 원 안 바닥 높이를 잴 때 고리 수와 방향 수 (가운데 + 고리마다 방향 수만큼)
        private const int CircleProbeRings = 2;
        private const int CircleProbeDirections = 8;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("공용 바닥 표시 스타일 (06.ScriptableObjects/Indicator/IndicatorStyle_Enemy). 넣으면 아래 예전 방식 값은 쓰지 않는다")]
        [SerializeField] private IndicatorStyle _style;

        [Header("차오름에 따라 색 바꾸기 (폭탄병 심지)")]
        [Tooltip("켜면 차오름 0에서 아래 색으로 시작해 1에서 스타일 색이 된다")]
        [SerializeField] private bool _tintWithFill;
        [SerializeField] private Color _tintStartColor = new Color(1f, 0.5f, 0.05f, 1f);

        [Header("직사각형 안 진행 방향 화살표 (Brute 돌진)")]
        [Tooltip("켜면 직사각형 경고 안에 >>> 화살표를 그린다")]
        [SerializeField] private bool _rectArrows;
        [Tooltip("화살표용 반투명 Unlit 머티리얼 (M_Enemy_Telegraph). 색은 아래 값으로 덮어쓴다")]
        [SerializeField] private Material _arrowMaterial;
        [SerializeField] private Color _arrowColor = new Color(1f, 0.45f, 0.35f, 1f);
        [Tooltip("화살표 사이 간격(m)")]
        [SerializeField, Min(0.2f)] private float _arrowSpacing = 0.9f;
        [Tooltip("경로 폭 대비 화살표 폭")]
        [SerializeField, Range(0.1f, 1f)] private float _arrowWidthRatio = 0.45f;
        [Tooltip("투명도 (x = 조준 중, y = 방향 고정 뒤)")]
        [SerializeField] private Vector2 _arrowAlpha = new Vector2(0.5f, 0.9f);
        [Tooltip("앞으로 흐르는 속도 m/s (x = 조준 중, y = 방향 고정 뒤)")]
        [SerializeField] private Vector2 _arrowFlowSpeed = new Vector2(0.8f, 4f);

        [Header("경사")]
        [Tooltip("경로·원 안 바닥 높이를 재는 레이어 (Ground). 비우면 기준점 높이 하나로 그린다 → 경사에서는 스타일의 투영 높이를 넘는 곳이 잘린다")]
        [SerializeField] private LayerMask _groundMask;

        [Header("예전 방식 (스타일이 비었을 때만)")]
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
        // 지금 그리는 도형 (도형이 바뀔 때만 메시·회전을 바꾼다)
        private bool _isCircle;
        private Mesh _quadMesh;
        private MeshFilter _areaFilter;
        private MeshFilter _fillFilter;

        // 공용 바닥 표시. 보이는 동안만 풀에서 빌리고 Hide에서 돌려준다
        private GroundIndicator _indicator;
        private TelegraphArrows _arrows;

        // 반지름 1, 위를 보는 원. 모든 TelegraphView가 함께 쓴다
        private static Mesh _circleMesh;

        public bool IsVisible => _indicator != null || (_root != null && _root.gameObject.activeSelf);

        private bool UsesSharedIndicator => _style != null;

        private void Awake()
        {
            if (_rectArrows)
            {
                if (_arrowMaterial != null)
                {
                    _arrows = new TelegraphArrows(transform, _arrowMaterial, _arrowColor, _arrowSpacing, _arrowWidthRatio,
                                                  _arrowAlpha, _arrowFlowSpeed, _groundMask);
                }
                else
                {
                    Debug.LogWarning($"[TelegraphView] {name}: 화살표 머티리얼이 없어 화살표 없이 그립니다.", this);
                }
            }

            if (UsesSharedIndicator)
                return;

            if (_material == null)
            {
                Debug.LogWarning($"[TelegraphView] {name}: 머티리얼이 없어 경고 표시를 그리지 않습니다.", this);
                enabled = false;
                return;
            }

            _block = new MaterialPropertyBlock();
            _root = new GameObject("Telegraph").transform;
            _root.SetParent(transform, false);
            _quadMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            _areaQuad = CreateQuad("Area", out _areaRenderer, out _areaFilter, 0);
            _fillQuad = CreateQuad("Fill", out _fillRenderer, out _fillFilter, 1);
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
            if (UsesSharedIndicator)
            {
                // 크기가 0이거나 방향이 없으면 GroundIndicator가 알아서 숨긴다.
                // 바닥 데칼은 기준점 위아래 '투영 높이'의 절반 안만 칠한다 → 경사로는 경로 바닥 높이의 가운데에 기준점을 두고 높이 차만큼 늘린다
                Vector3 pivot = AtPathMidHeight(origin, direction, length, out float spread);
                FitProjection(Borrow(fill).Rect(pivot, direction, width, length).SetFill(fill).SetLocked(locked), spread);
                if (_arrows != null)
                    _arrows.Show(origin, direction, width, length, fill, locked);
                return;
            }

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
            SetShape(false);

            // 부모(적) 회전·크기와 상관없이 월드 기준으로 놓는다
            _root.SetPositionAndRotation(origin + Vector3.up * GroundOffset, Quaternion.LookRotation(direction));
            PlaceQuad(_areaQuad, width, length, 0f);
            float fillLength = length * Mathf.Clamp01(fill);
            _fillQuad.gameObject.SetActive(fillLength > 0.001f);
            PlaceQuad(_fillQuad, width, fillLength, FillOffset);

            ApplyAlpha(locked);
        }

        // 경로를 따라 바닥 높이를 재어 가장 낮은 곳과 높은 곳의 가운데 높이로 origin을 옮긴다 (경사로 돌진 경고가 중간에 잘리지 않게).
        // spread = 가장 높은 곳 - 가장 낮은 곳 (FitProjection이 투영 높이를 이만큼 늘린다)
        private Vector3 AtPathMidHeight(Vector3 origin, Vector3 direction, float length, out float spread)
        {
            spread = 0f;
            direction.y = 0f;
            if (_groundMask == 0 || direction.sqrMagnitude < 0.0001f || length <= 0f)
                return origin;

            direction.Normalize();
            float min = origin.y;
            float max = origin.y;
            int steps = Mathf.CeilToInt(length / SlopeProbeStep);
            for (int i = 1; i <= steps; i++)
            {
                Vector3 point = origin + direction * Mathf.Min(length, i * SlopeProbeStep);
                if (!Physics.Raycast(point + Vector3.up * SlopeProbeUp, Vector3.down, out RaycastHit hit,
                                     SlopeProbeUp + SlopeProbeDown, _groundMask, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                min = Mathf.Min(min, hit.point.y);
                max = Mathf.Max(max, hit.point.y);
            }

            origin.y = (min + max) * 0.5f;
            spread = max - min;
            return origin;
        }

        // 원 안 바닥 높이를 재어 가장 낮은 곳과 높은 곳의 가운데 높이로 center를 옮긴다 (경사에 걸친 폭탄병 원이 반쪽만 보이지 않게).
        // 가운데에서 NavMesh 직선으로 갈 수 있는 바닥만 센다: 턱 위 폭탄이 턱 아래 바닥(폭발이 닿지 않는 곳)까지 칠하지 않게
        private Vector3 AtCircleMidHeight(Vector3 center, float radius, out float spread)
        {
            spread = 0f;
            if (_groundMask == 0 || radius <= 0f)
                return center;

            float min = center.y;
            float max = center.y;
            for (int ring = 1; ring <= CircleProbeRings; ring++)
            {
                float distance = radius * ring / CircleProbeRings;
                for (int i = 0; i < CircleProbeDirections; i++)
                {
                    float angle = i * Mathf.PI * 2f / CircleProbeDirections;
                    Vector3 point = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
                    if (EnemyMotor.RaycastWall(center, point, NavMesh.AllAreas, out _))
                        continue;
                    if (!Physics.Raycast(point + Vector3.up * SlopeProbeUp, Vector3.down, out RaycastHit hit,
                                         SlopeProbeUp + SlopeProbeDown, _groundMask, QueryTriggerInteraction.Ignore))
                    {
                        continue;
                    }

                    min = Mathf.Min(min, hit.point.y);
                    max = Mathf.Max(max, hit.point.y);
                }
            }

            center.y = (min + max) * 0.5f;
            spread = max - min;
            return center;
        }

        // 공용 표시의 투영 높이(스타일 값, 위아래 절반씩)를 바닥 높이 차만큼 늘린다. 평지(spread 0)는 스타일 값 그대로다.
        // 스타일 값을 크게 잡으면 평지에서도 턱 아래·위 다른 층 바닥까지 칠하므로, 필요한 만큼만 이 표시 하나에서 늘린다.
        // GroundIndicator는 Rect·Circle을 부를 때마다 크기를 스타일 값으로 다시 놓으므로 매 프레임 그 뒤에 덮어쓴다
        // TODO(JU): GroundIndicator에 투영 높이를 직접 정하는 API가 생기면 그걸로 바꾼다 (지금은 빌린 동안 transform 크기만 바꾼다)
        private void FitProjection(GroundIndicator indicator, float spread)
        {
            if (indicator == null || spread <= 0.01f)
                return;

            Transform box = indicator.transform;
            Vector3 scale = box.localScale;
            scale.y = _style.ProjectionHeight + spread;
            box.localScale = scale;
        }

        /// <summary>
        /// 원을 그린다 (경고 동안 매 프레임 부른다).
        /// center = 원 가운데(바닥), fill = 0~1 (가운데서부터 차오른 반지름 비율), locked = 지점 고정 뒤(진하게 깜빡임).
        /// </summary>
        public void ShowCircle(Vector3 center, float radius, float fill, bool locked)
        {
            if (UsesSharedIndicator)
            {
                // 바닥 데칼은 기준점 위아래 '투영 높이'의 절반 안만 칠한다 → 경사에 걸치면 원 안 바닥 높이의 가운데에 기준점을 두고 높이 차만큼 늘린다
                Vector3 pivot = AtCircleMidHeight(center, radius, out float spread);
                FitProjection(Borrow(fill).Circle(pivot, radius).SetFill(fill).SetLocked(locked), spread);
                return;
            }

            if (_root == null)
                return;

            if (radius <= 0f)
            {
                Hide();
                return;
            }

            if (!_root.gameObject.activeSelf)
                _root.gameObject.SetActive(true);
            SetShape(true);

            _root.SetPositionAndRotation(center + Vector3.up * GroundOffset, Quaternion.identity);
            _areaQuad.localPosition = Vector3.zero;
            _areaQuad.localScale = new Vector3(radius, 1f, radius);
            float fillRadius = radius * Mathf.Clamp01(fill);
            _fillQuad.gameObject.SetActive(fillRadius > 0.001f);
            _fillQuad.localPosition = new Vector3(0f, FillOffset, 0f);
            _fillQuad.localScale = new Vector3(Mathf.Max(fillRadius, 0.0001f), 1f, Mathf.Max(fillRadius, 0.0001f));

            ApplyAlpha(locked);
        }

        public void Hide()
        {
            GroundIndicator.Release(ref _indicator);
            if (_arrows != null)
                _arrows.Hide();
            _wasLocked = false;
            if (_root != null && _root.gameObject.activeSelf)
                _root.gameObject.SetActive(false);
        }

        // owner = 이 적(또는 떨어진 폭탄). 꺼지면 OnDisable → Hide에서 먼저 돌려주므로 자동 반납에 기대지 않는다.
        // 씬이 바뀌어 파괴된 표시는 Unity의 == null로 걸러 새로 빌린다 (??=는 파괴된 오브젝트를 못 거른다)
        private GroundIndicator Borrow(float fill)
        {
            if (_indicator == null)
                _indicator = GroundIndicator.Get(_style, gameObject);
            if (_tintWithFill)
                _indicator.SetColor(Color.Lerp(_tintStartColor, _style.Color, Mathf.Clamp01(fill)));
            return _indicator;
        }

        // 전체 범위와 차오른 부분의 투명도. 고정 순간 가장 진하게 시작해서 깜빡인다
        private void ApplyAlpha(bool locked)
        {
            if (locked && !_wasLocked)
                _lockedTime = 0f;
            _wasLocked = locked;

            float fillAlpha = _fillAlpha;
            if (locked)
            {
                // timeScale을 따른다(전술 휠 0.3배에 같이 느려짐)
                _lockedTime += Time.deltaTime;
                float wave = 0.5f + 0.5f * Mathf.Cos(_lockedTime * _blinkPerSecond * 2f * Mathf.PI);
                fillAlpha = Mathf.Lerp(_lockedAlphaMin, _lockedAlphaMax, wave);
            }

            SetAlpha(_areaRenderer, _areaAlpha);
            SetAlpha(_fillRenderer, fillAlpha);
        }

        // 직사각형(눕힌 Quad)과 원(처음부터 위를 보는 메시)을 바꾼다
        private void SetShape(bool circle)
        {
            if (_isCircle == circle && _areaFilter.sharedMesh != null)
                return;
            _isCircle = circle;

            Mesh mesh = circle ? GetCircleMesh() : _quadMesh;
            Quaternion rotation = circle ? Quaternion.identity : Quaternion.Euler(90f, 0f, 0f);
            _areaFilter.sharedMesh = mesh;
            _fillFilter.sharedMesh = mesh;
            _areaQuad.localRotation = rotation;
            _fillQuad.localRotation = rotation;
        }

        private static Mesh GetCircleMesh()
        {
            if (_circleMesh != null)
                return _circleMesh;

            var vertices = new Vector3[CircleSegments + 1];
            int[] triangles = new int[CircleSegments * 3];
            vertices[0] = Vector3.zero;
            for (int i = 0; i < CircleSegments; i++)
            {
                float angle = i * 2f * Mathf.PI / CircleSegments;
                vertices[i + 1] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                // 위에서 내려다볼 때 시계 방향이어야 앞면이다 (각도가 커지면 위에서 보기에 반시계라 뒤 꼭짓점을 먼저 둔다)
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = (i + 1) % CircleSegments + 1;
                triangles[i * 3 + 2] = i + 1;
            }

            _circleMesh = new Mesh { name = "TelegraphCircle", vertices = vertices, triangles = triangles };
            _circleMesh.RecalculateNormals();
            _circleMesh.RecalculateBounds();
            return _circleMesh;
        }

        private Transform CreateQuad(string quadName, out MeshRenderer meshRenderer, out MeshFilter meshFilter, int sortingOrder)
        {
            var quad = new GameObject(quadName);
            quad.transform.SetParent(_root, false);
            // 기본 Quad는 XY 평면에 -Z를 본다. X축 90도로 눕히면 위를 보고, 로컬 Y가 앞(진행 방향)이 된다
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            meshFilter = quad.AddComponent<MeshFilter>();
            meshFilter.sharedMesh = _quadMesh;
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
