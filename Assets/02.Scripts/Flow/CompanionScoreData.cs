using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 결과 화면 "동료 점수" 계산 수치 (11/28 송재현). 모두 가안이다.
    /// 11/30 변경: 점수(0~100) = 지킴률 × 100 + 구출 × 구출 점수 − 쓰러짐 × 쓰러짐 감점.
    /// - 지킴률: 동료가 "살아서 플레이어 곁에 있던" 시간 비율. 동료마다 일정 간격으로 재어 평균 낸다.
    ///   곁 반경 안이면 1, 버림 반경 밖이면 0, 사이는 선형. 쓰러져 있는 동안은 0.
    ///   동료가 맞고 있는 동안(맞은 뒤 위험 시간)은 가중치를 더 줘서, 싸울 때 곁에 있었는지가 크게 반영된다.
    ///   → 끝까지 붙어 지키며 싸우면 100 가까이, 동료를 버리고 다니면 0 가까이.
    /// - 구출: 도적(Rogue)에게 붙잡힌 동료를 살아 있는 채로 풀어 낸 횟수
    /// - 쓰러짐: 동료가 쓰러진 횟수 (GameEvents.CompanionDowned). 쓰러진 시간은 지킴률에서도 빠진다.
    /// CompanionScoreTracker가 읽는다. 에셋: 06.ScriptableObjects/Flow/CompanionScore.asset
    /// </summary>
    [CreateAssetMenu(fileName = "CompanionScore", menuName = "BoneBreaker/Flow/Companion Score")]
    public class CompanionScoreData : ScriptableObject
    {
        [Tooltip("가안. 동료 위치를 재는 간격(초)")]
        [Min(0.05f)] public float SampleInterval = 0.5f;
        [Tooltip("가안. 플레이어와 이 거리(m) 안이면 곁에 있는 것으로 친다")]
        [Min(0f)] public float GuardRadius = 8f;
        [Tooltip("가안. 플레이어와 이 거리(m) 밖이면 버려 둔 것으로 친다 (사이는 선형)")]
        [Min(0f)] public float AbandonRadius = 18f;
        [Tooltip("가안. 동료가 맞은 뒤 이 시간(초) 동안은 위험한 순간으로 본다")]
        [Min(0f)] public float DangerWindow = 3f;
        [Tooltip("가안. 위험한 순간의 가중치 (평소는 1)")]
        [Min(1f)] public float DangerWeight = 4f;
        [Tooltip("가안. 도적에게 붙잡힌 동료를 한 번 구할 때마다 더하는 점수")]
        [Min(0f)] public float RescueBonus = 5f;
        [Tooltip("가안. 동료가 한 번 쓰러질 때마다 빼는 점수 (쓰러진 시간은 지킴률에서도 빠진다)")]
        [Min(0f)] public float DownPenalty = 5f;
    }
}
