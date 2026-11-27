using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 사망 순간 모델을 부위 조각(머리·팔·다리·무기 등)으로 바꿔 흩뿌린다 (HJ10).
    /// Rigidbody 없이 포물선·바닥 튕김을 직접 계산한다: 물리 비용이 없고 Layer를 건드리지 않는다.
    /// 조각은 이 적이 처음 죽을 때 한 번 만들고 계속 재사용한다 (적이 풀링되므로 조각도 함께 풀링된다).
    /// 시간은 DeadState가 Tick으로 넘긴다. 조각 수명 = 사망 연출 시간이고, 끝나기 직전에 바닥 아래로 가라앉는다.
    /// </summary>
    [DisallowMultipleComponent]
    public class BoneScatter : MonoBehaviour
    {
        [Tooltip("조각으로 바꿀 모델 루트. 비우면 EnemyAnimator가 붙은 자식을 쓴다")]
        [SerializeField] private Transform _modelRoot;
        [Tooltip("이름에 이 글자가 들어간 렌더러는 조각으로 날리지 않고 사망 때 끄기만 한다 (발광하는 눈 등)")]
        [SerializeField] private string[] _hideOnlyNames = { "Eyes" };

        [Header("Launch")]
        [Tooltip("맞은 방향으로 밀려나는 속도(m/s) 범위")]
        [SerializeField] private Vector2 _pushSpeed = new Vector2(1.5f, 3f);
        [Tooltip("위로 튀는 속도(m/s) 범위")]
        [SerializeField] private Vector2 _upSpeed = new Vector2(3f, 5f);
        [Tooltip("몸 중심에서 바깥으로 퍼지는 속도(m/s)")]
        [SerializeField, Min(0f)] private float _burstSpeed = 3f;
        [Tooltip("조각마다 무작위로 더하는 수평 속도(m/s)")]
        [SerializeField, Min(0f)] private float _randomSpeed = 1.5f;
        [Tooltip("회전 속도(도/초) 범위")]
        [SerializeField] private Vector2 _spinSpeed = new Vector2(360f, 900f);

        [Header("Ground")]
        [SerializeField, Min(0f)] private float _gravity = 26f;
        [Tooltip("바닥에 닿을 때 남는 세로 속도 비율")]
        [SerializeField, Range(0f, 1f)] private float _bounce = 0.3f;
        [Tooltip("바닥에 닿을 때 남는 수평 속도 비율")]
        [SerializeField, Range(0f, 1f)] private float _groundFriction = 0.5f;
        [Tooltip("튕긴 뒤 세로 속도가 이보다 작으면 멈춘다(m/s)")]
        [SerializeField, Min(0f)] private float _restSpeed = 0.8f;

        [Header("Sink (사망 연출 끝부분)")]
        [Tooltip("연출이 끝나기 이만큼 전부터 바닥 아래로 가라앉는다(초)")]
        [SerializeField, Min(0f)] private float _sinkSeconds = 0.25f;
        [SerializeField, Min(0f)] private float _sinkDepth = 0.5f;

        private readonly List<Piece> _pieces = new List<Piece>();
        private bool _built;
        private bool _scattered;
        // 다음 한 번의 흩어짐을 폭발(사방·위로)로 할 때의 세기 배율. 0이면 보통(맞은 방향)
        private float _explosionScale;
        private float _groundY;
        private float _elapsed;

        private sealed class Piece
        {
            public Renderer Source;
            public SkinnedMeshRenderer Skinned;     // 없으면 MeshFilter를 쓰는 정적 메시 (무기 등)
            public MeshFilter SourceFilter;
            public Mesh BakedMesh;                  // Skinned일 때만. 한 번 만들고 매번 덮어쓴다
            public bool HideOnly;                   // 조각 없이 사망 때 끄기만 한다 (Root·Visual 없음)
            public Transform Root;                  // 조각 중심. 여기를 움직이고 돌린다
            public Transform Visual;                // 메시를 중심에 맞추려고 한 칸 내린 자식
            public float Radius;
            public Vector3 Velocity;
            public Vector3 SpinAxis;
            public float SpinSpeed;
            public bool Active;
            public bool Resting;
        }

        public bool IsScattered => _scattered;

        private void Awake()
        {
            if (!ResolveModelRoot())
            {
                Debug.LogError($"[BoneScatter] {name}: 모델 루트를 찾지 못했습니다. 흩어짐 없이 사망합니다.", this);
                enabled = false;
            }
        }

        /// <summary>
        /// 조각을 미리 만든다 (HJ27). 풀이 적을 만들 때 부른다: 처음 죽는 순간 만들면 여럿이 한꺼번에 죽을 때
        /// 한 프레임에 몰린다 (빌드 측정: 40마리 첫 동시 처치 24.6ms, 두 번째부터 12ms).
        /// 비활성 부모 아래라 Awake 전이어도 된다.
        /// </summary>
        public void Prewarm()
        {
            if (!_built && ResolveModelRoot())
                Build();
        }

        private bool ResolveModelRoot()
        {
            if (_modelRoot == null)
            {
                EnemyAnimator anim = GetComponentInChildren<EnemyAnimator>(true);
                _modelRoot = anim != null ? anim.transform : null;
            }

            return _modelRoot != null;
        }

        /// <summary>
        /// 지금 자세 그대로 모델을 조각으로 바꾸고 원래 모델을 숨긴다. pushDirection은 수평 단위 벡터(맞은 방향).
        /// </summary>
        /// <summary>
        /// 다음 Scatter 한 번을 폭발로 바꾼다: 맞은 방향을 무시하고 몸 가운데서 사방·위로 scale배 세게 퍼진다 (폭탄병 자폭).
        /// Scatter가 쓰고 나면 지워진다.
        /// </summary>
        public void PrepareExplosion(float scale)
        {
            _explosionScale = Mathf.Max(0f, scale);
        }

        public void Scatter(Vector3 pushDirection)
        {
            if (!enabled || _scattered)
                return;

            if (!_built)
                Build();

            _scattered = true;
            float explosion = _explosionScale;
            _explosionScale = 0f;
            if (explosion > 0f)
                pushDirection = Vector3.zero;
            _elapsed = 0f;
            _groundY = transform.position.y;

            // 바깥으로 퍼지는 기준: 몸 가운데쯤
            Vector3 bodyCenter = _modelRoot.position + Vector3.up * 0.8f;

            foreach (Piece piece in _pieces)
            {
                piece.Active = piece.Source != null && piece.Source.enabled && piece.Source.gameObject.activeInHierarchy;
                if (!piece.Active)
                    continue;

                piece.Source.enabled = false;
                if (piece.HideOnly)
                    continue;

                PlacePiece(piece);
                Launch(piece, pushDirection, bodyCenter);
                if (explosion > 0f)
                {
                    // 바깥·위 성분을 키운다 (Launch의 무작위·바깥 퍼짐은 그대로 두고 세기만 곱한다)
                    Vector3 velocity = piece.Velocity;
                    piece.Velocity = new Vector3(velocity.x * explosion, velocity.y * Mathf.Sqrt(explosion), velocity.z * explosion);
                }
                piece.Root.gameObject.SetActive(true);
            }
        }

        /// <summary>DeadState가 매 프레임 부른다. duration은 사망 연출 전체 시간(초).</summary>
        public void Tick(float deltaTime, float duration)
        {
            if (!_scattered)
                return;

            _elapsed += deltaTime;
            // 끝부분에는 바닥을 내려 조각을 묻는다. 아직 떨어지는 조각은 내려간 바닥까지 마저 떨어진다
            float sinkStart = duration - _sinkSeconds;
            float sinkOffset = _elapsed <= sinkStart ? 0f
                : _sinkSeconds > 0f ? Mathf.Min(1f, (_elapsed - sinkStart) / _sinkSeconds) * _sinkDepth : _sinkDepth;

            foreach (Piece piece in _pieces)
            {
                if (!piece.Active || piece.HideOnly)
                    continue;

                Vector3 position = piece.Root.position;
                float floor = _groundY + piece.Radius - sinkOffset;
                if (piece.Resting)
                {
                    if (position.y > floor)
                    {
                        position.y = floor;
                        piece.Root.position = position;
                    }

                    continue;
                }

                piece.Velocity.y -= _gravity * deltaTime;
                position += piece.Velocity * deltaTime;
                piece.Root.Rotate(piece.SpinAxis, piece.SpinSpeed * deltaTime, Space.World);

                if (position.y <= floor)
                {
                    position.y = floor;
                    if (piece.Velocity.y < 0f)
                    {
                        piece.Velocity.y = -piece.Velocity.y * _bounce;
                        piece.Velocity.x *= _groundFriction;
                        piece.Velocity.z *= _groundFriction;
                        piece.SpinSpeed *= 0.5f;
                    }

                    if (piece.Velocity.y < _restSpeed)
                    {
                        piece.Velocity = Vector3.zero;
                        piece.Resting = true;
                    }
                }

                piece.Root.position = position;
            }
        }

        /// <summary>조각을 숨기고 원래 모델을 다시 보이게 한다. 스폰·반환 때 EnemyController가 부른다.</summary>
        public void ResetForReuse()
        {
            _explosionScale = 0f;
            if (!_scattered)
                return;

            _scattered = false;
            foreach (Piece piece in _pieces)
            {
                if (!piece.Active)
                    continue;

                piece.Active = false;
                if (piece.Root != null)
                    piece.Root.gameObject.SetActive(false);
                if (piece.Source != null)
                    piece.Source.enabled = true;
            }
        }

        // 처음 죽을 때 한 번: 모델의 렌더러마다 조각 오브젝트를 만든다
        private void Build()
        {
            _built = true;
            foreach (Renderer source in _modelRoot.GetComponentsInChildren<Renderer>(true))
            {
                var skinned = source as SkinnedMeshRenderer;
                MeshFilter sourceFilter = null;
                if (skinned == null)
                {
                    if (!(source is MeshRenderer))
                        continue;           // 파티클 등은 조각으로 만들지 않는다
                    sourceFilter = source.GetComponent<MeshFilter>();
                    if (sourceFilter == null || sourceFilter.sharedMesh == null)
                        continue;
                }
                else if (skinned.sharedMesh == null)
                {
                    continue;
                }

                if (IsHideOnly(source.name))
                {
                    _pieces.Add(new Piece { Source = source, HideOnly = true });
                    continue;
                }

                Transform root = new GameObject($"Bone_{source.name}").transform;
                root.SetParent(transform, false);
                Transform visual = new GameObject("Visual").transform;
                visual.SetParent(root, false);

                MeshFilter filter = visual.gameObject.AddComponent<MeshFilter>();
                MeshRenderer renderer = visual.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = source.sharedMaterials;
                renderer.shadowCastingMode = source.shadowCastingMode;
                renderer.receiveShadows = source.receiveShadows;

                Mesh baked = null;
                if (skinned != null)
                {
                    baked = new Mesh { name = $"{source.name}_Baked" };
                    baked.MarkDynamic();
                    filter.sharedMesh = baked;
                }
                else
                {
                    filter.sharedMesh = sourceFilter.sharedMesh;
                }

                root.gameObject.SetActive(false);
                _pieces.Add(new Piece
                {
                    Source = source,
                    Skinned = skinned,
                    SourceFilter = sourceFilter,
                    BakedMesh = baked,
                    Root = root,
                    Visual = visual,
                });
            }
        }

        private bool IsHideOnly(string rendererName)
        {
            if (_hideOnlyNames == null)
                return false;

            foreach (string part in _hideOnlyNames)
            {
                if (!string.IsNullOrEmpty(part) && rendererName.Contains(part))
                    return true;
            }

            return false;
        }

        // 원래 렌더러의 지금 자세·위치를 조각에 옮긴다. 회전 중심이 발밑이 아니라 조각 가운데가 되도록 맞춘다
        private static void PlacePiece(Piece piece)
        {
            Transform source = piece.Source.transform;
            Bounds bounds;
            Vector3 visualScale;
            if (piece.Skinned != null)
            {
                // useScale: 크기까지 정점에 구워 넣는다 → 조각 자체 크기는 1
                piece.Skinned.BakeMesh(piece.BakedMesh, true);
                bounds = piece.BakedMesh.bounds;
                visualScale = Vector3.one;
            }
            else
            {
                bounds = piece.SourceFilter.sharedMesh.bounds;
                visualScale = source.lossyScale;
            }

            var center = Vector3.Scale(bounds.center, visualScale);
            var extents = Vector3.Scale(bounds.extents, visualScale);
            // 왼손잡이(모델 x 반전)면 크기가 음수라 반지름이 늘 최소값이 된다 → 절댓값
            extents = new Vector3(Mathf.Abs(extents.x), Mathf.Abs(extents.y), Mathf.Abs(extents.z));
            piece.Root.SetPositionAndRotation(source.position + source.rotation * center, source.rotation);
            piece.Visual.localPosition = -center;
            piece.Visual.localScale = visualScale;
            // 누웠을 때 바닥에서 뜨는 높이 ≈ 가장 얇은 쪽 반지름
            piece.Radius = Mathf.Max(0.03f, Mathf.Min(extents.x, Mathf.Min(extents.y, extents.z)));
        }

        private void Launch(Piece piece, Vector3 pushDirection, Vector3 bodyCenter)
        {
            Vector3 outward = piece.Root.position - bodyCenter;
            outward.y = 0f;
            // 몸 한가운데 조각(머리·몸통)은 바깥 방향이 거의 없어 덩어리로 같이 날아간다 → 무작위 방향으로 벌린다
            if (outward.sqrMagnitude < 0.04f)
            {
                Vector2 any = Random.insideUnitCircle.normalized;
                outward = new Vector3(any.x, 0f, any.y);
            }
            else
            {
                outward.Normalize();
            }

            Vector2 random = Random.insideUnitCircle * _randomSpeed;
            Vector3 velocity = pushDirection * Random.Range(_pushSpeed.x, _pushSpeed.y)
                + outward * _burstSpeed
                + new Vector3(random.x, 0f, random.y);
            // 공격자 쪽으로 되튀는 성분은 지운다: 맞은 방향 앞·옆 부채꼴로만 퍼져야 타격 방향이 읽힌다
            float backward = Vector3.Dot(velocity, pushDirection);
            if (backward < 0f)
                velocity -= pushDirection * backward;
            velocity.y = Random.Range(_upSpeed.x, _upSpeed.y);

            piece.Velocity = velocity;
            piece.SpinAxis = Random.onUnitSphere;
            piece.SpinSpeed = Random.Range(_spinSpeed.x, _spinSpeed.y);
            piece.Resting = false;
        }
    }
}
