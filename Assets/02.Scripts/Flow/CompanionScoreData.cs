using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 결과 화면 "동료 점수" 계산 수치 (11/28 송재현). 모두 가안이다.
    /// 11/30 변경: 점수(0~100) = 도움률 × 100 + 구출 × 구출 점수 − 쓰러짐 × 쓰러짐 감점.
    /// - 도움률: 적이 동료를 때린 순간 중, 플레이어가 HelpWindow 안에 그 적을 때린 비율.
    ///   동료는 늘 따라오고 쓰러져도 저절로 살아나서 거리·체력으로는 차이가 안 난다. 플레이어가 직접 도왔는지만 본다.
    ///   그 사이 적이 다른 이유로 죽으면(동료가 잡는 등) 세지 않는다. 위험한 순간이 한 번도 없었으면 100%.
    /// - 구출: 도적(Rogue)에게 붙잡힌 동료를 살아 있는 채로 풀어 낸 횟수
    /// - 쓰러짐: 동료가 쓰러진 횟수 (GameEvents.CompanionDowned). 체력이 아니라 횟수라서 되살아난 체력과 상관없다.
    /// CompanionScoreTracker가 읽는다. 에셋: 06.ScriptableObjects/Flow/CompanionScore.asset
    /// </summary>
    [CreateAssetMenu(fileName = "CompanionScore", menuName = "BoneBreaker/Flow/Companion Score")]
    public class CompanionScoreData : ScriptableObject
    {
        [Tooltip("가안. 적이 동료를 때린 뒤 이 시간(초) 안에 플레이어가 그 적을 때리면 도와준 것으로 친다")]
        [Min(0.1f)] public float HelpWindow = 4f;
        [Tooltip("가안. 도적에게 붙잡힌 동료를 한 번 구할 때마다 더하는 점수")]
        [Min(0f)] public float RescueBonus = 5f;
        [Tooltip("가안. 동료가 한 번 쓰러질 때마다 빼는 점수")]
        [Min(0f)] public float DownPenalty = 10f;
    }
}
