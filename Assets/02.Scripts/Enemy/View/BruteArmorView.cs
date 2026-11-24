using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Brute 갑옷 단계 변화의 보이는 부분 (11/23). 2단계에 망토를 몸에서 떼어 날리고 (투구는 끝까지 둔다, 11/24 사용자 결정),
    /// 마지막 단계에서 몸집을 키우고, 눈에 붉은 불을 붙이고, 몸·무기·팔에서 불씨가 피어오르게 한다. 떼어 낸 부품은 조각으로 날아가 바닥에서 튕긴 뒤 가라앉아 사라진다 (BoneScatter와 같은 방식, 물리 없음).
    /// 원래 렌더러는 꺼 두므로 이후 사망 흩어짐(BoneScatter)에도 나오지 않는다. 풀 재사용 때 ResetForReuse로 되돌린다.
    /// 여기 값은 모두 연출 파라미터다 (게임플레이 수치는 BruteBehaviour).
    /// </summary>
    public sealed class BruteArmorView : MonoBehaviour
    {
        [Tooltip("모델 루트. 비우면 자식의 EnemyAnimator가 붙은 오브젝트")]
        [SerializeField] private Transform _modelRoot;
        [Tooltip("2단계(망토 찢김)에 떼어 낼 렌더러 이름")]
        [SerializeField] private string[] _stage2PartNames = { "Skeleton_Warrior_Cloak" };
        [Tooltip("3단계(격노)에 더 떼어 낼 렌더러 이름. 비우면 부품은 안 떼고 눈·몸집·불씨로만 보여 준다")]
        [SerializeField] private string[] _stage3PartNames = { };
        [Tooltip("3단계에 붉게 바꿀 눈 렌더러 이름")]
        [SerializeField] private string _eyesName = "Skeleton_Warrior_Eyes";
        [SerializeField] private Color _enragedEyeColor = new Color(1f, 0.12f, 0.08f, 1f);
        [Tooltip("단계가 바뀌는 순간 첫 부품 자리(떼어 낼 부품이 없으면 3단계 연출 본 자리)에 만들 연출 (섬광·뼈 먼지·뼈 조각, 스스로 지워짐). 비우면 연출 없음")]
        [SerializeField] private GameObject _breakVfx;

        [Header("단계별로 남는 모습")]
        [Tooltip("3단계에서 모델이 커지는 배율 (모델 자식 크기에 곱한다. 1.3 × 1.115 ≈ 1.45)")]
        [SerializeField, Min(1f)] private float _stage3ScaleMultiplier = 1.115f;
        [Tooltip("커지는 데 걸리는 시간(초)")]
        [SerializeField, Min(0.01f)] private float _growSeconds = 0.6f;
        [Tooltip("2단계 동안 켜 둘 반복 연출 (망토가 찢겨 나간 몸에서 뼈 가루가 흘러내림)")]
        [SerializeField] private ParticleSystem _stage2AuraPrefab;
        [SerializeField] private string _stage2AuraBone = "chest";
        [Tooltip("3단계 동안 켜 둘 몸 연출 (가슴의 붉은 기운 + 불씨). 켜지면 2단계 연출은 끈다")]
        [SerializeField] private ParticleSystem _stage3AuraPrefab;
        [SerializeField] private string _stage3AuraBone = "chest";
        [Tooltip("3단계 동안 무기·팔마다 붙일 불씨 (World 공간이라 휘두르면 궤적이 남는다)")]
        [SerializeField] private ParticleSystem _stage3EmberPrefab;
        [SerializeField] private string[] _stage3EmberBones = { "handslot.r", "hand.l", "upperarm.l", "upperarm.r" };

        [Header("3단계 눈 불 (마법사 빙의 눈 불과 같은 방식)")]
        [Tooltip("눈 불 (반복, Local 공간). 자식으로 Left·Right 눈마다 빛·심·불꽃 줄기를 둔다. 머리 뼈 자식으로 붙인다")]
        [SerializeField] private ParticleSystem _eyeFirePrefab;
        [SerializeField] private string _eyeFireBone = "head";
        [Tooltip("불꽃이 두개골에 파묻히지 않게 눈 위치에서 앞으로 빼는 거리(m, 모델 크기 1 기준)")]
        [SerializeField, Min(0f)] private float _eyeForward = 0.1f;
        [Tooltip("붙는 순간 크게 피었다가 줄어드는 크기 배율(x)과 시간(y, 초)")]
        [SerializeField] private Vector2 _eyePop = new Vector2(2.5f, 0.3f);
        [Tooltip("왼쪽·오른쪽 눈 가운데 (머리 뼈 로컬). 눈은 머리 뼈에만 붙어 자세와 상관없이 같다. 컴포넌트 메뉴 'Measure Eyes'로 잰다")]
        [SerializeField] private Vector3 _eyeLeftInHead;
        [SerializeField] private Vector3 _eyeRightInHead;

        [Header("날아가는 조각")]
        [SerializeField, Min(0f)] private float _pushSpeed = 2.5f;
        [SerializeField, Min(0f)] private float _upSpeed = 5f;
        [SerializeField, Min(0f)] private float _randomSpeed = 1f;
        [SerializeField, Min(0f)] private float _spinSpeed = 540f;
        [SerializeField, Min(0f)] private float _gravity = 22f;
        [SerializeField, Range(0f, 1f)] private float _bounce = 0.3f;
        [Tooltip("바닥에 놓여 있다가 가라앉기 시작하기까지(초)")]
        [SerializeField, Min(0f)] private float _lingerSeconds = 2f;
        [SerializeField, Min(0.01f)] private float _sinkSeconds = 0.5f;
        [SerializeField, Min(0f)] private float _sinkDepth = 0.6f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        // 눈 메시가 없거나 한쪽 눈만 있을 때 쓰는 두 눈 반간격(m, 모델 크기 1 기준). KayKit 해골은 0.185
        private const float DefaultEyeHalfSpacing = 0.185f;

        private sealed class Piece
        {
            public Renderer Source;
            public Transform Root;
            public MeshFilter Filter;
            public Mesh BakedMesh;          // 스킨 메시일 때만. 한 번 만들고 매번 덮어쓴다
            public Vector3 Velocity;
            public Vector3 SpinAxis;
            public float Elapsed;
            public bool Flying;
            public bool Active;
        }

        private readonly Dictionary<Renderer, Piece> _pieces = new Dictionary<Renderer, Piece>();
        private readonly List<Piece> _activePieces = new List<Piece>();
        private Renderer _eyes;
        private MaterialPropertyBlock _eyeBlock;
        private float _groundY;
        private Vector3 _baseModelScale;
        private float _growFrom = 1f;
        private float _growTo = 1f;
        private float _growElapsed;
        // 반복 연출은 Brute 자식으로 두지 않는다 (사망 디졸브가 자식 렌더러 재질을 바꾸므로). LateUpdate에서 본을 따라간다
        private ParticleSystem _stage2Aura;
        private ParticleSystem _stage3Aura;
        private Transform _stage2Bone;
        private Transform _stage3Bone;
        private readonly List<ParticleSystem> _stage3Embers = new List<ParticleSystem>();
        private readonly List<Transform> _stage3EmberTargets = new List<Transform>();
        // 눈 불은 머리를 따라 돌아야 하므로 머리 뼈 자식으로 둔다 (사망 디졸브는 파티클 렌더러를 건드리지 않는다)
        private ParticleSystem _eyeFire;
        private Transform _eyeLeft;
        private Transform _eyeRight;
        private Transform _eyeBone;
        private float _eyeIgniteTime = -1f;

        private void Awake()
        {
            if (_modelRoot == null)
            {
                EnemyAnimator anim = GetComponentInChildren<EnemyAnimator>(true);
                _modelRoot = anim != null ? anim.transform : transform;
            }

            _eyes = FindRenderer(_eyesName);
            _baseModelScale = _modelRoot.localScale;
            _growElapsed = _growSeconds;
            _stage2Bone = FindBone(_stage2AuraBone);
            _stage3Bone = FindBone(_stage3AuraBone);
            _eyeBone = FindBone(_eyeFireBone);
        }

        /// <summary>죽는 순간 부른다. 반복 연출을 멈춘다 (남은 입자는 사라질 때까지 보인다).</summary>
        public void StopAuras()
        {
            StopAura(_stage2Aura, false);
            StopAura(_stage3Aura, false);
            foreach (ParticleSystem ember in _stage3Embers)
                StopAura(ember, false);
            StopEyeFire();
        }

        /// <summary>
        /// stage(2 또는 3)까지의 부품 중 아직 붙은 것을 떼어 pushDirection(수평) 쪽으로 날린다 (1→3단계로 건너뛰면 2단계 부품도 함께).
        /// 3단계면 눈을 붉게 바꾸고 몸집을 키운다.
        /// </summary>
        public void Shed(int stage, Vector3 pushDirection)
        {
            _groundY = transform.position.y;
            pushDirection.y = 0f;
            if (pushDirection.sqrMagnitude < 0.0001f)
                pushDirection = -transform.forward;
            pushDirection.Normalize();

            bool playedVfx = ShedParts(_stage2PartNames, pushDirection, false);
            if (stage >= 3)
                playedVfx = ShedParts(_stage3PartNames, pushDirection, playedVfx);

            // 떼어 낼 부품이 없었어도 단계가 바뀐 순간은 보여 준다
            if (!playedVfx && _breakVfx != null)
            {
                Transform bone = _stage3Bone != null ? _stage3Bone : _modelRoot;
                Instantiate(_breakVfx, bone.position, Quaternion.identity);
            }

            if (stage >= 3)
            {
                SetEyeColor(true);
                StartGrow(_stage3ScaleMultiplier);
                StopAura(_stage2Aura, false);
                PlayAura(ref _stage3Aura, _stage3AuraPrefab);
                PlayEmbers();
                IgniteEyes();
            }
            else
            {
                PlayAura(ref _stage2Aura, _stage2AuraPrefab);
            }
        }

        // 이름 목록의 부품 중 아직 붙은 것을 날린다. 깨짐 연출은 첫 부품 자리에서 한 번만 (끄기 전에 위치를 읽는다)
        private bool ShedParts(string[] names, Vector3 pushDirection, bool playedVfx)
        {
            foreach (string partName in names)
            {
                Renderer source = FindRenderer(partName);
                if (source == null || !source.enabled)
                    continue;

                if (!playedVfx && _breakVfx != null)
                {
                    Instantiate(_breakVfx, source.bounds.center, Quaternion.identity);
                    playedVfx = true;
                }

                Launch(source, pushDirection);
            }

            return playedVfx;
        }

        /// <summary>풀 재사용 전에 부른다. 떼어 낸 부품을 되돌리고 조각·눈 색을 지운다.</summary>
        public void ResetForReuse()
        {
            foreach (Piece piece in _pieces.Values)
            {
                if (piece.Root != null)
                    piece.Root.gameObject.SetActive(false);
                piece.Active = false;
                if (piece.Source != null)
                    piece.Source.enabled = true;
            }

            _activePieces.Clear();
            SetEyeColor(false);
            _modelRoot.localScale = _baseModelScale;
            _growFrom = _growTo = 1f;
            _growElapsed = _growSeconds;
            StopAura(_stage2Aura, true);
            StopAura(_stage3Aura, true);
            foreach (ParticleSystem ember in _stage3Embers)
                StopAura(ember, true);
            StopEyeFire();
            if (_eyeFire != null)
                _eyeFire.Clear(true);
        }

        private void LateUpdate()
        {
            // 애니메이션이 본을 옮긴 뒤 따라간다. 회전은 따라가지 않는다 (위로 피어오르는 방향이 뼈 축에 따라 돌지 않게)
            FollowBone(_stage2Aura, _stage2Bone);
            FollowBone(_stage3Aura, _stage3Bone);
            for (int i = 0; i < _stage3Embers.Count; i++)
                FollowBone(_stage3Embers[i], _stage3EmberTargets[i]);
            TickEyePop();
        }

        // 무기·팔마다 불씨를 붙인다. 처음 한 번 만들고 재사용한다
        private void PlayEmbers()
        {
            if (_stage3EmberPrefab == null)
                return;

            if (_stage3Embers.Count == 0)
            {
                foreach (string boneName in _stage3EmberBones)
                {
                    Transform bone = FindBone(boneName);
                    if (bone == null)
                        continue;

                    ParticleSystem ember = Instantiate(_stage3EmberPrefab);
                    ember.name = $"{_stage3EmberPrefab.name}_{name}_{boneName}";
                    _stage3Embers.Add(ember);
                    _stage3EmberTargets.Add(bone);
                }
            }

            for (int i = 0; i < _stage3Embers.Count; i++)
            {
                ParticleSystem ember = _stage3Embers[i];
                // 켜기 전에 자리로 옮긴다 (예전 자리에서 날아오는 궤적이 생기지 않게)
                ember.transform.position = _stage3EmberTargets[i].position;
                ember.gameObject.SetActive(true);
                ember.Play(true);
            }
        }

        // 눈에 붉은 불을 붙인다. 처음 한 번 머리 뼈 자식으로 만들어 두 눈 자리에 맞춘다
        private void IgniteEyes()
        {
            if (_eyeFirePrefab == null || _eyeBone == null)
                return;

            if (_eyeFire == null)
            {
                _eyeFire = Instantiate(_eyeFirePrefab);
                _eyeFire.name = $"{_eyeFirePrefab.name}_{name}";
                _eyeLeft = _eyeFire.transform.Find("Left");
                _eyeRight = _eyeFire.transform.Find("Right");
            }

            // 3단계에서 몸집이 커지므로 붙일 때마다 지금 자세·크기로 다시 맞춘다
            PlaceEyeFire();
            _eyeFire.gameObject.SetActive(true);
            _eyeFire.Play(true);
            _eyeIgniteTime = Time.time;
            SetEyePop(_eyePop.x);
        }

        // 머리 뼈 로컬에 재 둔 두 눈 자리에 불을 하나씩 놓는다. 머리 뼈 자식이라 이후 자세·크기를 그대로 따라간다.
        // 실행 중 BakeMesh로 재면 한 프레임 전 자세·크기 처리 차이로 1.45배 Brute에서 눈 간격이 0.12m 좁고 0.13m 낮게 잡혔다 (11/24 측정)
        private void PlaceEyeFire()
        {
            float modelScale = Mathf.Max(0.01f, _modelRoot.lossyScale.y);
            Vector3 left;
            Vector3 right;
            if (_eyeLeftInHead != _eyeRightInHead)
            {
                left = _eyeBone.TransformPoint(_eyeLeftInHead);
                right = _eyeBone.TransformPoint(_eyeRightInHead);
            }
            else
            {
                // 재 둔 값이 없으면 머리 뼈 앞쪽으로 어림한다
                Vector3 guess = _eyeBone.position + transform.forward * (0.25f * modelScale);
                Vector3 half = transform.right * (DefaultEyeHalfSpacing * modelScale);
                left = guess - half;
                right = guess + half;
            }

            // 두 눈을 잇는 선이 불의 x축, 그와 수직인 수평 방향이 얼굴 앞 (머리가 돌아가 있어도 눈 선에 맞춘다)
            Vector3 across = right - left;
            var forward = Vector3.Cross(across, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f)
                forward = transform.forward;
            forward.Normalize();
            Vector3 push = forward * (_eyeForward * modelScale);

            Transform fire = _eyeFire.transform;
            fire.SetParent(_eyeBone, true);
            fire.SetPositionAndRotation((left + right) * 0.5f + push, Quaternion.LookRotation(forward, Vector3.Cross(forward, across.normalized)));
            // 머리 뼈 크기(모델 크기)가 이미 곱해지므로 월드 크기가 모델 크기가 되도록 나눈다
            float boneScale = Mathf.Max(0.01f, _eyeBone.lossyScale.x);
            fire.localScale = Vector3.one * (modelScale / boneScale);
            if (_eyeLeft != null)
                _eyeLeft.position = left + push;
            if (_eyeRight != null)
                _eyeRight.position = right + push;
        }

#if UNITY_EDITOR
        // 눈 메시의 정점을 머리 뼈 로컬로 옮겨 왼쪽·오른쪽 눈 가운데를 잰다 (bindpose 기준이라 자세·크기와 무관).
        // 모델을 바꾸면 다시 누른다. 에디터에서만 메시를 읽는다 (빌드에서는 Read/Write가 꺼져 있다)
        [ContextMenu("Measure Eyes")]
        private void MeasureEyes()
        {
            Transform model = _modelRoot != null ? _modelRoot : GetComponentInChildren<EnemyAnimator>(true)?.transform;
            if (model == null)
                return;

            SkinnedMeshRenderer eyeMesh = null;
            foreach (SkinnedMeshRenderer renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (renderer.name == _eyesName)
                    eyeMesh = renderer;
            }

            if (eyeMesh == null || eyeMesh.sharedMesh == null)
            {
                Debug.LogWarning($"[BruteArmorView] 눈 메시 '{_eyesName}'를 찾지 못했습니다.", this);
                return;
            }

            Transform[] bones = eyeMesh.bones;
            int headIndex = System.Array.FindIndex(bones, bone => bone != null && bone.name == _eyeFireBone);
            if (headIndex < 0)
            {
                Debug.LogWarning($"[BruteArmorView] 눈 메시가 '{_eyeFireBone}' 뼈에 붙어 있지 않습니다.", this);
                return;
            }

            Mesh mesh = eyeMesh.sharedMesh;
            Matrix4x4 toHead = mesh.bindposes[headIndex];
            Vector3[] vertices = mesh.vertices;
            var points = new Vector3[vertices.Length];
            Vector3 center = Vector3.zero;
            for (int i = 0; i < vertices.Length; i++)
            {
                points[i] = toHead.MultiplyPoint3x4(vertices[i]);
                center += points[i];
            }

            center /= Mathf.Max(1, vertices.Length);
            // 머리 뼈 로컬에서 모델 오른쪽 방향으로 나눈다
            Vector3 modelRight = bones[headIndex].InverseTransformDirection(model.right);
            Vector3 left = Vector3.zero, right = Vector3.zero;
            int leftCount = 0, rightCount = 0;
            foreach (Vector3 point in points)
            {
                if (Vector3.Dot(point - center, modelRight) < 0f)
                {
                    left += point;
                    leftCount++;
                }
                else
                {
                    right += point;
                    rightCount++;
                }
            }

            if (leftCount == 0 || rightCount == 0)
                return;

            UnityEditor.Undo.RecordObject(this, "Measure Eyes");
            _eyeLeftInHead = left / leftCount;
            _eyeRightInHead = right / rightCount;
            UnityEditor.EditorUtility.SetDirty(this);
        }
#endif

        // 붙는 순간 크게 피었다가 원래 크기로. 눈마다(Left·Right) 따로 키운다 (전체를 키우면 두 눈 간격까지 벌어진다)
        private void TickEyePop()
        {
            if (_eyeIgniteTime < 0f)
                return;

            float u = (Time.time - _eyeIgniteTime) / Mathf.Max(0.01f, _eyePop.y);
            if (u >= 1f)
            {
                SetEyePop(1f);
                _eyeIgniteTime = -1f;
                return;
            }

            u = Mathf.Clamp01(u);
            SetEyePop(Mathf.Lerp(_eyePop.x, 1f, u * u * (3f - 2f * u)));
        }

        private void SetEyePop(float pop)
        {
            Vector3 scale = Vector3.one * pop;
            if (_eyeLeft != null)
                _eyeLeft.localScale = scale;
            if (_eyeRight != null)
                _eyeRight.localScale = scale;
        }

        private void StopEyeFire()
        {
            _eyeIgniteTime = -1f;
            if (_eyeFire != null)
                _eyeFire.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        private void StartGrow(float multiplier)
        {
            _growFrom = _modelRoot.localScale.x / Mathf.Max(0.0001f, _baseModelScale.x);
            _growTo = multiplier;
            _growElapsed = 0f;
        }

        private void PlayAura(ref ParticleSystem aura, ParticleSystem prefab)
        {
            if (prefab == null)
                return;

            if (aura == null)
            {
                aura = Instantiate(prefab);
                aura.name = $"{prefab.name}_{name}";
            }

            aura.gameObject.SetActive(true);
            aura.Play(true);
        }

        private static void StopAura(ParticleSystem aura, bool clear)
        {
            if (aura == null)
                return;

            aura.Stop(true, clear ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting);
            if (clear)
                aura.gameObject.SetActive(false);
        }

        private static void FollowBone(ParticleSystem aura, Transform bone)
        {
            if (aura != null && bone != null && aura.isEmitting)
                aura.transform.position = bone.position;
        }

        private Transform FindBone(string boneName)
        {
            if (string.IsNullOrEmpty(boneName) || _modelRoot == null)
                return null;

            foreach (Transform child in _modelRoot.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == boneName)
                    return child;
            }

            return null;
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (_growElapsed < _growSeconds)
            {
                _growElapsed += deltaTime;
                float u = Mathf.Clamp01(_growElapsed / _growSeconds);
                // 살짝 넘쳤다가 자리 잡는다 (부풀어 오르는 느낌)
                float overshoot = Mathf.Sin(u * Mathf.PI) * 0.06f;
                float scale = Mathf.Lerp(_growFrom, _growTo, u * u * (3f - 2f * u)) + overshoot;
                _modelRoot.localScale = _baseModelScale * scale;
            }

            for (int i = _activePieces.Count - 1; i >= 0; i--)
            {
                Piece piece = _activePieces[i];
                if (!TickPiece(piece, deltaTime))
                    _activePieces.RemoveAt(i);
            }
        }

        // 날아가 떨어지고, 바닥에 놓였다가 가라앉아 꺼진다. 다 끝났으면 false
        private bool TickPiece(Piece piece, float deltaTime)
        {
            piece.Elapsed += deltaTime;
            Transform root = piece.Root;
            if (piece.Flying)
            {
                piece.Velocity += Vector3.down * (_gravity * deltaTime);
                root.position += piece.Velocity * deltaTime;
                root.Rotate(piece.SpinAxis, _spinSpeed * deltaTime, Space.World);
                if (root.position.y <= _groundY && piece.Velocity.y < 0f)
                {
                    Vector3 position = root.position;
                    position.y = _groundY;
                    root.position = position;
                    // 한 번 튕긴 뒤 느려지면 바닥에 놓는다
                    piece.Velocity = new Vector3(piece.Velocity.x * 0.5f, -piece.Velocity.y * _bounce, piece.Velocity.z * 0.5f);
                    if (piece.Velocity.y < 1f)
                    {
                        piece.Flying = false;
                        piece.Elapsed = 0f;
                    }
                }

                return true;
            }

            if (piece.Elapsed < _lingerSeconds)
                return true;

            float sink = (piece.Elapsed - _lingerSeconds) / _sinkSeconds;
            if (sink >= 1f)
            {
                root.gameObject.SetActive(false);
                piece.Active = false;
                return false;
            }

            Vector3 resting = root.position;
            resting.y = _groundY - _sinkDepth * sink;
            root.position = resting;
            return true;
        }

        private void Launch(Renderer source, Vector3 pushDirection)
        {
            Piece piece = GetOrCreatePiece(source);
            if (piece == null)
                return;

            // 지금 보이는 자세 그대로 조각을 놓는다
            if (source is SkinnedMeshRenderer skinned)
            {
                skinned.BakeMesh(piece.BakedMesh, true);
                piece.Root.SetPositionAndRotation(skinned.transform.position, skinned.transform.rotation);
            }
            else
            {
                piece.Root.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                piece.Root.localScale = source.transform.lossyScale;
            }

            source.enabled = false;
            piece.Root.gameObject.SetActive(true);
            piece.Velocity = pushDirection * _pushSpeed + Vector3.up * _upSpeed + Random.insideUnitSphere * _randomSpeed;
            piece.SpinAxis = Random.onUnitSphere;
            piece.Elapsed = 0f;
            piece.Flying = true;
            if (!piece.Active)
                _activePieces.Add(piece);
            piece.Active = true;
        }

        // 렌더러마다 조각 오브젝트를 한 번만 만들고 재사용한다. 부모 없이 월드에 둔다(Brute가 움직여도 따라가지 않게)
        private Piece GetOrCreatePiece(Renderer source)
        {
            if (_pieces.TryGetValue(source, out Piece existing))
                return existing;

            Mesh mesh;
            Mesh baked = null;
            if (source is SkinnedMeshRenderer skinned)
            {
                baked = new Mesh { name = source.name + "_Shed" };
                mesh = baked;
            }
            else
            {
                MeshFilter filter = source.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null)
                    return null;
                mesh = filter.sharedMesh;
            }

            var go = new GameObject($"Shed_{source.name}");
            go.SetActive(false);
            MeshFilter pieceFilter = go.AddComponent<MeshFilter>();
            pieceFilter.sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = source.sharedMaterials;

            var piece = new Piece { Source = source, Root = go.transform, Filter = pieceFilter, BakedMesh = baked };
            _pieces.Add(source, piece);
            return piece;
        }

        private void SetEyeColor(bool enraged)
        {
            if (_eyes == null)
                return;

            if (!enraged)
            {
                _eyes.SetPropertyBlock(null);
                return;
            }

            _eyeBlock ??= new MaterialPropertyBlock();
            _eyes.GetPropertyBlock(_eyeBlock);
            _eyeBlock.SetColor(BaseColorId, _enragedEyeColor);
            _eyes.SetPropertyBlock(_eyeBlock);
        }

        private Renderer FindRenderer(string rendererName)
        {
            if (string.IsNullOrEmpty(rendererName) || _modelRoot == null)
                return null;

            foreach (Renderer renderer in _modelRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.name == rendererName)
                    return renderer;
            }

            return null;
        }

        private void OnDestroy()
        {
            // 부모 없이 만든 조각·반복 연출과 구운 메시를 같이 지운다
            if (_stage2Aura != null)
                Destroy(_stage2Aura.gameObject);
            if (_stage3Aura != null)
                Destroy(_stage3Aura.gameObject);
            foreach (ParticleSystem ember in _stage3Embers)
            {
                if (ember != null)
                    Destroy(ember.gameObject);
            }

            foreach (Piece piece in _pieces.Values)
            {
                if (piece.Root != null)
                    Destroy(piece.Root.gameObject);
                if (piece.BakedMesh != null)
                    Destroy(piece.BakedMesh);
            }
        }
    }
}
