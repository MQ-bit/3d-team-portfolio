using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 길잡이 빛(Wayfinder) 수치. 기획서에 없는 값이라 전부 가안이다.
    /// 헤맴 판정: 탈출구까지 남은 길(NavMesh 경로 길이)의 최단 기록(진행률)이 일정 시간 동안 줄지 않으면 헤맨 것으로 본다.
    /// 안내: 플레이어 위치에서 탈출구 쪽 길을 따라, 진행률이 멈춘 곳을 조금 지난 데까지만 날아간다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Wayfinder Data", fileName = "WayfinderData")]
    public class WayfinderData : ScriptableObject
    {
        [Header("헤맴 판정 (가안)")]
        [Tooltip("탈출구까지 남은 길을 다시 재는 간격 (초)")]
        [SerializeField, Min(0.1f)] private float _checkInterval = 1f;
        [Tooltip("남은 길이 가장 짧았던 기록보다 이만큼(m) 더 줄어야 진척으로 본다")]
        [SerializeField, Min(0f)] private float _progressStepMeters = 4f;
        [Tooltip("진행률(최단 기록)이 이만큼(초) 오르지 않으면 길잡이를 띄운다")]
        [SerializeField, Min(1f)] private float _lostSeconds = 40f;

        [Header("안내 범위 (가안)")]
        [Tooltip("진행률이 멈춘 곳(탈출구에 가장 가까이 갔던 만큼)을 지나 더 안내하는 거리 (m)")]
        [SerializeField, Min(0f)] private float _guideBeyondMeters = 8f;
        [Tooltip("안내하는 길이가 이보다 짧으면 띄우지 않는다 (m)")]
        [SerializeField, Min(0f)] private float _minGuideMeters = 6f;
        [Tooltip("가안 (11/26). 한 번 안내해 준 끝 지점보다 출구까지 남은 길이 이만큼(m) 늘면(되돌아가면) 헤맴 시간을 기다리지 않고 바로 다시 안내한다")]
        [SerializeField, Min(0f)] private float _backtrackMeters = 6f;

        [Header("빛 움직임 (가안)")]
        [Tooltip("날아가는 속도 (m/s)")]
        [SerializeField, Min(0.1f)] private float _speed = 7f;
        [Tooltip("플레이어보다 이만큼(m) 앞서면 멈춰서 기다린다")]
        [SerializeField, Min(1f)] private float _leadMeters = 7f;
        [Tooltip("플레이어가 이만큼(m) 안으로 오면 끝 지점에 닿은 것으로 보고 흩어진다")]
        [SerializeField, Min(0.5f)] private float _arriveMeters = 3f;
        [Tooltip("플레이어가 따라오지 않고 이만큼(초) 지나면 흩어진다")]
        [SerializeField, Min(1f)] private float _giveUpSeconds = 20f;

        [Header("빛 모양 (연출)")]
        [Tooltip("비우면 아래 색·재질로 빛·꼬리·반짝이를 만들어 쓴다. 넣으면 이 프리팹을 날린다")]
        [SerializeField] private GameObject _guidePrefab;
        [Tooltip("꼬리·반짝이 재질 (가산 파티클 재질)")]
        [SerializeField] private Material _material;
        [SerializeField] private Color _color = new Color(0.55f, 1f, 0.65f, 1f);

        public float CheckInterval => _checkInterval;
        public float ProgressStepMeters => _progressStepMeters;
        public float LostSeconds => _lostSeconds;
        public float GuideBeyondMeters => _guideBeyondMeters;
        public float MinGuideMeters => _minGuideMeters;
        public float BacktrackMeters => _backtrackMeters;
        public float Speed => _speed;
        public float LeadMeters => _leadMeters;
        public float ArriveMeters => _arriveMeters;
        public float GiveUpSeconds => _giveUpSeconds;
        public GameObject GuidePrefab => _guidePrefab;
        public Material Material => _material;
        public Color Color => _color;
    }
}
