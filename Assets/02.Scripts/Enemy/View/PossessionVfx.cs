using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 마법사 버프를 받은 적에게 보이는 빙의 연출 (Docs/PossessionVFX.md, 재욱님 GhostFade·SoftPuff 재질).
    /// 혼령이 도착하면(Play) 반투명 유령이 등 뒤 위에서 내려앉으며 나타나고 눈에 청록 불이 붙는다.
    /// 유령은 버프가 이어지는 동안 적을 따라다니며 적의 동작을 따라 하고(짧은 간격으로 지금 자세를 다시 본뜸),
    /// 버프가 끝나면(End) 아래부터 흐려지며 안개로 흩어지고 눈 불도 꺼진다.
    /// 적마다 하나를 처음 받을 때 만들어 다시 쓴다(EnemyHaste). 유령·안개는 적의 자식이 아니라 따로 두고 매 프레임 따라간다:
    /// 적의 자식이면 피격 번쩍임(HitFlash)이 유령까지 불투명 흰색으로 칠하고, 사망 디졸브가 유령도 태우기 때문.
    /// 눈 불만 머리 뼈 자식으로 붙이고 Local 공간으로 시뮬레이션한다(움직여도 꼬리처럼 끌리지 않게).
    /// 시간·거리는 모두 연출 값이다 (버프 수치는 EnemyData).
    /// </summary>
    public sealed class PossessionVfx : MonoBehaviour
    {
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int FadeLowId = Shader.PropertyToID("_FadeLow");
        private static readonly int FadeHighId = Shader.PropertyToID("_FadeHigh");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private enum GhostPhase { Hidden, Showing, Fading }

        // 눈 메시가 없거나 한쪽 눈만 있을 때 쓰는 두 눈 반간격(m, 모델 기준). KayKit 해골은 0.185
        private const float DefaultEyeHalfSpacing = 0.185f;

        [Header("유령 몸")]
        [Tooltip("M_Enemy_PossessGhost: 재욱님 M_VFX_Possess_Ghost(GhostFade) 복제본, 렌더 큐 3100. " +
                 "유령은 깊이를 쓰는 반투명이라 먼저 그리면 위에서 보는 카메라에서 안광을 가린다 → 빛 입자(3000)보다 나중에 그린다")]
        [SerializeField] private Material _ghostMaterial;
        [Tooltip("적 기준 유령 위치 (뒤 m, 위 m). 데모 0.5 / 0.55")]
        [SerializeField] private Vector2 _ghostOffset = new Vector2(0.5f, 0.55f);
        [SerializeField, Min(0.1f)] private float _ghostScale = 1.12f;
        [Tooltip("앞으로 기울기(도)")]
        [SerializeField] private float _ghostTilt = 12f;
        [Tooltip("위아래로 흔들리는 폭(m)·속도(초당 횟수)")]
        [SerializeField] private Vector2 _ghostBob = new Vector2(0.05f, 0.8f);
        [SerializeField, Min(0f)] private float _ghostAlpha = 0.9f;
        [Tooltip("_FadeLow / _FadeHigh 기본값 (발밑 기준 m). 큰 모델은 Bind에서 비율로 올린다")]
        [SerializeField] private Vector2 _ghostFade = new Vector2(0.15f, 0.95f);
        [Tooltip("유령 자세를 다시 본뜨는 간격(초). 작을수록 동작이 부드럽고 비용이 크다")]
        [SerializeField, Min(0.01f)] private float _rebakeInterval = 0.05f;

        [Header("나타남 / 흩어짐 (초)")]
        [Tooltip("이만큼 위에서 내려앉는다(m)")]
        [SerializeField, Min(0f)] private float _descendHeight = 0.6f;
        [SerializeField, Min(0.01f)] private float _descendSeconds = 0.45f;
        [SerializeField, Min(0.01f)] private float _appearSeconds = 0.4f;
        [SerializeField, Min(0.01f)] private float _fadeSeconds = 1.3f;
        [Tooltip("흩어질 때 흐려지는 경계를 이만큼 올린다(m)")]
        [SerializeField, Min(0f)] private float _fadeRise = 1.6f;

        [Header("입자")]
        [Tooltip("유령 발밑에 감도는 안개 (반복, 유령 자식)")]
        [SerializeField] private ParticleSystem _ghostFog;
        [Tooltip("유령이 흩어질 때 한 번 터지는 안개·빛 (유령 자식)")]
        [SerializeField] private ParticleSystem _disperse;
        [Tooltip("눈 불꽃 (반복, Local 공간). 자식으로 왼쪽·오른쪽 눈마다 빛·심·불꽃 줄기를 둔다. Bind 때 머리 뼈 자식으로 옮긴다")]
        [SerializeField] private ParticleSystem _eyeFire;
        [Tooltip("눈 불이 붙기까지 기다리는 시간(초)")]
        [SerializeField, Min(0f)] private float _eyeIgniteDelay = 0.15f;
        [Tooltip("불이 확 붙는 순간 크기 배율과 시간(초)")]
        [SerializeField] private Vector2 _eyePop = new Vector2(2.5f, 0.3f);
        [Tooltip("불꽃이 두개골에 파묻히지 않게 눈 위치에서 앞으로 빼는 거리(m)")]
        [SerializeField, Min(0f)] private float _eyeForward = 0.12f;
        [Tooltip("빙의된 동안 원래 눈 메시에 입힐 색 (문서: 원래 눈도 밝은 색으로 바꾸면 더 잘 보인다). " +
                 "재질은 바꾸지 않고 프로퍼티 블록으로만 칠한다 (피격 번쩍임이 재질 배열을 바꿔 끼우므로)")]
        [SerializeField] private Color _eyeTint = new Color(0.25f, 0.9f, 1f, 1f);

        private readonly List<SkinnedMeshRenderer> _sources = new List<SkinnedMeshRenderer>();
        private readonly List<MeshRenderer> _pieces = new List<MeshRenderer>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private MaterialPropertyBlock _block;
        private MaterialPropertyBlock _eyeBlock;
        private Renderer _eyes;
        private Transform _owner;
        private Transform _ghostRoot;
        private float _heightScale = 1f;
        private float _eyeBaseScale = 1f;
        private float _eyeHalfWorld;
        // 눈 불의 Left·Right 자식. Bind에서 한 번 찾아 둔다 (매 프레임 자식 순회·이름 비교는 할당이 생긴다)
        private Transform _eyeLeft;
        private Transform _eyeRight;
        private GhostPhase _phase;
        private float _elapsed;
        private float _fadeElapsed;
        private float _nextBake;
        private bool _eyesOn;
        private float _eyeIgniteAt;

        public bool IsShowing => _phase == GhostPhase.Showing;

        /// <summary>
        /// 처음 한 번: 따라갈 적과 모델을 정한다. 유령으로 본뜰 몸 메시(눈 제외)와 머리 뼈·눈 위치를 찾는다.
        /// </summary>
        public void Bind(Transform owner, Transform modelRoot)
        {
            _owner = owner;
            _block = new MaterialPropertyBlock();
            _eyeBlock = new MaterialPropertyBlock();
            _ghostRoot = new GameObject("Ghost").transform;
            _ghostRoot.SetParent(transform, false);
            if (_ghostFog != null)
                _ghostFog.transform.SetParent(_ghostRoot, false);
            if (_disperse != null)
                _disperse.transform.SetParent(_ghostRoot, false);
            if (_eyeFire != null)
            {
                _eyeLeft = _eyeFire.transform.Find("Left");
                _eyeRight = _eyeFire.transform.Find("Right");
            }

            Transform head = null;
            foreach (Transform bone in modelRoot.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name == "head")
                    head = bone;
            }

            foreach (SkinnedMeshRenderer source in modelRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (source.sharedMesh == null)
                    continue;
                if (source.name.Contains("Eyes"))
                {
                    _eyes = source;
                    continue;
                }

                _sources.Add(source);
                var mesh = new Mesh { name = source.name + "_Ghost" };
                _meshes.Add(mesh);
                var piece = new GameObject(source.name + "_Ghost");
                piece.transform.SetParent(_ghostRoot, false);
                piece.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = piece.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _ghostMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                _pieces.Add(renderer);
            }

            // 큰 모델(Brute 1.3배)은 유령 위치·흐려지는 높이도 그만큼 올린다
            _heightScale = Mathf.Max(0.1f, modelRoot.lossyScale.y);

            if (_eyeFire != null && head != null)
            {
                // 스킨 메시 bounds는 뼈 자세를 따라가지 않는 근사치라 눈이 두개골 속으로 잡힌다 (11/18 발견: 0.09m 뒤에 박혀 가려짐).
                // 눈 메시를 지금 자세로 본떠 실제 가운데를 쓴다
                Vector3 eyePosition = MeasureEyeCenter(head, owner);
                eyePosition += owner.forward * _eyeForward;
                _eyeFire.transform.SetParent(head, true);
                // 눈 불 프리팹은 왼쪽·오른쪽 눈을 로컬 x로 벌려 둔다 → 지금 얼굴 방향에 맞춰 붙이면 머리를 따라 함께 돈다
                _eyeFire.transform.SetPositionAndRotation(eyePosition, owner.rotation);
                // 머리 뼈 크기(Brute 1.3배)가 이미 곱해지므로 월드 크기가 _heightScale이 되도록 나눈다
                _eyeBaseScale = _heightScale / Mathf.Max(0.01f, Mathf.Abs(head.lossyScale.x));   // 왼손잡이(모델 x 반전, 11/26)면 음수라 Abs
                _eyeFire.transform.localScale = Vector3.one * _eyeBaseScale;
                PlaceEyes();
            }

            HideImmediate();
        }

        /// <summary>혼령이 도착했을 때: 유령이 내려앉고 눈에 불이 붙는다. 이미 보이는 중이면 그대로 둔다(버프 갱신).</summary>
        public void Play()
        {
            if (_owner == null)
                return;

            if (_phase != GhostPhase.Showing)
            {
                _phase = GhostPhase.Showing;
                _elapsed = 0f;
                BakeGhost();
                // 혼령이 0.1초 간격으로 도착해 다시 본뜨는 프레임이 겹친다 (간격 0.05초의 배수).
                // 유령마다 시작을 간격 안에서 흩어 한 프레임에 몰리지 않게 한다
                _nextBake = Time.time + Random.Range(0f, _rebakeInterval);
                ApplyFade(0f, 0f);
                SetPiecesEnabled(true);
                if (_disperse != null)
                    _disperse.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (_ghostFog != null)
                    _ghostFog.Play(true);
            }

            if (!_eyesOn)
            {
                _eyesOn = true;
                _eyeIgniteAt = Time.time + _eyeIgniteDelay;
            }
        }

        /// <summary>버프가 끝났을 때: 유령이 안개로 흩어지고 눈 불이 서서히 꺼진다.</summary>
        public void End()
        {
            _eyesOn = false;
            SetEyeTint(false);
            if (_eyeFire != null)
                _eyeFire.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            if (_phase != GhostPhase.Showing)
                return;

            _phase = GhostPhase.Fading;
            _fadeElapsed = 0f;
            if (_disperse != null)
                _disperse.Play(true);
            if (_ghostFog != null)
                _ghostFog.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        /// <summary>죽음·풀 반환·스폰 때: 모든 것을 바로 끈다. 렌더러도 직접 끈다 (디졸브가 렌더러를 다시 켜 두는 경우 대비).</summary>
        public void HideImmediate()
        {
            _phase = GhostPhase.Hidden;
            _eyesOn = false;
            SetEyeTint(false);
            SetPiecesEnabled(false);
            if (_ghostFog != null)
                _ghostFog.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (_disperse != null)
                _disperse.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (_eyeFire != null)
            {
                _eyeFire.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                _eyeFire.transform.localScale = Vector3.one * _eyeBaseScale;
                SetEyePop(1f);
            }
        }

        private void LateUpdate()
        {
            // 적이 파괴되면(씬 종료 등) 따라 사라진다. 눈 불은 머리 뼈 자식이라 적과 함께 지워진다
            if (_owner == null)
            {
                Destroy(gameObject);
                return;
            }

            TickEyes();
            if (_phase == GhostPhase.Hidden)
                return;

            float deltaTime = Time.deltaTime;
            _elapsed += deltaTime;
            FollowOwner();

            // 적의 동작을 따라 하도록 짧은 간격으로 지금 자세를 다시 본뜬다 (한 번에 약 0.7ms, 11/21 에디터 측정).
            // 화면에 안 보이면 건너뛴다. 다시 보이면 다음 간격 안에 따라잡는다
            if (Time.time >= _nextBake)
            {
                // 지금 시각 + 간격으로 다시 잡으면 프레임이 한 번 끊길 때 유령들이 같은 프레임으로 다시 모인다.
                // 밀린 만큼 간격 단위로 건너뛰어 유령마다 처음 흩어 둔 시점을 유지한다
                _nextBake += _rebakeInterval * (Mathf.Floor((Time.time - _nextBake) / _rebakeInterval) + 1f);
                if (IsAnyPieceVisible())
                    BakeGhost();
            }

            float alpha = _ghostAlpha * Mathf.Clamp01(_elapsed / _appearSeconds);
            float rise = 0f;
            if (_phase == GhostPhase.Fading)
            {
                _fadeElapsed += deltaTime;
                float t = Mathf.Clamp01(_fadeElapsed / _fadeSeconds);
                alpha *= 1f - t;
                rise = t * _fadeRise;
                if (t >= 1f)
                {
                    _phase = GhostPhase.Hidden;
                    SetPiecesEnabled(false);
                    return;
                }
            }

            ApplyFade(alpha, rise);
        }

        // 등 뒤 위에 떠서 따라간다. 나타날 때는 위에서 내려앉고, 그 뒤로 천천히 위아래로 흔들린다
        private void FollowOwner()
        {
            float descend = 1f - Smooth(_elapsed / _descendSeconds);
            float bob = Mathf.Sin(_elapsed * _ghostBob.y * Mathf.PI * 2f) * _ghostBob.x;
            Vector3 up = Vector3.up * ((_ghostOffset.y + descend * _descendHeight + bob) * _heightScale);
            _ghostRoot.SetPositionAndRotation(_owner.position - _owner.forward * (_ghostOffset.x * _heightScale) + up,
                                              _owner.rotation * Quaternion.Euler(_ghostTilt, 0f, 0f));
            _ghostRoot.localScale = Vector3.one * _ghostScale;
        }

        // 눈 메시를 지금 자세로 본떠 두 눈 가운데(월드)와 폭을 잰다. 눈 메시가 없으면 머리 뼈 앞쪽으로 어림한다
        private Vector3 MeasureEyeCenter(Transform head, Transform owner)
        {
            if (!(_eyes is SkinnedMeshRenderer eyeMesh) || eyeMesh.sharedMesh == null)
                return head.position + owner.forward * 0.25f * _heightScale;

            // 스케일 없이 본떠서 TransformPoint로 스케일까지 한 번만 곱한다
            var baked = new Mesh();
            eyeMesh.BakeMesh(baked, false);
            Bounds local = baked.bounds;
            // 두 눈 간격 = 왼쪽·오른쪽 정점들의 평균 x 차이의 절반 (메시 폭에 비율을 곱하면 눈보다 좁게 잡힌다: 0.126 vs 실제 0.185)
            float leftSum = 0f, rightSum = 0f;
            int leftCount = 0, rightCount = 0;
            foreach (Vector3 vertex in baked.vertices)
            {
                if (vertex.x < local.center.x)
                {
                    leftSum += vertex.x;
                    leftCount++;
                }
                else
                {
                    rightSum += vertex.x;
                    rightCount++;
                }
            }

            Destroy(baked);
            float half = leftCount > 0 && rightCount > 0
                ? (rightSum / rightCount - leftSum / leftCount) * 0.5f
                : DefaultEyeHalfSpacing;
            _eyeHalfWorld = half * Mathf.Abs(eyeMesh.transform.lossyScale.x);
            return eyeMesh.transform.TransformPoint(local.center);
        }

        // 눈 불의 Left·Right 자식을 실제 두 눈 간격(MeasureEyeCenter가 잰 값)으로 벌린다
        private void PlaceEyes()
        {
            float halfWorld = _eyeHalfWorld > 0f ? _eyeHalfWorld : DefaultEyeHalfSpacing * _heightScale;

            float halfLocal = halfWorld / Mathf.Max(0.01f, _heightScale);
            if (_eyeLeft != null)
                _eyeLeft.localPosition = new Vector3(-halfLocal, 0f, 0f);
            if (_eyeRight != null)
                _eyeRight.localPosition = new Vector3(halfLocal, 0f, 0f);
        }

        // 눈 불: 붙는 순간 0.3초 동안 크게 피었다가 원래 크기로
        private void TickEyes()
        {
            if (_eyeFire == null || !_eyesOn)
                return;

            if (!_eyeFire.isPlaying && Time.time >= _eyeIgniteAt)
            {
                _eyeFire.Play(true);
                SetEyeTint(true);
            }

            if (!_eyeFire.isPlaying)
                return;

            // 피어나는 크기는 눈마다(Left·Right) 따로 키운다. 전체를 키우면 두 눈 간격까지 벌어져 불꽃이 머리 양옆으로 간다
            float since = Time.time - _eyeIgniteAt;
            float pop = since < _eyePop.y ? Mathf.Lerp(_eyePop.x, 1f, Smooth(since / _eyePop.y)) : 1f;
            SetEyePop(pop);
        }

        private void SetEyePop(float pop)
        {
            Vector3 scale = Vector3.one * pop;
            if (_eyeLeft != null)
                _eyeLeft.localScale = scale;
            if (_eyeRight != null)
                _eyeRight.localScale = scale;
        }

        // 적의 지금 자세를 유령 메시에 본뜬다. 조각은 적 루트 기준 상대 위치에 둔다
        private void BakeGhost()
        {
            var inverse = Quaternion.Inverse(_owner.rotation);
            for (int i = 0; i < _sources.Count; i++)
            {
                SkinnedMeshRenderer source = _sources[i];
                if (source == null)
                    continue;

                source.BakeMesh(_meshes[i], true);
                Transform piece = _pieces[i].transform;
                piece.localPosition = inverse * (source.transform.position - _owner.position);
                piece.localRotation = inverse * source.transform.rotation;
            }
        }

        private void ApplyFade(float alpha, float rise)
        {
            _block.SetFloat(AlphaId, alpha);
            _block.SetFloat(FadeLowId, (_ghostFade.x + rise) * _heightScale * _ghostScale);
            _block.SetFloat(FadeHighId, (_ghostFade.y + rise) * _heightScale * _ghostScale);
            foreach (MeshRenderer piece in _pieces)
            {
                piece.SetPropertyBlock(_block);
            }
        }

        // 눈 메시를 칠하거나 원래대로 (빈 블록 = 재질 값 그대로)
        private void SetEyeTint(bool on)
        {
            if (_eyes == null || _eyeBlock == null)
                return;

            _eyeBlock.Clear();
            if (on)
                _eyeBlock.SetColor(BaseColorId, _eyeTint);
            _eyes.SetPropertyBlock(_eyeBlock);
        }

        // 유령 조각이 어느 카메라에든 보이는지 (에디터에서는 씬 뷰도 포함)
        private bool IsAnyPieceVisible()
        {
            foreach (MeshRenderer piece in _pieces)
            {
                if (piece != null && piece.isVisible)
                    return true;
            }

            return false;
        }

        private void SetPiecesEnabled(bool enabled)
        {
            foreach (MeshRenderer piece in _pieces)
            {
                if (piece != null)
                    piece.enabled = enabled;
            }
        }

        private void OnDestroy()
        {
            foreach (Mesh mesh in _meshes)
            {
                Destroy(mesh);
            }

            // 머리 뼈로 옮긴 눈 불은 적이 남아 있으면 따로 지운다
            if (_eyeFire != null)
                Destroy(_eyeFire.gameObject);
        }

        private static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }
    }
}
