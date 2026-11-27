using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 근접 조준 보정 (features/GameFeelTest). 조작 캐릭터의 근접 공격 방향을, 조준 방향에서 MeleeAssistAngle(가안) 안에 있는
/// 가장 알맞은 적 쪽으로 돌려 준다. 쿼터뷰에서 살짝 빗나간 헛스윙을 줄인다.
/// 적은 물리 쿼리 대신 이미 관리 중인 CombatRegistry 목록을 돈다. GameFeelTuning이 씬에 없으면 방향을 그대로 돌려준다.
/// </summary>
public static class MeleeAimAssist
{
    /// <summary>aimDirection(수평)을 보정한 방향. 후보가 없으면 aimDirection 그대로.</summary>
    public static Vector3 Adjust(Vector3 origin, Vector3 aimDirection, float attackRange)
    {
        GameFeelTuningData data = GameFeelTuning.Data;
        aimDirection.y = 0f;
        if (data == null || data.MeleeAssistAngle <= 0f || attackRange <= 0f || aimDirection.sqrMagnitude < 0.0001f)
            return aimDirection;

        float searchRange = attackRange * data.MeleeAssistRangeScale;
        float maxAngle = data.MeleeAssistAngle;
        float bestScore = float.MaxValue;
        Vector3 best = aimDirection;

        IReadOnlyList<ICompanionThreat> threats = CombatRegistry.Threats;
        for (int i = 0; i < threats.Count; i++)
        {
            ICompanionThreat threat = threats[i];
            if (!CombatRegistry.IsNoticed(threat))
                continue;

            Vector3 toTarget = threat.PingTransform.position - origin;
            toTarget.y = 0f;
            float distance = toTarget.magnitude;
            if (distance < 0.01f || distance > searchRange)
                continue;

            float angle = Vector3.Angle(aimDirection, toTarget);
            if (angle > maxAngle)
                continue;

            // 조준에서 덜 벗어나고 가까운 적을 고른다 (두 기준을 같은 무게로)
            float score = angle / maxAngle + distance / searchRange;
            if (score < bestScore)
            {
                bestScore = score;
                best = toTarget / distance;
            }
        }

        return best;
    }
}
