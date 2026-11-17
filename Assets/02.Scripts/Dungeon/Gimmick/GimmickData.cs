using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 지형 기믹 수치 (탈출구 문, 막힌 벽). 벽 열기 홀드 시간은 CombatRulesData.WallHoldSeconds를 쓴다.
    /// 기획서에 없는 값은 가안이다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Gimmick Data", fileName = "GimmickData")]
    public class GimmickData : ScriptableObject
    {
        [Header("탈출구 문")]
        [Tooltip("가안. 버티기가 끝난 뒤 문이 다 열리는 데 걸리는 시간 (초). 다 열려야 탈출할 수 있다")]
        [SerializeField] private float _escapeDoorOpenSeconds = 1.5f;
        [Tooltip("가안. 탈출구 레버를 당길 때 F를 누르고 있어야 하는 시간 (초). 0이면 한 번 누르기")]
        [SerializeField] private float _escapeLeverHoldSeconds;

        [Header("막힌 벽")]
        [Tooltip("가안. F 홀드가 끝난 뒤 벽이 바닥으로 다 내려가는 시간 (초). 다 내려가야 길이 열린다")]
        [SerializeField] private float _wallOpenSeconds = 1.2f;

        public float EscapeDoorOpenSeconds => _escapeDoorOpenSeconds;
        public float EscapeLeverHoldSeconds => _escapeLeverHoldSeconds;
        public float WallOpenSeconds => _wallOpenSeconds;
    }
}
