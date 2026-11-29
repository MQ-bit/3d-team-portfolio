using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BoneBreaker.Indicators
{
    public enum IndicatorShape
    {
        Rect = 0,
        Circle = 1,
        Sector = 2,
        SectorPair = 3,   // 11/29 (송재현): 꼭짓점·방향이 같은 부채꼴 둘을 한 도형으로 (광전사 우클릭 베기 + 충격파)
    }

    /// <summary>
    /// 바닥 범위 표시 (공용). 적 공격 경고, 동료·플레이어 스킬 범위, 기믹 위험 지역 등 어디서든 코드로 꺼내 쓴다.
    /// 도형: 직사각형(시작점·끝점·폭), 원(중심·반지름), 부채꼴(꼭짓점·방향·반지름·각도).
    /// 바닥 데칼로 그려(Indicator_Ground 셰이더) 바닥 높이가 달라도 Z-파이팅이 없고, 위를 보는 면에만 묻는다.
    ///
    /// 쓰는 법 (자세한 예시는 Docs/Indicator.md):
    ///   _indicator = GroundIndicator.Get(_style, gameObject).Circle(center, radius);   // 꺼내서 모양 정하기
    ///   _indicator.SetFill(progress).SetLocked(locked);                                   // 매 프레임 진행도·고정
    ///   GroundIndicator.Release(ref _indicator);                                          // 끝나면 반납 (참조도 비운다)
    /// 한 번 띄우고 잊는 경우: GroundIndicator.Get(_style).Circle(p, r).FillOver(1.2f);  // 1.2초 동안 차오른 뒤 스스로 반납
    ///
    /// owner를 넘기면 owner가 꺼지거나 파괴될 때 스스로 반납된다 (상태가 끊겨 Release를 못 불러도 바닥에 남지 않게).
    /// 풀에서 재사용하므로 Release 뒤에는 그 참조를 쓰지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GroundIndicator : MonoBehaviour
    {
        // 거친 테두리가 큐브 밖으로 잘리지 않게 도형 경계 상자를 이만큼(m) 넓힌다
        private const float BoxPadding = 0.3f;
        private const float MinSize = 0.001f;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int ShapeId = Shader.PropertyToID("_Shape");
        private static readonly int DimsId = Shader.PropertyToID("_Dims");
        private static readonly int BoxCenterId = Shader.PropertyToID("_BoxCenter");
        private static readonly int AlphasId = Shader.PropertyToID("_Alphas");

        private static readonly Stack<GroundIndicator> Pool = new();
        private static Transform _poolRoot;
        private static Mesh _cubeMesh;

        private MeshRenderer _renderer;
        private MaterialPropertyBlock _block;

        private IndicatorStyle _style;
        private Color _color;
        private bool _inUse;
        private bool _hasShape;

        private IndicatorShape _shape;
        private Vector4 _dims;
        private Vector2 _boxCenter;
        private Vector2 _inner;   // SectorPair의 안쪽 부채꼴 (반지름, 반각 라디안)

        private float _fill;
        private bool _locked;
        private float _lockedTime;

        private bool _autoFilling;
        private float _autoSeconds;
        private float _autoElapsed;
        private bool _autoRelease;

        private GameObject _owner;
        private bool _hasOwner;

        /// <summary>풀에서 꺼내 쓰는 중이면 true. 반납되면 false.</summary>
        public bool IsInUse => _inUse;
        public IndicatorShape Shape => _shape;
        public float Fill => _fill;
        public bool Locked => _locked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            // 도메인 리로드를 끈 채 플레이를 다시 시작해도 지난 플레이의 파괴된 오브젝트가 풀에 남지 않게
            Pool.Clear();
            _poolRoot = null;
        }

        /// <summary>
        /// 풀에서 하나 꺼낸다. 모양(Rect·Circle·Sector)을 정해야 보인다.
        /// owner: 이 오브젝트가 꺼지거나 파괴되면 스스로 반납된다 (없으면 null).
        /// style이 비어 있으면 경고를 남기고 보이지 않는 표시를 돌려준다 (부르는 쪽 코드가 깨지지 않게).
        /// </summary>
        public static GroundIndicator Get(IndicatorStyle style, GameObject owner = null)
        {
            GroundIndicator indicator = null;
            while (Pool.Count > 0 && indicator == null)
            {
                // 씬이 바뀌어 풀 루트가 파괴됐으면 남은 항목은 null이다
                indicator = Pool.Pop();
            }

            if (indicator == null)
            {
                indicator = Create();
            }

            indicator.Begin(style, owner);
            return indicator;
        }

        /// <summary>반납하고 참조를 비운다. 이미 비었거나 반납된 참조여도 괜찮다.</summary>
        public static void Release(ref GroundIndicator indicator)
        {
            if (indicator != null)
            {
                indicator.Release();
            }

            indicator = null;
        }

        /// <summary>start에서 end까지 폭 width(m)의 직사각형. 차오름은 start에서 end 쪽으로 간다.</summary>
        public GroundIndicator Rect(Vector3 start, Vector3 end, float width)
        {
            Vector3 delta = end - start;
            delta.y = 0f;
            return Rect(start, delta, width, delta.magnitude);
        }

        /// <summary>origin에서 direction(수평) 방향으로 길이 length, 폭 width(m)의 직사각형.</summary>
        public GroundIndicator Rect(Vector3 origin, Vector3 direction, float width, float length)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f || width <= MinSize || length <= MinSize)
            {
                return HideShape();
            }

            _shape = IndicatorShape.Rect;
            _dims = new Vector4(width, length, 0f, 0f);
            Place(origin, Quaternion.LookRotation(direction), new Vector2(0f, length * 0.5f), new Vector2(width, length));
            return this;
        }

        /// <summary>center를 중심으로 반지름 radius(m)의 원. 차오름은 가운데서 바깥으로 간다.</summary>
        public GroundIndicator Circle(Vector3 center, float radius)
        {
            if (radius <= MinSize)
            {
                return HideShape();
            }

            _shape = IndicatorShape.Circle;
            _dims = new Vector4(radius, 0f, 0f, 0f);
            Place(center, Quaternion.identity, Vector2.zero, new Vector2(radius * 2f, radius * 2f));
            return this;
        }

        /// <summary>
        /// apex(꼭짓점)에서 direction 방향으로 펼친 반지름 radius(m), 전체 각도 angle(도)의 부채꼴. 360이면 원과 같다.
        /// 차오름은 꼭짓점에서 바깥으로 간다.
        /// </summary>
        public GroundIndicator Sector(Vector3 apex, Vector3 direction, float radius, float angle)
        {
            direction.y = 0f;
            angle = Mathf.Clamp(angle, 0f, 360f);
            if (direction.sqrMagnitude < 0.0001f || radius <= MinSize || angle <= 0.01f)
            {
                return HideShape();
            }

            float halfAngle = angle * 0.5f * Mathf.Deg2Rad;
            _shape = IndicatorShape.Sector;
            _dims = new Vector4(radius, halfAngle, 0f, 0f);

            // 반각이 90도 이하면 앞쪽 반원 안에 들어가니 상자를 앞쪽만 잡는다
            Vector2 center;
            Vector2 size;
            if (halfAngle <= Mathf.PI * 0.5f)
            {
                center = new Vector2(0f, radius * 0.5f);
                size = new Vector2(radius * Mathf.Sin(halfAngle) * 2f, radius);
            }
            else
            {
                center = Vector2.zero;
                size = new Vector2(radius * 2f, radius * 2f);
            }

            Place(apex, Quaternion.LookRotation(direction), center, size);
            return this;
        }

        /// <summary>
        /// 11/29 (송재현): 꼭짓점·방향이 같은 두 부채꼴(안쪽 innerRadius·innerAngle, 바깥 outerRadius·outerAngle)을 한 도형으로 그린다.
        /// 두 표시를 겹쳐 그리면 겹친 곳에 테두리·투명도가 이중으로 남는데, 합친 윤곽 하나로 그려 이음매가 없다.
        /// 차오름(SetFill)은 안쪽 부채꼴에만 꼭짓점에서 바깥으로 차고, 바깥쪽은 범위만 옅게 보인다.
        /// </summary>
        public GroundIndicator SectorPair(Vector3 apex, Vector3 direction, float innerRadius, float innerAngle, float outerRadius, float outerAngle)
        {
            direction.y = 0f;
            innerAngle = Mathf.Clamp(innerAngle, 0f, 360f);
            outerAngle = Mathf.Clamp(outerAngle, 0f, 360f);
            if (direction.sqrMagnitude < 0.0001f || Mathf.Max(innerRadius, outerRadius) <= MinSize)
            {
                return HideShape();
            }

            float innerHalf = innerAngle * 0.5f * Mathf.Deg2Rad;
            float outerHalf = outerAngle * 0.5f * Mathf.Deg2Rad;
            _shape = IndicatorShape.SectorPair;
            _dims = new Vector4(outerRadius, outerHalf, 0f, 0f);
            _inner = new Vector2(innerRadius, innerHalf);

            // 경계 상자: 두 부채꼴을 다 담는다
            float radius = Mathf.Max(innerRadius, outerRadius);
            float half = Mathf.Max(innerHalf, outerHalf);
            Vector2 center;
            Vector2 size;
            if (half <= Mathf.PI * 0.5f)
            {
                float width = Mathf.Max(innerRadius * Mathf.Sin(innerHalf), outerRadius * Mathf.Sin(outerHalf)) * 2f;
                center = new Vector2(0f, radius * 0.5f);
                size = new Vector2(width, radius);
            }
            else
            {
                center = Vector2.zero;
                size = new Vector2(radius * 2f, radius * 2f);
            }

            Place(apex, Quaternion.LookRotation(direction), center, size);
            return this;
        }

        /// <summary>차오른 비율 0~1. 0이면 전체 범위만 옅게 보인다.</summary>
        public GroundIndicator SetFill(float fill)
        {
            _fill = Mathf.Clamp01(fill);
            _autoFilling = false;
            return this;
        }

        /// <summary>방향·지점이 고정됐으면 true. 차오른 부분이 진하게 깜빡인다 (고정 순간 가장 진하게 시작).</summary>
        public GroundIndicator SetLocked(bool locked)
        {
            if (locked && !_locked)
            {
                _lockedTime = 0f;
            }

            _locked = locked;
            return this;
        }

        /// <summary>이 표시만 색을 바꾼다 (투명도는 스타일을 따른다). 스타일 색으로 돌리려면 ResetColor.</summary>
        public GroundIndicator SetColor(Color color)
        {
            _color = color;
            return this;
        }

        public GroundIndicator ResetColor()
        {
            _color = _style != null ? _style.Color : Color.white;
            return this;
        }

        /// <summary>
        /// seconds 동안 0에서 1까지 저절로 차오른다 (timeScale을 따른다). 다 차면 releaseWhenDone이면 반납된다.
        /// 한 번 띄우고 잊는 경고(기믹 폭발 지점 등)에 쓴다. 도중에 SetFill을 부르면 자동 차오름은 멈춘다.
        /// </summary>
        public GroundIndicator FillOver(float seconds, bool releaseWhenDone = true)
        {
            _fill = 0f;
            _autoFilling = true;
            _autoSeconds = Mathf.Max(0.01f, seconds);
            _autoElapsed = 0f;
            _autoRelease = releaseWhenDone;
            return this;
        }

        /// <summary>바닥에서 지우고 풀에 돌려준다. 이 뒤로 이 참조를 쓰지 않는다 (static Release(ref)를 쓰면 참조도 비운다).</summary>
        public void Release()
        {
            // 씬이 내려가며 이미 파괴된 표시면 그대로 둔다 (풀에도 넣지 않는다)
            if (!_inUse || this == null)
            {
                return;
            }

            _inUse = false;
            _owner = null;
            _hasOwner = false;
            _autoFilling = false;
            gameObject.SetActive(false);
            Pool.Push(this);
        }

        private static GroundIndicator Create()
        {
            if (_poolRoot == null)
            {
                _poolRoot = new GameObject("[GroundIndicators]").transform;
            }

            if (_cubeMesh == null)
            {
                _cubeMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            }

            var go = new GameObject("GroundIndicator");
            go.transform.SetParent(_poolRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = _cubeMesh;
            MeshRenderer meshRenderer = go.AddComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

            GroundIndicator indicator = go.AddComponent<GroundIndicator>();
            indicator._renderer = meshRenderer;
            indicator._block = new MaterialPropertyBlock();
            return indicator;
        }

        private void Begin(IndicatorStyle style, GameObject owner)
        {
            _inUse = true;
            _style = style;
            _owner = owner;
            _hasOwner = owner != null;
            _hasShape = false;
            _fill = 0f;
            _locked = false;
            _lockedTime = 0f;
            _autoFilling = false;
            ResetColor();

            if (style == null || style.Material == null)
            {
                Debug.LogWarning("[GroundIndicator] 스타일이나 머티리얼이 비어 있어 표시를 그리지 않습니다.");
                _renderer.sharedMaterial = null;
            }
            else
            {
                _renderer.sharedMaterial = style.Material;
            }

            _renderer.enabled = false;
            gameObject.SetActive(true);
        }

        // pivot = 도형 원점(직사각형 시작점·원 중심·부채꼴 꼭짓점). boxCenter·boxSize는 도형 공간(미터, +Y = 앞) 기준 경계 상자
        private void Place(Vector3 pivot, Quaternion rotation, Vector2 boxCenter, Vector2 boxSize)
        {
            float height = _style != null ? _style.ProjectionHeight : 2f;
            boxSize += new Vector2(BoxPadding * 2f, BoxPadding * 2f);
            _boxCenter = boxCenter;
            _dims.z = boxSize.x;
            _dims.w = boxSize.y;

            // 부모(풀 루트)는 원점에 그대로 있으니 월드 기준으로 놓는다
            transform.SetPositionAndRotation(pivot + rotation * new Vector3(boxCenter.x, 0f, boxCenter.y), rotation);
            transform.localScale = new Vector3(boxSize.x, height, boxSize.y);
            _hasShape = true;
            _renderer.enabled = _renderer.sharedMaterial != null;
        }

        private GroundIndicator HideShape()
        {
            _hasShape = false;
            _renderer.enabled = false;
            return this;
        }

        private void LateUpdate()
        {
            if (!_inUse)
            {
                return;
            }

            // owner가 파괴되면 == null, 꺼지면 activeInHierarchy가 false
            if (_hasOwner && (_owner == null || !_owner.activeInHierarchy))
            {
                Release();
                return;
            }

            if (_autoFilling)
            {
                _autoElapsed += Time.deltaTime;
                _fill = Mathf.Clamp01(_autoElapsed / _autoSeconds);
                if (_fill >= 1f)
                {
                    _autoFilling = false;
                    if (_autoRelease)
                    {
                        Release();
                        return;
                    }
                }
            }

            if (_hasShape && _renderer.enabled)
            {
                Apply();
            }
        }

        private void Apply()
        {
            float fillAlpha = _style.FillAlpha;
            if (_locked)
            {
                // timeScale을 따른다 (전술 휠 0.3배에 같이 느려짐)
                _lockedTime += Time.deltaTime;
                float wave = 0.5f + 0.5f * Mathf.Cos(_lockedTime * _style.BlinkPerSecond * 2f * Mathf.PI);
                fillAlpha = Mathf.Lerp(_style.LockedAlphaMin, _style.LockedAlphaMax, wave);
            }

            _block.SetColor(ColorId, _color);
            _block.SetVector(ShapeId, new Vector4((float)_shape, _fill, _style.EdgeWidth, 0f));
            _block.SetVector(DimsId, _dims);
            // zw: SectorPair의 안쪽 부채꼴 (다른 도형은 쓰지 않는다)
            _block.SetVector(BoxCenterId, new Vector4(_boxCenter.x, _boxCenter.y, _inner.x, _inner.y));
            _block.SetVector(AlphasId, new Vector4(_style.AreaAlpha, fillAlpha, _style.EdgeAlpha, _style.FrontAlpha));
            _renderer.SetPropertyBlock(_block);
        }
    }
}
