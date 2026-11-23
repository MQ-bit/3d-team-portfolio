using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 떨어진 뼈 하나 (11/23: 경험치 뼛조각 → 뼈 재화). 모양과 상태만 갖고, 움직임·줍기 판정은 ExperienceDrops가 한꺼번에 한다 (충돌체 없음).
    /// ExperienceDrops의 오브젝트 풀에서 꺼내고 돌려받는다.
    /// 꺼낼 때마다(OnEnable) 해골 캐릭터에서 떼어 낸 뼈 모양(해골·팔뼈·다리뼈·갈비뼈·턱뼈 등) 중 하나를 골라
    /// 긴 쪽이 바닥에 눕도록 놓고, 방향·기울기를 조금씩 다르게 한다. 값은 모두 연출 값이다.
    /// </summary>
    public sealed class ExpShard : MonoBehaviour
    {
        private const float MaxTilt = 18f;

        [Tooltip("돌고 떠다니는 모양 (자식). 비우면 이 오브젝트 자체")]
        [SerializeField] private Transform _visual;
        [Tooltip("뼈 모양을 바꿔 끼울 메시 (Visual 아래)")]
        [SerializeField] private MeshFilter _shape;
        [Tooltip("고를 뼈 모양들 (04.Art/Meshes/BoneDrop_*)")]
        [SerializeField] private Mesh[] _variants = System.Array.Empty<Mesh>();

        /// <summary>담긴 경험치.</summary>
        public int Value { get; set; }

        /// <summary>떨어진 뒤 지난 시간 (초).</summary>
        public float Age { get; set; }

        /// <summary>흩어질 때 출발점과 도착점.</summary>
        public Vector3 From { get; set; }
        public Vector3 To { get; set; }

        /// <summary>빨려 가는 속도 (m/s). 0이면 아직 끌리지 않는다.</summary>
        public float Speed { get; set; }

        public Transform Visual => _visual != null ? _visual : transform;

        private void OnEnable()
        {
            if (_shape == null || _variants == null || _variants.Length == 0)
            {
                return;
            }

            Mesh mesh = _variants[Random.Range(0, _variants.Length)];
            if (mesh == null)
            {
                return;
            }

            _shape.sharedMesh = mesh;
            // 세로로 긴 뼈(다리뼈·갈비뼈)는 눕힌다
            Vector3 size = mesh.bounds.size;
            bool tall = size.y > size.x && size.y > size.z;
            Quaternion lay = tall ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
            var tilt = Quaternion.Euler(Random.Range(-MaxTilt, MaxTilt), Random.Range(0f, 360f), Random.Range(-MaxTilt, MaxTilt));
            Transform shape = _shape.transform;
            shape.localRotation = tilt * lay;
            // 바닥에 닿게 가장 낮은 점만큼 올린다
            float halfHeight = (tall ? size.z : size.y) * 0.5f;
            shape.localPosition = new Vector3(0f, halfHeight * 0.6f, 0f);
        }
    }
}
