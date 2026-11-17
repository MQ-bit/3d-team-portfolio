using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// Brute 돌진에 맞아 넘어지면서 밀려날 때(PlayerMovement.Displace) 아군이 같이 밀리는 규칙. 수치는 아직 가안이다.
    /// - 연쇄: 밀리던 캐릭터가 아군 몸에 막히면 남은 거리의 일부만큼 그 아군도 같은 방향으로 민다.
    /// - 주변: 맞은 캐릭터 주변 반경 안의 아군은 맞은 캐릭터에서 바깥쪽으로 짧게 밀린다.
    /// 아군은 한 번의 돌진에서 한 번만 밀리고, 경로에서 부딪힌 쪽(연쇄)이 우선한다. 비어 있으면 아군은 밀리지 않는다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Displace Rules", fileName = "DisplaceRules")]
    public class DisplaceRulesData : ScriptableObject
    {
        [Tooltip("아군에게 막혔을 때 그 아군에게 넘기는 거리 비율. 막힌 뒤 남은 거리에 곱한다 (가안). 0이면 연쇄 없음")]
        [SerializeField, Range(0f, 1f)] private float _chainRatio;

        [Tooltip("넘길 거리가 이 값(m)보다 짧으면 더 밀지 않는다. 연쇄가 끝없이 이어지지 않게 하는 하한 (가안)")]
        [SerializeField, Min(0f)] private float _minChainDistance;

        [Tooltip("맞은 캐릭터 주변에서 아군이 같이 밀리는 반경(m) (가안). 0이면 주변 밀림 없음")]
        [SerializeField, Min(0f)] private float _nearRadius;

        [Tooltip("주변 아군이 밀리는 거리 비율. 처음 밀린 거리에 곱한다 (가안)")]
        [SerializeField, Range(0f, 1f)] private float _nearRatio;

        [Tooltip("경로에서 부딪혀 연쇄로 밀리는 아군이 넘어지는 시간(초) (가안). 0이면 넘어짐 없이 밀림만. 조종 중인 캐릭터와 주변 밀림(반경)으로 밀리는 아군은 넘어지지 않는다")]
        [SerializeField, Min(0f)] private float _chainKnockdownSeconds;

        [Tooltip("이 반경(m) 안의 주변 아군은 밀리면서 넘어진다 (가안). 밀림 반경보다 좁게 둔다. 0이면 주변 아군은 넘어지지 않는다")]
        [SerializeField, Min(0f)] private float _nearKnockdownRadius;

        [Tooltip("주변 아군이 넘어지는 시간(초) (가안). 맞은 캐릭터와 연쇄 아군보다 짧게 둔다. 조종 중인 캐릭터는 넘어지지 않는다")]
        [SerializeField, Min(0f)] private float _nearKnockdownSeconds;

        public float ChainRatio => _chainRatio;
        public float NearKnockdownRadius => _nearKnockdownRadius;
        public float NearKnockdownSeconds => _nearKnockdownSeconds;
        public float ChainKnockdownSeconds => _chainKnockdownSeconds;
        public float MinChainDistance => _minChainDistance;
        public float NearRadius => _nearRadius;
        public float NearRatio => _nearRatio;
    }
}
