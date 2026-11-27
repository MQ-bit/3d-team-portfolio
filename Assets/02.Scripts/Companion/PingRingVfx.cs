using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 핑 버프·디버프의 발밑 고리 (StatusDef.LoopVfx 프리팹 루트에 붙인다). 핑 색으로 캐릭터 발밑에 원을 그리고 따라다닌다.
    /// 프리팹마다 핑 종류와 반지름만 다르게 둔다. 색은 PingNames.ColorOf를 쓴다.
    /// _showDirection을 켜면(이동·위험 핑 가속) 빨라졌다는 것이 보이게: 켜질 때 고리가 크게 튀어나왔다 줄어들고,
    /// 움직이는 쪽으로 흐르는 화살표 두 개를 띄우고, 고리가 은은하게 맥박친다. 수치는 모두 연출 파라미터.
    /// </summary>
    public sealed class PingRingVfx : MonoBehaviour, IStatusVfx
    {
        private const int CircleSegments = 32;
        private const float GroundOffset = 0.06f;   // 연출값: 바닥과 겹쳐 깜빡이지 않게 띄우는 높이

        private static Material _lineMaterial;

        [Tooltip("고리 색을 정하는 핑 종류")]
        [SerializeField] private PingType _ping;
        [Tooltip("연출값. 고리 반지름 (m)")]
        [SerializeField] private float _radius = 0.7f;
        [Tooltip("연출값. 선 굵기 (m)")]
        [SerializeField] private float _width = 0.07f;
        [Tooltip("켜면 움직이는 쪽으로 흐르는 화살표와 맥박을 띄운다 (가속 버프용)")]
        [SerializeField] private bool _showDirection;

        private const float PopSeconds = 0.18f;      // 연출값: 켜질 때 튀어나왔다 줄어드는 시간
        private const float PopScale = 1.6f;         // 연출값: 켜질 때 처음 크기 배율
        private const float PulseSpeed = 9f;         // 연출값: 맥박 속도 (rad/s)
        private const float ArrowGap = 0.35f;        // 연출값: 고리 바깥에서 첫 화살표까지 (m)
        private const float ArrowSpacing = 0.3f;     // 연출값: 화살표 사이 (m)
        private const float ArrowSize = 0.22f;       // 연출값: 화살표 날개 길이 (m)
        private const float ArrowFlowSpeed = 1.2f;   // 연출값: 화살표가 앞으로 흐르는 속도 (간격/초)
        private const float MovingSpeed = 0.5f;      // 이보다 느리면 화살표를 숨긴다 (판정 여유값)
        private const float DirectionSmoothing = 12f; // 연출값: 방향이 휙 돌지 않게 따라가는 정도

        private LineRenderer _ring;
        private readonly LineRenderer[] _arrows = new LineRenderer[2];
        private Color _color;
        private float _startTime;
        private Vector3 _lastPosition;
        private Vector3 _direction;

        public void Begin(in StatusVfxContext context)
        {
            transform.SetParent(context.Target, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;

            _color = PingNames.ColorOf(_ping);
            _startTime = Time.time;
            _lastPosition = context.Target.position;
            _direction = Vector3.zero;

            _ring = CreateLine(gameObject, true, false);
            _ring.positionCount = CircleSegments;
            for (int i = 0; i < CircleSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / CircleSegments;
                _ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * _radius, GroundOffset, Mathf.Sin(angle) * _radius));
            }

            if (_showDirection)
            {
                for (int i = 0; i < _arrows.Length; i++)
                {
                    var child = new GameObject("Arrow");
                    child.transform.SetParent(transform, false);
                    _arrows[i] = CreateLine(child, false, true);
                    _arrows[i].positionCount = 3;
                    _arrows[i].enabled = false;
                }
            }

            UpdateLook();
        }

        private void LateUpdate()
        {
            if (_ring != null)
            {
                UpdateLook();
            }
        }

        private void UpdateLook()
        {
            float age = Time.time - _startTime;
            float pop = age < PopSeconds ? Mathf.Lerp(PopScale, 1f, age / PopSeconds) : 1f;
            transform.localScale = Vector3.one * pop;
            if (!_showDirection)
            {
                return;
            }

            // 맥박: 굵기와 밝기가 살짝 오르내린다
            float pulse = 0.5f + 0.5f * Mathf.Sin(age * PulseSpeed);
            _ring.widthMultiplier = _width * Mathf.Lerp(1f, 1.8f, pulse);
            Color ringColor = _color;
            ringColor.a = Mathf.Lerp(0.6f, 1f, pulse);
            _ring.startColor = _ring.endColor = ringColor;

            // 움직이는 방향 (부모를 따라다니므로 부모 위치 변화로 잰다)
            Transform target = transform.parent;
            Vector3 position = target != null ? target.position : transform.position;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Vector3 velocity = (position - _lastPosition) / dt;
            _lastPosition = position;
            velocity.y = 0f;
            bool moving = velocity.sqrMagnitude > MovingSpeed * MovingSpeed;
            if (moving)
            {
                Vector3 wanted = velocity.normalized;
                _direction = _direction.sqrMagnitude < 0.01f ? wanted : Vector3.Slerp(_direction, wanted, 1f - Mathf.Exp(-DirectionSmoothing * dt)).normalized;
            }

            var side = Vector3.Cross(Vector3.up, _direction);
            float flow = Mathf.Repeat(age * ArrowFlowSpeed, 1f);
            for (int i = 0; i < _arrows.Length; i++)
            {
                LineRenderer arrow = _arrows[i];
                arrow.enabled = moving;
                if (!moving)
                {
                    continue;
                }

                // 앞으로 흘러가며 앞쪽 화살표는 사라지고 뒤에서 새로 생긴다
                float t = (i + flow) / _arrows.Length;
                Vector3 tip = position + Vector3.up * GroundOffset + _direction * (_radius + ArrowGap + t * ArrowSpacing * _arrows.Length);
                Vector3 back = -_direction * ArrowSize;
                arrow.SetPosition(0, tip + back + side * ArrowSize);
                arrow.SetPosition(1, tip);
                arrow.SetPosition(2, tip + back - side * ArrowSize);
                Color arrowColor = _color;
                arrowColor.a = Mathf.Sin(t * Mathf.PI);
                arrow.startColor = arrow.endColor = arrowColor;
            }
        }

        public void SetIntensity(float intensity)
        {
        }

        // 버프가 켜졌다 꺼졌다 자주 바뀌므로 사그라들지 않고 바로 지운다 (예전 고리와 같다)
        public void End(bool immediate)
        {
            Destroy(gameObject);
        }

        private LineRenderer CreateLine(GameObject owner, bool loop, bool worldSpace)
        {
            LineRenderer line = owner.AddComponent<LineRenderer>();
            line.sharedMaterial = GetMaterial();
            line.loop = loop;
            line.useWorldSpace = worldSpace;
            line.widthMultiplier = worldSpace ? _width * 1.4f : _width;   // 화살표는 고리보다 조금 굵게 (연출값)
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.startColor = line.endColor = _color;
            return line;
        }

        private static Material GetMaterial()
        {
            if (_lineMaterial == null)
            {
                var shader = Shader.Find("Sprites/Default");
                if (shader == null)
                {
                    shader = Shader.Find("Universal Render Pipeline/Unlit");
                }

                _lineMaterial = new Material(shader);
            }

            return _lineMaterial;
        }
    }
}
