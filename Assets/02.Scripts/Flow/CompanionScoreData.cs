using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 결과 화면 "동료 점수" 계산 수치 (11/28 송재현). 모두 가안이다.
    /// 11/29 변경: 점수(0~100) = 기본 점수 + 구출 횟수 × 구출 점수 − 동료가 쓰러진 횟수 × 쓰러짐 감점.
    /// - 구출: 도적(Rogue)에게 붙잡힌 동료를 살아 있는 채로 풀어 낸 횟수 (붙잡힘 상태가 풀릴 때)
    /// - 쓰러짐: 동료가 쓰러진 횟수 (GameEvents.CompanionDowned)
    /// CompanionScoreTracker가 읽는다. 에셋: 06.ScriptableObjects/Flow/CompanionScore.asset
    /// </summary>
    [CreateAssetMenu(fileName = "CompanionScore", menuName = "BoneBreaker/Flow/Companion Score")]
    public class CompanionScoreData : ScriptableObject
    {
        [Tooltip("가안. 구출·쓰러짐이 없을 때의 점수")]
        [Range(0f, 100f)] public float BaseScore = 70f;
        [Tooltip("가안. 도적에게 붙잡힌 동료를 한 번 구할 때마다 더하는 점수")]
        [Min(0f)] public float RescueBonus = 10f;
        [Tooltip("가안. 동료가 한 번 쓰러질 때마다 빼는 점수")]
        [Min(0f)] public float DownPenalty = 15f;
    }
}
