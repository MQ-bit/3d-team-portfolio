using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 폭탄병 심지가 타들어 가는 연출. 폭탄병 몸(머리 위 폭탄)과 떨어진 폭탄(DroppedBomb)이 같이 쓴다.
    /// 자식에서 이름으로 폭탄·심지 조각·불꽃을 찾는다. SetBurn(0~1)을 매 프레임 부르면
    /// 불꽃이 심지 끝에서 폭탄 쪽으로 옮겨 가며 지나간 조각을 지우고, 끝이 가까울수록 폭탄이 빨리 깜빡이며 부푼다.
    /// 값은 모두 연출 파라미터라 인스펙터에 둔다.
    /// </summary>
    public sealed class BomberFuseView : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Header("찾을 이름")]
        [SerializeField] private string _bombName = "Bomber_Bomb";
        [Tooltip("이 이름으로 시작하는 렌더러가 심지 조각이다. 이름 끝 숫자가 작을수록 폭탄에 가깝다")]
        [SerializeField] private string _fuseSegmentPrefix = "FuseSeg_";
        [SerializeField] private string _sparkName = "Spark";

        [Header("불꽃")]
        [Tooltip("불꽃 크기 흔들림 폭 (기본 크기 대비)")]
        [SerializeField, Min(0f)] private float _sparkFlicker = 0.45f;
        [Tooltip("타는 동안 불꽃 기본 크기 배율")]
        [SerializeField, Min(0f)] private float _sparkBurnScale = 1.6f;

        [Header("폭탄 깜빡임")]
        [SerializeField] private Color _blinkColor = new Color(1f, 0.25f, 0.15f, 1f);
        [Tooltip("시작·끝 깜빡임 횟수(초당)")]
        [SerializeField] private Vector2 _blinkRate = new Vector2(3f, 12f);
        [Tooltip("끝날 때 폭탄이 부푸는 배율")]
        [SerializeField, Min(1f)] private float _swellScale = 1.25f;

        private Renderer _bomb;
        private Transform _bombTransform;
        private Vector3 _bombScale;
        private Renderer[] _segments;
        private Vector3[] _path;
        private Transform _spark;
        private Vector3 _sparkPosition;
        private Vector3 _sparkScale;
        private ParticleSystem _sparkParticles;
        private MaterialPropertyBlock _block;
        private Color _bombColor = Color.white;
        private bool _found;
        private bool _burning;
        private float _blinkPhase;

        /// <summary>머리 위 폭탄. 죽을 때 떨어뜨릴 폭탄의 시작 위치로 쓴다. 못 찾았으면 null.</summary>
        public Transform BombTransform => _bombTransform;

        private void Awake()
        {
            Find();
        }

        /// <summary>progress 0 = 막 불붙음, 1 = 터지기 직전.</summary>
        public void SetBurn(float progress)
        {
            if (!_found)
                return;

            progress = Mathf.Clamp01(progress);
            if (!_burning)
            {
                _burning = true;
                if (_sparkParticles != null)
                    _sparkParticles.Play(true);
            }

            MoveSpark(progress);
            Blink(progress);
        }

        /// <summary>처음 상태(심지 다 있음, 불꽃 끝에, 깜빡임 없음)로 되돌린다.</summary>
        public void ResetView()
        {
            if (!_found)
                return;

            _burning = false;
            _blinkPhase = 0f;
            foreach (Renderer segment in _segments)
                segment.enabled = true;

            if (_spark != null)
            {
                _spark.localPosition = _sparkPosition;
                _spark.localScale = _sparkScale;
            }

            if (_sparkParticles != null)
                _sparkParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            if (_bombTransform != null)
                _bombTransform.localScale = _bombScale;
            if (_bomb != null)
                _bomb.SetPropertyBlock(null);
        }

        private void Find()
        {
            foreach (Transform child in GetComponentsInChildren<Transform>(true))
            {
                if (child.name == _bombName)
                    _bombTransform = child;
                else if (child.name == _sparkName)
                    _spark = child;
            }

            if (_bombTransform == null || _spark == null)
            {
                Debug.LogWarning($"[BomberFuseView] {name}: '{_bombName}' 또는 '{_sparkName}'을 찾지 못했습니다. 심지 연출 없이 동작합니다.", this);
                return;
            }

            _bomb = _bombTransform.GetComponent<Renderer>();
            _bombScale = _bombTransform.localScale;
            if (_bomb != null && _bomb.sharedMaterial != null && _bomb.sharedMaterial.HasProperty(BaseColorId))
                _bombColor = _bomb.sharedMaterial.GetColor(BaseColorId);
            _block = new MaterialPropertyBlock();

            _sparkPosition = _spark.localPosition;
            _sparkScale = _spark.localScale;
            _sparkParticles = _spark.GetComponentInChildren<ParticleSystem>(true);

            // 심지 조각: 이름 끝 숫자 순(폭탄 쪽 → 끝). 불꽃은 끝(마지막 조각)에서 폭탄 쪽(0번)으로 간다
            Transform fuse = _spark.parent;
            var found = new System.Collections.Generic.List<Renderer>();
            foreach (Renderer r in fuse.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.StartsWith(_fuseSegmentPrefix))
                    found.Add(r);
            }

            found.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            _segments = found.ToArray();

            // 경로: 불꽃 자리 → 마지막 조각 → … → 0번 조각 (불꽃의 부모 기준 좌표)
            _path = new Vector3[_segments.Length + 1];
            _path[0] = _sparkPosition;
            for (int i = 0; i < _segments.Length; i++)
                _path[i + 1] = PointInFuse(fuse, _segments[_segments.Length - 1 - i].transform);

            _found = true;
        }

        // 조각 위치를 심지(fuse) 기준 좌표로. 월드 행렬(InverseTransformPoint)을 거치지 않고 로컬 값만 곱한다:
        // 11/27 일시정지 중 처치한 폭탄병에서 경로가 NaN으로 저장돼 매 프레임 에러가 쏟아진 적이 있다(원인 재현 못 함).
        // 로컬 값은 프리팹 그대로라 애니메이션·월드 크기와 상관없이 늘 같다
        private static Vector3 PointInFuse(Transform fuse, Transform target)
        {
            Vector3 point = Vector3.zero;
            for (Transform t = target; t != fuse; t = t.parent)
            {
                if (t == null)
                    return fuse.InverseTransformPoint(target.position);   // 심지 아래가 아니면 (구조가 바뀐 경우) 예전 방식
                point = t.localPosition + t.localRotation * Vector3.Scale(t.localScale, point);
            }

            return point;
        }

        private void MoveSpark(float progress)
        {
            int legs = _path.Length - 1;
            if (legs <= 0)
                return;

            float along = progress * legs;
            int leg = Mathf.Min(Mathf.FloorToInt(along), legs - 1);
            var spark = Vector3.Lerp(_path[leg], _path[leg + 1], along - leg);
            // 비정상 값이면 옮기지 않는다 (Transform에 NaN을 넣으면 매 프레임 에러·렌더 경고가 쏟아진다)
            if (float.IsFinite(spark.x) && float.IsFinite(spark.y) && float.IsFinite(spark.z))
                _spark.localPosition = spark;

            // 불꽃이 지나간 조각(가운데를 넘은 조각)을 지운다. k번째로 타는 조각 = 끝에서 k번째
            for (int k = 0; k < _segments.Length; k++)
                _segments[_segments.Length - 1 - k].enabled = along < k + 1f;

            float flicker = 1f + _sparkFlicker * (Mathf.PerlinNoise(Time.time * 18f, 0.37f) * 2f - 1f);
            _spark.localScale = _sparkScale * (_sparkBurnScale * flicker);
        }

        private void Blink(float progress)
        {
            // 깜빡임 속도가 점점 빨라지므로 위상을 매 프레임 더해 간다 (속도가 바뀌어도 튀지 않게)
            float rate = Mathf.Lerp(_blinkRate.x, _blinkRate.y, progress * progress);
            _blinkPhase += rate * Time.deltaTime;
            float on = 0.5f - 0.5f * Mathf.Cos(_blinkPhase * 2f * Mathf.PI);

            if (_bomb != null)
            {
                _block.SetColor(BaseColorId, Color.Lerp(_bombColor, _blinkColor, on));
                _bomb.SetPropertyBlock(_block);
            }

            float swell = Mathf.Lerp(1f, _swellScale, progress * progress) * (1f + 0.06f * on);
            _bombTransform.localScale = _bombScale * swell;
        }
    }
}
