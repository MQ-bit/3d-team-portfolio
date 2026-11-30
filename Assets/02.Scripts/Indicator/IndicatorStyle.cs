using UnityEngine;

namespace BoneBreaker.Indicators
{
    /// <summary>
    /// 바닥 범위 표시(GroundIndicator)의 색·투명도 묶음. 쓰는 쪽마다 에셋을 하나씩 정해 두고 골라 쓴다.
    /// 06.ScriptableObjects/Indicator에 기본 에셋이 있다: 적(빨강), 기믹(주황),
    /// 플레이어 캐릭터는 직업 고유색 — 광전사 #8B1E3F, 쌍석궁 #00A896, 마법사 #6A0DAD (조종 중이든 동료든 같은 색. ClassIndicatorStyles로 고른다).
    /// 모두 연출 값이라 게임플레이 수치(범위 크기·시간)는 여기 두지 않는다. 크기·시간은 부르는 쪽이 자기 데이터(EnemyData·SkillData 등)에서 읽어 넘긴다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Indicator Style", fileName = "IndicatorStyle_")]
    public sealed class IndicatorStyle : ScriptableObject
    {
        [Tooltip("M_Indicator_Ground (BoneBreaker/Indicator/Ground 셰이더). 질감(노이즈·균열)은 머티리얼에서 정한다")]
        [SerializeField] private Material _material;
        [SerializeField] private Color _color = new(0.95f, 0.2f, 0.12f, 1f);

        [Header("투명도")]
        [Tooltip("전체 범위(아직 안 차오른 곳)")]
        [SerializeField, Range(0f, 1f)] private float _areaAlpha = 0.28f;
        [Tooltip("차오른 부분")]
        [SerializeField, Range(0f, 1f)] private float _fillAlpha = 0.45f;
        [Tooltip("테두리")]
        [SerializeField, Range(0f, 1f)] private float _edgeAlpha = 0.85f;
        [Tooltip("차오르는 앞머리 띠")]
        [SerializeField, Range(0f, 1f)] private float _frontAlpha = 0.5f;

        [Header("고정(Locked) 깜빡임")]
        [SerializeField, Range(0f, 1f)] private float _lockedAlphaMin = 0.55f;
        [SerializeField, Range(0f, 1f)] private float _lockedAlphaMax = 0.9f;
        [Tooltip("초당 깜빡임 횟수")]
        [SerializeField, Min(0.1f)] private float _blinkPerSecond = 6f;

        [Header("모양")]
        [Tooltip("테두리 두께(m)")]
        [SerializeField, Min(0f)] private float _edgeWidth = 0.12f;
        [Tooltip("투영 높이(m). 표시 지점 위아래로 이 절반 안에 있는 바닥에만 그린다. 바닥 렌더링 레이어로 거르므로 계단·경사를 덮게 넉넉히 둔다. 층 높이(2m)의 두 배보다 작게 해 아래·위층 바닥에는 묻지 않게 한다")]
        [SerializeField, Min(0.1f)] private float _projectionHeight = 3.6f;

        public Material Material => _material;
        public Color Color => _color;
        public float AreaAlpha => _areaAlpha;
        public float FillAlpha => _fillAlpha;
        public float EdgeAlpha => _edgeAlpha;
        public float FrontAlpha => _frontAlpha;
        public float LockedAlphaMin => _lockedAlphaMin;
        public float LockedAlphaMax => _lockedAlphaMax;
        public float BlinkPerSecond => _blinkPerSecond;
        public float EdgeWidth => _edgeWidth;
        public float ProjectionHeight => _projectionHeight;
    }
}
