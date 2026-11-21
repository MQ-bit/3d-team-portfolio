using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 시전 중에 떠 있는 빛나는 마법책. Show로 펼쳐지고, 켜져 있는 동안 책장이 차례로 넘어가며, Hide로 사라진다.
    /// 책은 모델 없이 코드로 만든다: 펼친 표지·책장 더미(정적 메시 하나) + 넘어가는 책장들(매 프레임 다시 짜는 메시 하나).
    /// 두 메시 모두 정점 색으로 밝기를 나누고 반투명·양면 재질 하나로 그려 발광체처럼 보인다 (뒤에 가산 빛 Glow).
    /// 책의 기준: 책등이 로컬 Z축, 펼친 책장이 ±X로 뻗고, 책장 면이 +Y(위)를 본다.
    /// 수치는 모두 연출 값이다(게임플레이에 영향 없음).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SpellbookVfx : MonoBehaviour
    {
        private const int Segments = 10;
        private const float StackThickness = 0.035f;
        private const float CoverThickness = 0.012f;
        private const float CoverMargin = 0.025f;
        private const float SigilHeightRatio = 0.42f; // 왼쪽 면에서 문양이 차지하는 높이 비율
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Header("모양")]
        [Tooltip("반투명·양면 재질 (Particles/Unlit, 정점 색 사용)")]
        [SerializeField] private Material _material;

        [SerializeField, ColorUsage(false, true)] private Color _color = new Color(0.55f, 1.15f, 0.75f, 1f);

        [Tooltip("표지·책장 더미의 불투명도 (밝은 바닥에서도 보이게 반투명으로 섞는다)")]
        [SerializeField, Range(0.1f, 1f)] private float _opacity = 0.55f;

        [Tooltip("넘어가는 책장의 불투명도. 책 위에서 넘어가는 장이 묻히지 않게 더 진하게")]
        [SerializeField, Range(0.1f, 1f)] private float _flipOpacity = 0.6f;

        [Tooltip("책장 한 쪽의 폭(m, 책등에서 바깥 끝까지)")]
        [SerializeField, Min(0.05f)] private float _pageWidth = 0.3f;

        [Tooltip("책장 높이(m, 책등 방향 길이)")]
        [SerializeField, Min(0.05f)] private float _pageHeight = 0.4f;

        [Tooltip("펼친 책장이 수평에서 들린 각도")]
        [SerializeField, Range(0f, 45f)] private float _openAngle = 14f;

        [SerializeField, Range(0f, 1f)] private float _coverBrightness = 0.4f;
        [SerializeField, Range(0f, 1f)] private float _stackBrightness = 0.55f;
        [Tooltip("넘어가는 책장의 밝기. 1보다 크면 책 위에서 넘어가는 장이 더 하얗게 떠 보인다")]
        [SerializeField, Range(0f, 3f)] private float _flipBrightness = 1.4f;

        [Header("꾸밈")]
        [Tooltip("표지 테두리·모서리 장식 밝기")]
        [SerializeField, Range(0f, 3f)] private float _rimBrightness = 1.3f;

        [Tooltip("책장 글줄·책등 줄 밝기")]
        [SerializeField, Range(0f, 3f)] private float _lineBrightness = 1.6f;

        [Tooltip("책갈피 정점 색 (책 색에 곱해진다)")]
        [SerializeField, ColorUsage(false, true)] private Color _ribbonColor = new Color(1.9f, 0.9f, 0.45f, 1f);

        [Tooltip("왼쪽 면 위쪽에 새길 문양 재질 (가산, 예: M_VFX_SigilAdd). 비우면 그 자리에도 글줄")]
        [SerializeField] private Material _pageSigilMaterial;

        [Tooltip("책 뒤에서 천천히 도는 마법진 (Quad, 가산 재질). 비우면 없음")]
        [SerializeField] private Renderer _circle;

        [SerializeField] private float _circleSpinSpeed = 30f;
        [SerializeField, Range(0f, 1f)] private float _circleOpacity = 0.5f;

        [Header("넘김")]
        [Tooltip("책장 한 장이 넘어가는 시간(초)")]
        [SerializeField, Min(0.05f)] private float _flipSeconds = 0.5f;

        [Tooltip("다음 책장이 넘어가기 시작하는 간격(초)")]
        [SerializeField, Min(0.02f)] private float _flipInterval = 0.2f;

        [Tooltip("넘어가는 중간에 책장 끝이 뒤처져 휘는 정도(도)")]
        [SerializeField, Range(0f, 150f)] private float _curlDegrees = 110f;

        [SerializeField, Range(1, 8)] private int _maxPages = 5;

        [Header("나타남·사라짐")]
        [SerializeField, Min(0.01f)] private float _appearSeconds = 0.18f;
        [SerializeField, Min(0.01f)] private float _releaseSeconds = 0.35f;
        [SerializeField, Min(0.01f)] private float _abortSeconds = 0.12f;

        [Tooltip("시전이 끝나는 순간 잠깐 밝아지는 배율")]
        [SerializeField, Min(1f)] private float _releaseFlash = 2f;

        [Header("떠 있기")]
        [SerializeField, Min(0f)] private float _bobHeight = 0.04f;
        [SerializeField, Min(0f)] private float _bobSpeed = 2.4f;

        [Tooltip("밝기가 일렁이는 정도 (0 = 일정)")]
        [SerializeField, Range(0f, 0.5f)] private float _pulse = 0.15f;

        [Tooltip("시전자 방향과 상관없이 책을 화면 쪽으로 돌린다 (끄면 프리팹에 놓인 방향 그대로)")]
        [SerializeField] private bool _faceCamera = true;

        [Tooltip("책장 면이 카메라(0)와 위쪽(1) 중 어디를 볼지. 0이면 책이 화면 정면을 본다")]
        [SerializeField, Range(0f, 1f)] private float _faceUpBlend = 0f;

        [Tooltip("책등을 화면 위쪽에서 비트는 각도(도). 비스듬해야 넘어가는 책장이 휘는 모습이 보인다")]
        [SerializeField, Range(-80f, 80f)] private float _spineYaw = 0f;

        [Tooltip("책을 책등 축으로 기울이는 각도(도). 기울여야 넘어가는 책장이 정면에서 옆면만 보이지 않는다")]
        [SerializeField, Range(-80f, 80f)] private float _spineRoll = 0f;

        [Tooltip("켜면 부모(시전자) 기준 화면 쪽 자리에 둔다: x = 화면 오른쪽, y = 위, z = 카메라 쪽(수평). 기본은 머리(모자) 위. 끄면 프리팹에 놓인 자리 그대로")]
        [SerializeField] private bool _useScreenOffset = true;

        [SerializeField] private Vector3 _screenOffset = new Vector3(0f, 3.45f, 0f);

        [Header("곁들임 (비워도 됨)")]
        [Tooltip("책장에서 피어오르는 빛 입자 (Looping)")]
        [SerializeField] private ParticleSystem _sparks;

        [Tooltip("책 뒤의 은은한 빛 (카메라를 보게 돌린다)")]
        [SerializeField] private Renderer _glow;

        private Transform _book;
        private MeshRenderer _bodyRenderer;
        private MeshRenderer _pageRenderer;
        private MeshRenderer _sigilRenderer;
        private Mesh _pageMesh;
        private Mesh _sigilMesh;
        private Vector3 _circleBaseScale = Vector3.one;
        private Vector3[] _pageVertices;
        private float[] _pageStart;
        private MaterialPropertyBlock _block;
        private Vector3 _bookBasePosition;

        private float _alpha;
        private float _target;
        private float _flash;
        private float _nextFlipTime;
        private float _clock;
        private bool _built;
        private bool _hiddenApplied;

        public bool IsShowing => _target > 0f;

        private void Awake()
        {
            Build();
            ApplyVisuals();
        }

        private void OnDisable()
        {
            _alpha = 0f;
            _target = 0f;
            _flash = 0f;
            if (_pageStart != null)
            {
                for (int i = 0; i < _pageStart.Length; i++)
                    _pageStart[i] = float.NegativeInfinity;
            }

            if (_sparks != null)
                _sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ApplyVisuals();
        }

        private void OnDestroy()
        {
            if (_pageMesh != null)
                Destroy(_pageMesh);
            if (_sigilMesh != null)
                Destroy(_sigilMesh);
            if (_bodyRenderer != null)
                Destroy(_bodyRenderer.GetComponent<MeshFilter>().sharedMesh);
        }

        /// <summary>책을 펼친다. 켜져 있는 동안 책장이 계속 넘어간다.</summary>
        public void Show()
        {
            Build();
            if (_target <= 0f)
                _nextFlipTime = _clock + _appearSeconds * 0.5f;
            _target = 1f;
            if (_sparks != null)
                _sparks.Play(true);
        }

        /// <summary>책을 거둔다. aborted가 아니면(시전 완료) 한 번 번쩍인 뒤 사라지고, aborted면 빨리 꺼진다.</summary>
        public void Hide(bool aborted)
        {
            if (_target <= 0f)
                return;

            _target = 0f;
            _flash = aborted ? 0f : 1f;
            if (_sparks != null)
            {
                _sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                if (!aborted)
                    _sparks.Emit(12);
            }
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        private void LateUpdate()
        {
            if (_alpha <= 0.001f)
                return;

            Camera view = Camera.main;
            if (view == null)
                return;

            FaceView(view.transform.rotation);
        }

        /// <summary>
        /// 시전자가 어느 쪽을 보든 책이 화면 쪽으로 펼쳐져 보이게 돌린다.
        /// 책장 면(+Y)은 카메라 쪽과 위쪽의 중간을 보고, 책등(+Z)은 화면 위쪽으로 둔다.
        /// </summary>
        private void FaceView(Quaternion viewRotation)
        {
            Transform owner = transform.parent;
            if (_useScreenOffset && owner != null)
            {
                Vector3 right = Vector3.ProjectOnPlane(viewRotation * Vector3.right, Vector3.up).normalized;
                Vector3 toCameraFlat = Vector3.ProjectOnPlane(viewRotation * Vector3.back, Vector3.up).normalized;
                transform.position = owner.position + right * _screenOffset.x + Vector3.up * _screenOffset.y
                                     + toCameraFlat * _screenOffset.z;
            }

            if (_faceCamera)
            {
                Vector3 toCamera = viewRotation * Vector3.back;
                Vector3 normal = Vector3.Slerp(toCamera, Vector3.up, _faceUpBlend).normalized;
                // 책등을 화면 위쪽에서 조금 비틀어 둔다. 똑바로 두면 넘어가는 책장이 중간에 옆면만 보여 거의 안 보인다
                Vector3 spine = Quaternion.AngleAxis(_spineYaw, normal)
                                * Vector3.ProjectOnPlane(viewRotation * Vector3.up, normal);
                if (spine.sqrMagnitude > 0.0001f)
                    transform.rotation = Quaternion.LookRotation(spine.normalized, normal) * Quaternion.Euler(0f, 0f, _spineRoll);
            }

            if (_glow != null)
                _glow.transform.rotation = viewRotation;
        }

        private void Step(float deltaTime)
        {
            if (!_built)
                return;

            // 시계는 숨겨져 있어도 흐른다 (넘어가던 책장이 다음에 펼칠 때 중간부터 이어지지 않게)
            _clock += deltaTime;

            // 완전히 숨겨진 뒤에는 책장 메시를 매 프레임 다시 올리지 않는다 (렌더러가 꺼져 있어 숨겨진 모습은 한 번만 반영)
            bool hidden = _target <= 0f && _alpha <= 0f && _flash <= 0f;
            if (hidden && _hiddenApplied)
                return;
            _hiddenApplied = hidden;

            float seconds = _target > _alpha ? _appearSeconds : (_flash > 0f ? _releaseSeconds : _abortSeconds);
            _alpha = Mathf.MoveTowards(_alpha, _target, deltaTime / seconds);
            _flash = Mathf.MoveTowards(_flash, 0f, deltaTime / _releaseSeconds);

            if (_target > 0f && _clock >= _nextFlipTime)
            {
                StartFlip();
                _nextFlipTime = _clock + _flipInterval;
            }

            UpdatePages();
            ApplyVisuals();
        }

        private void StartFlip()
        {
            for (int i = 0; i < _pageStart.Length; i++)
            {
                if (_clock - _pageStart[i] >= _flipSeconds)
                {
                    _pageStart[i] = _clock;
                    return;
                }
            }
        }

        private void ApplyVisuals()
        {
            if (!_built)
                return;

            bool visible = _alpha > 0.001f;
            _bodyRenderer.enabled = visible;
            _pageRenderer.enabled = visible;
            if (_sigilRenderer != null)
                _sigilRenderer.enabled = visible;
            if (_glow != null)
                _glow.enabled = visible;
            if (_circle != null)
                _circle.enabled = visible;
            if (!visible)
                return;

            // 펼쳐질 때 살짝 커지며 나타나고, 사라질 때는 위로 떠오르며 옅어진다
            float eased = 1f - (1f - _alpha) * (1f - _alpha);
            float rise = _target > 0f ? 0f : (1f - _alpha) * 0.15f;
            float bob = Mathf.Sin(_clock * _bobSpeed) * _bobHeight;
            _book.localPosition = _bookBasePosition + new Vector3(0f, bob + rise, 0f);
            _book.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, eased);

            float pulse = 1f + Mathf.Sin(_clock * 7.3f) * _pulse;
            float flash = 1f + _flash * (_releaseFlash - 1f);
            Color tint = _color * (pulse * flash);
            tint.a = _alpha;

            _block.SetColor(BaseColorId, tint);
            _bodyRenderer.SetPropertyBlock(_block);
            _pageRenderer.SetPropertyBlock(_block);
            if (_sigilRenderer != null)
                _sigilRenderer.SetPropertyBlock(_block);
            if (_glow != null)
                SetFaded(_glow, tint, 0.4f);

            if (_circle != null)
            {
                // 책 뒤(책장 면 아래)에 눕혀 두고 제자리에서 돈다. 펼쳐질 때 함께 커진다
                float spin = Mathf.Repeat(_clock * _circleSpinSpeed, 360f);
                _circle.transform.localRotation = Quaternion.Euler(90f, 0f, 0f) * Quaternion.Euler(0f, 0f, spin);
                _circle.transform.localScale = _circleBaseScale * Mathf.Lerp(0.3f, 1f, eased);
                SetFaded(_circle, tint, _circleOpacity);
            }
        }

        private void SetFaded(Renderer target, Color tint, float opacity)
        {
            tint.a = _alpha * opacity;
            _block.SetColor(BaseColorId, tint);
            target.SetPropertyBlock(_block);
        }

        // ---------- 메시 만들기 ----------

        private void Build()
        {
            if (_built)
                return;
            _built = true;

            _block = new MaterialPropertyBlock();
            _book = new GameObject("Book").transform;
            _book.SetParent(transform, false);
            _bookBasePosition = Vector3.zero;
            if (_circle != null)
                _circleBaseScale = _circle.transform.localScale;

            _bodyRenderer = CreatePart("Body", BuildBodyMesh());

            _pageMesh = new Mesh { name = "SpellbookPages" };
            _pageMesh.MarkDynamic();
            int pageVerts = (Segments + 1) * 2;
            _pageVertices = new Vector3[_maxPages * pageVerts];
            var colors = new Color[_pageVertices.Length];
            int[] triangles = new int[_maxPages * Segments * 6];
            for (int p = 0; p < _maxPages; p++)
            {
                int vBase = p * pageVerts;
                for (int s = 0; s <= Segments; s++)
                {
                    // 책장 끝으로 갈수록 조금 밝게
                    float shade = _flipBrightness * Mathf.Lerp(0.75f, 1f, s / (float)Segments);
                    colors[vBase + s * 2] = new Color(shade, shade, shade, _flipOpacity);
                    colors[vBase + s * 2 + 1] = new Color(shade, shade, shade, _flipOpacity);
                }

                for (int s = 0; s < Segments; s++)
                {
                    int t = (p * Segments + s) * 6;
                    int a = vBase + s * 2;
                    triangles[t] = a;
                    triangles[t + 1] = a + 1;
                    triangles[t + 2] = a + 2;
                    triangles[t + 3] = a + 2;
                    triangles[t + 4] = a + 1;
                    triangles[t + 5] = a + 3;
                }
            }

            _pageMesh.vertices = _pageVertices;
            _pageMesh.colors = colors;
            _pageMesh.triangles = triangles;
            _pageMesh.bounds = new Bounds(Vector3.zero, Vector3.one * (_pageWidth * 2.5f + _pageHeight));
            _pageRenderer = CreatePart("Pages", _pageMesh);
            // 반투명끼리는 거리순으로 그려져 몸통이 책장을 덮을 수 있다. 문양 → 넘어가는 책장 순으로 항상 몸통보다 나중에(위에) 그린다
            _pageRenderer.sortingOrder = 2;

            if (_pageSigilMaterial != null)
            {
                // 왼쪽 면 위쪽에 눕힌 사각형 하나 (문양 텍스처)
                float size = Mathf.Min(_pageWidth * 0.75f, _pageHeight * SigilHeightRatio * 0.95f);
                var rotation = Quaternion.Euler(0f, 0f, -_openAngle);
                Vector3 center = rotation * new Vector3(-_pageWidth * 0.5f, StackThickness + 0.006f, 0f)
                                 + new Vector3(0f, 0f, _pageHeight * 0.5f - 0.03f - _pageHeight * SigilHeightRatio * 0.5f);
                _sigilMesh = BuildFlatQuad(size);
                _sigilRenderer = CreatePart("Sigil", _sigilMesh);
                _sigilRenderer.sharedMaterial = _pageSigilMaterial;
                _sigilRenderer.transform.SetLocalPositionAndRotation(center, rotation);
                _sigilRenderer.sortingOrder = 1;
            }

            _pageStart = new float[_maxPages];
            for (int i = 0; i < _pageStart.Length; i++)
                _pageStart[i] = float.NegativeInfinity;
        }

        private MeshRenderer CreatePart(string partName, Mesh mesh)
        {
            var part = new GameObject(partName);
            part.transform.SetParent(_book, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer meshRenderer = part.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = _material;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            return meshRenderer;
        }

        /// <summary>
        /// 펼친 표지 두 장 + 양쪽 책장 더미 + 꾸밈(표지 테두리·모서리 장식·책장 글줄·책등 줄·책갈피).
        /// 책등을 따라 Z, 바깥으로 ±X. 꾸밈은 정점 색으로 더 밝게 해서 같은 재질 한 번에 그린다.
        /// </summary>
        private Mesh BuildBodyMesh()
        {
            var builder = new BoxBuilder();
            float halfHeight = _pageHeight * 0.5f;
            Color cover = Shade(_coverBrightness, _opacity);
            Color stack = Shade(_stackBrightness, _opacity);
            Color rim = Shade(_rimBrightness, Mathf.Min(1f, _opacity + 0.3f));
            Color line = Shade(_lineBrightness, Mathf.Min(1f, _opacity + 0.35f));

            for (int i = 0; i < 2; i++)
            {
                bool right = i == 0;
                var rotation = Quaternion.Euler(0f, 0f, right ? _openAngle : -_openAngle);
                Vector3 outward = rotation * (right ? Vector3.right : Vector3.left);
                Vector3 normal = rotation * Vector3.up;
                var page = new PageFrame(builder, rotation, outward, normal);

                // 표지: 책장보다 조금 크고 아래에
                float coverWidth = _pageWidth + CoverMargin;
                float coverHeight = _pageHeight + CoverMargin * 2f;
                page.Box(coverWidth * 0.5f, 0f, -CoverThickness * 0.5f, coverWidth, coverHeight, CoverThickness, cover);
                // 책장 더미
                page.Box(_pageWidth * 0.5f, 0f, StackThickness * 0.5f, _pageWidth - 0.01f, _pageHeight, StackThickness, stack);

                // 표지 테두리: 바깥·위·아래 가장자리에 밝은 띠
                const float rimWidth = 0.012f;
                page.Box(coverWidth - rimWidth * 0.5f, 0f, 0f, rimWidth, coverHeight, rimWidth, rim);
                page.Box(coverWidth * 0.5f, halfHeight + CoverMargin - rimWidth * 0.5f, 0f, coverWidth, rimWidth, rimWidth, rim);
                page.Box(coverWidth * 0.5f, -halfHeight - CoverMargin + rimWidth * 0.5f, 0f, coverWidth, rimWidth, rimWidth, rim);
                // 모서리 장식: 바깥 두 모서리에 작은 마름모
                const float corner = 0.045f;
                foreach (float v in new[] { halfHeight + CoverMargin * 0.5f, -halfHeight - CoverMargin * 0.5f })
                    page.Diamond(coverWidth - corner * 0.35f, v, 0.004f, corner, rim);

                // 책장 글줄: 오른쪽은 제목 + 본문, 왼쪽은 위쪽에 문양(_pageSigilMaterial) 자리를 비우고 본문
                float top = halfHeight - 0.05f;
                float surface = StackThickness + 0.003f;
                int startRow = 0;
                if (right)
                {
                    page.Box(_pageWidth * 0.45f, top, surface, _pageWidth * 0.45f, 0.022f, 0.004f, line);
                    startRow = 1;
                }
                else if (_pageSigilMaterial != null)
                {
                    top -= _pageHeight * SigilHeightRatio;
                }

                for (int row = startRow; ; row++)
                {
                    float v = top - row * 0.038f;
                    if (v < -halfHeight + 0.04f)
                        break;
                    // 줄 길이를 조금씩 다르게 (문단 끝 줄은 짧게)
                    float length = (_pageWidth - 0.08f) * (row % 4 == 3 ? 0.55f : 0.8f + 0.2f * Mathf.Sin(row * 2.3f + (right ? 0f : 1f)));
                    page.Box(0.04f + length * 0.5f, v, surface, length, 0.011f, 0.004f, line);
                }
            }

            // 책등: 가운데 밝은 줄
            builder.AddBox(new Vector3(0f, -0.01f, 0f), Quaternion.identity, new Vector3(0.03f, 0.03f, _pageHeight + 0.04f), cover);
            builder.AddBox(new Vector3(0f, StackThickness, 0f), Quaternion.identity, new Vector3(0.008f, 0.006f, _pageHeight), line);

            // 책갈피: 책등 아래로 늘어진 띠 두 마디 + 갈라진 끝
            var ribbon = new Color(_ribbonColor.r, _ribbonColor.g, _ribbonColor.b, Mathf.Min(1f, _opacity + 0.3f));
            var ribbonTop = new Vector3(0.02f, StackThickness, -halfHeight + 0.02f);
            Vector3 ribbonMid = ribbonTop + new Vector3(0.035f, -0.01f, -0.11f);
            Vector3 ribbonEnd = ribbonMid + new Vector3(0.03f, -0.005f, -0.08f);
            builder.AddSegment(ribbonTop, ribbonMid, 0.03f, 0.004f, ribbon);
            builder.AddSegment(ribbonMid, ribbonEnd, 0.03f, 0.004f, ribbon);
            builder.AddSegment(ribbonEnd, ribbonEnd + new Vector3(-0.012f, 0f, -0.03f), 0.012f, 0.004f, ribbon);
            builder.AddSegment(ribbonEnd, ribbonEnd + new Vector3(0.014f, 0f, -0.03f), 0.012f, 0.004f, ribbon);
            return builder.ToMesh("SpellbookBody");
        }

        /// <summary>XZ 평면에 누운(위 +Y를 보는) 사각형. 문양 텍스처용 UV.</summary>
        private static Mesh BuildFlatQuad(float size)
        {
            float h = size * 0.5f;
            var mesh = new Mesh { name = "SpellbookSigil" };
            mesh.SetVertices(new List<Vector3> { new Vector3(-h, 0f, -h), new Vector3(h, 0f, -h), new Vector3(-h, 0f, h), new Vector3(h, 0f, h) });
            mesh.SetUVs(0, new List<Vector2> { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) });
            mesh.SetColors(new List<Color> { Color.white, Color.white, Color.white, Color.white });
            mesh.SetTriangles(new List<int> { 0, 2, 1, 1, 2, 3 }, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Color Shade(float brightness, float alpha)
        {
            return new Color(brightness, brightness, brightness, alpha);
        }

        /// <summary>펼친 한쪽 면 기준 좌표: u = 책등에서 바깥쪽, v = 책등 방향(Z), n = 면에서 위쪽.</summary>
        private readonly struct PageFrame
        {
            private readonly BoxBuilder _builder;
            private readonly Quaternion _rotation;
            private readonly Vector3 _outward;
            private readonly Vector3 _normal;

            public PageFrame(BoxBuilder builder, Quaternion rotation, Vector3 outward, Vector3 normal)
            {
                _builder = builder;
                _rotation = rotation;
                _outward = outward;
                _normal = normal;
            }

            public Vector3 Point(float u, float v, float n)
            {
                return _outward * u + Vector3.forward * v + _normal * n;
            }

            public void Box(float u, float v, float n, float sizeU, float sizeV, float thickness, Color color)
            {
                _builder.AddBox(Point(u, v, n), _rotation, new Vector3(sizeU, thickness, sizeV), color);
            }

            public void Diamond(float u, float v, float n, float size, Color color)
            {
                _builder.AddBox(Point(u, v, n), _rotation * Quaternion.Euler(0f, 45f, 0f), new Vector3(size, 0.006f, size), color);
            }
        }

        /// <summary>넘어가는 책장들: 책등에서 바깥 끝까지 Segments 마디. 넘어가는 중간에 끝이 뒤처져 휜다.</summary>
        private void UpdatePages()
        {
            const float lift = 0.04f; // 책장 더미 위에서 넘어간다
            float halfHeight = _pageHeight * 0.5f;
            float segmentLength = _pageWidth / Segments;
            int pageVerts = (Segments + 1) * 2;

            for (int p = 0; p < _maxPages; p++)
            {
                int vBase = p * pageVerts;
                float t = (_clock - _pageStart[p]) / _flipSeconds;
                if (t < 0f || t >= 1f)
                {
                    for (int v = 0; v < pageVerts; v++)
                        _pageVertices[vBase + v] = Vector3.zero;
                    continue;
                }

                float eased = t * t * (3f - 2f * t);
                float baseAngle = Mathf.Lerp(_openAngle, 180f - _openAngle, eased);
                float curl = Mathf.Sin(t * Mathf.PI) * _curlDegrees;

                var point = new Vector3(0f, lift, 0f);
                for (int s = 0; s <= Segments; s++)
                {
                    _pageVertices[vBase + s * 2] = new Vector3(point.x, point.y, -halfHeight);
                    _pageVertices[vBase + s * 2 + 1] = new Vector3(point.x, point.y, halfHeight);
                    if (s == Segments)
                        break;

                    // 바깥 마디일수록 덜 돌아가 있어(뒤처져) 책장이 휘어 보인다
                    float along = (s + 0.5f) / Segments;
                    float angle = (baseAngle - curl * along * along) * Mathf.Deg2Rad;
                    point += new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * segmentLength;
                }
            }

            _pageMesh.vertices = _pageVertices;
        }

        private sealed class BoxBuilder
        {
            private readonly List<Vector3> _vertices = new List<Vector3>();
            private readonly List<Color> _colors = new List<Color>();
            private readonly List<int> _triangles = new List<int>();

            public void AddBox(Vector3 center, Quaternion rotation, Vector3 size, Color color)
            {
                Vector3 h = size * 0.5f;
                int start = _vertices.Count;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z);
                    _vertices.Add(center + rotation * corner);
                    _colors.Add(color);
                }

                int[] faces = { 0, 1, 3, 2, 4, 6, 7, 5, 0, 4, 5, 1, 2, 3, 7, 6, 0, 2, 6, 4, 1, 5, 7, 3 };
                for (int f = 0; f < faces.Length; f += 4)
                {
                    _triangles.Add(start + faces[f]);
                    _triangles.Add(start + faces[f + 1]);
                    _triangles.Add(start + faces[f + 2]);
                    _triangles.Add(start + faces[f]);
                    _triangles.Add(start + faces[f + 2]);
                    _triangles.Add(start + faces[f + 3]);
                }
            }

            /// <summary>a에서 b까지 이어지는 납작한 띠 (폭은 수평, 두께는 위아래).</summary>
            public void AddSegment(Vector3 a, Vector3 b, float width, float thickness, Color color)
            {
                Vector3 offset = b - a;
                if (offset.sqrMagnitude < 0.000001f)
                    return;

                AddBox((a + b) * 0.5f, Quaternion.LookRotation(offset, Vector3.up), new Vector3(width, thickness, offset.magnitude), color);
            }

            public Mesh ToMesh(string meshName)
            {
                var mesh = new Mesh { name = meshName };
                mesh.SetVertices(_vertices);
                mesh.SetColors(_colors);
                mesh.SetTriangles(_triangles, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
