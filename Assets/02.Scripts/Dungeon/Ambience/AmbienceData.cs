using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 던전 배경 연출 수치 (떠다니는 먼지). 모두 연출 값이고 기획서에 없는 가안이다 (11/30).
    /// 플레이에는 영향이 없다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Ambience Data", fileName = "AmbienceData")]
    public class AmbienceData : ScriptableObject
    {
        [Header("재질")]
        [Tooltip("먼지용 반투명 입자 재질")]
        [SerializeField] private Material _dustMaterial;

        [Header("떠다니는 먼지 (가안)")]
        [Tooltip("가안. 플레이어 주변에 떠 있는 먼지 수 (최대)")]
        [SerializeField, Min(0)] private int _moteCount = 70;
        [Tooltip("가안. 떠다니는 먼지가 생기는 상자 크기 (m, 플레이어 기준 가운데)")]
        [SerializeField] private Vector3 _moteArea = new Vector3(24f, 3.5f, 20f);
        [Tooltip("가안. 상자 가운데 높이 (m, 플레이어 발 기준)")]
        [SerializeField] private float _moteHeight = 1.8f;
        [SerializeField] private Vector2 _moteSize = new Vector2(0.03f, 0.07f);
        [SerializeField] private Vector2 _moteLifetime = new Vector2(6f, 11f);
        [Tooltip("떠다니는 흔들림 세기")]
        [SerializeField, Min(0f)] private float _moteDrift = 0.12f;
        [SerializeField] private Color _moteColor = new Color(1f, 0.92f, 0.78f, 0.35f);

        public Material DustMaterial => _dustMaterial;

        public int MoteCount => _moteCount;
        public Vector3 MoteArea => _moteArea;
        public float MoteHeight => _moteHeight;
        public Vector2 MoteSize => _moteSize;
        public Vector2 MoteLifetime => _moteLifetime;
        public float MoteDrift => _moteDrift;
        public Color MoteColor => _moteColor;
    }
}
