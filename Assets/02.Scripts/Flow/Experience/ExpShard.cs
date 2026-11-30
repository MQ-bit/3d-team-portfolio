using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 경험치 구슬 하나 (11/26). 카메라를 보는 둥근 픽셀 구슬 그림(SpriteRenderer, 2D)이고, 색은 노랑 ↔ 초록을 오간다 (구슬마다 박자가 조금씩 다르다).
    /// 모양과 상태만 갖고, 움직임·줍기 판정은 ExperienceDrops가 한꺼번에 한다 (충돌체 없음).
    /// ExperienceDrops의 오브젝트 풀에서 꺼내고 돌려받는다.
    /// </summary>
    public sealed class ExpShard : MonoBehaviour
    {
        // 연출 값: 노랑 ↔ 초록 한 번 오가는 시간(초), 빛 번짐 투명도
        private const float PulseSeconds = 1.1f;
        private const float GlowAlpha = 0.35f;
        private static readonly Color Yellow = new Color(1f, 0.95f, 0.25f);
        private static readonly Color Green = new Color(0.45f, 1f, 0.2f);

        [Tooltip("떠다니는 모양 (자식). 카메라를 보게 돌린다. 비우면 이 오브젝트 자체")]
        [SerializeField] private Transform _visual;
        [Tooltip("색이 노랑 ↔ 초록으로 오가는 구슬 그림들 ([0] 본체, 나머지는 빛 번짐)")]
        [SerializeField] private SpriteRenderer[] _tinted = System.Array.Empty<SpriteRenderer>();

        private float _phase;
        private Camera _camera;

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
            _phase = Random.value;
        }

        // 카메라를 보게 돌리고 색을 노랑 ↔ 초록으로 오가게 한다
        private void LateUpdate()
        {
            if (_camera == null)
            {
                _camera = Camera.main;
            }

            if (_camera != null)
            {
                Visual.rotation = _camera.transform.rotation;
            }

            float t = 0.5f + 0.5f * Mathf.Sin((Time.time / PulseSeconds + _phase) * Mathf.PI * 2f);
            var color = Color.Lerp(Green, Yellow, t);
            for (int i = 0; i < _tinted.Length; i++)
            {
                if (_tinted[i] != null)
                {
                    _tinted[i].color = new Color(color.r, color.g, color.b, i == 0 ? 1f : GlowAlpha);
                }
            }
        }
    }
}
