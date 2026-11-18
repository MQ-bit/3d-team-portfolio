using UnityEngine;

/// <summary>방향이 있는 스킬이 시전할 때 조준 지점 쪽으로 몸을 돌린다.</summary>
public static class SkillFacing
{
    // 이보다 가까운 조준 지점은 방향이 불안정해 지금 방향을 유지한다
    private const float MinSqrDistance = 0.01f;

    /// <summary>origin에서 aimPoint 쪽(수평)으로 돌고, holdSeconds 동안 그 방향을 유지한다. aim이 없으면 아무것도 하지 않는다.</summary>
    public static void FaceAim(PlayerAim aim, Vector3 origin, Vector3 aimPoint, float holdSeconds)
    {
        if (aim == null)
        {
            return;
        }

        Vector3 direction = aimPoint - origin;
        direction.y = 0f;
        if (direction.sqrMagnitude < MinSqrDistance)
        {
            return;
        }

        aim.Face(direction);
        aim.Hold(holdSeconds);
    }
}
