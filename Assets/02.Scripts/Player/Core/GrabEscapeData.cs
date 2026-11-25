using UnityEngine;

/// <summary>
/// 붙잡힘 연타 탈출 수치 (JU42, 11/25). 한 번 누를 때 차는 양은 Rogue 데이터의 EscapeMashCount로 정한다 (1 / EscapeMashCount).
/// 게이지는 누르지 않으면 초마다 DecayPerSecond만큼 줄어서, 빨리 연타할수록 빨리 풀린다.
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Grab Escape Data", fileName = "GrabEscapeData")]
public class GrabEscapeData : ScriptableObject
{
    [Tooltip("가안. 게이지(0~1)가 초마다 줄어드는 양. 0이면 줄지 않는다 (EscapeMashCount번 누르면 풀린다)")]
    [Min(0f)] public float DecayPerSecond = 0.25f;

    [Tooltip("가안. 풀려난 뒤 대시·공격·이동을 막는 시간(초). 탈출 모션이 끝나기 전 연타가 대시로 나가지 않게 한다")]
    [Min(0f)] public float RecoverSeconds = 0.6f;

    [Tooltip("풀려날 때 트는 탈출 모션 (Dodge_Backward). 비우면 모션 없이 막는 시간만 둔다")]
    public AnimationClip EscapeClip;
}
