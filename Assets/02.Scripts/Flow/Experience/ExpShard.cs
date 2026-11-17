using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 경험치 뼛조각 하나. 모양과 상태만 갖고, 움직임·줍기 판정은 ExperienceDrops가 한꺼번에 한다 (Update 없음, 충돌체 없음).
    /// ExperienceDrops의 오브젝트 풀에서 꺼내고 돌려받는다.
    /// </summary>
    public sealed class ExpShard : MonoBehaviour
    {
        [Tooltip("돌고 떠다니는 모양 (자식). 비우면 이 오브젝트 자체")]
        [SerializeField] private Transform _visual;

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
    }
}
