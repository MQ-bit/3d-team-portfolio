using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 결과 화면 "동료 점수" 계산 수치 (11/28 송재현). 모두 가안이다.
    /// 점수(0~100) = 도움 점수 + 생존 점수.
    /// - 도움 점수: 연계 공격 횟수(RunStats.ComboHits, 파티원 둘 이상이 같은 적을 친 적중) ÷ AssistTarget × AssistWeight (최대 AssistWeight)
    /// - 생존 점수: (1 - 피격 비율) × HitWeight. 피격 비율 = 파티 전체가 받은 피해 중 동료가 받은 비율 (동료가 덜 맞을수록 높다)
    /// CompanionScoreTracker가 읽는다. 에셋: 06.ScriptableObjects/Flow/CompanionScore.asset
    /// </summary>
    [CreateAssetMenu(fileName = "CompanionScore", menuName = "BoneBreaker/Flow/Companion Score")]
    public class CompanionScoreData : ScriptableObject
    {
        [Tooltip("가안. 도움(연계 공격)이 이만큼이면 도움 점수 만점")]
        [Min(1)] public int AssistTarget = 60;
        [Tooltip("가안. 도움 점수 만점")]
        [Min(0f)] public float AssistWeight = 60f;
        [Tooltip("가안. 생존 점수 만점 (동료 피격 비율 0%일 때)")]
        [Min(0f)] public float HitWeight = 40f;
    }
}
