using UnityEngine;

/// <summary>
/// 카메라가 잠시 플레이어 대신 다른 대상(예: 마력 구체)을 따라가게 한다. Follow로 옮기고 Release로 돌려놓는다.
/// CameraMove는 Target을 직접 읽고, QuarterViewCamera는 공개된 SetTarget으로 대상을 바꿨다가 조작 중인 캐릭터로 되돌린다.
/// 같은 대상으로 Release할 때만 돌려놓는다 (그 사이 다른 스킬이 대상을 바꿨으면 그쪽이 돌려놓는다).
/// </summary>
public static class CameraFocus
{
    private static Transform _target;

    /// <summary>지금 플레이어 대신 따라갈 대상. 없으면 null.</summary>
    public static Transform Target => _target != null ? _target : null;

    public static void Follow(Transform target)
    {
        if (target == null)
        {
            return;
        }

        _target = target;
        QuarterViewCamera rig = Object.FindFirstObjectByType<QuarterViewCamera>();
        if (rig != null)
        {
            rig.SetTarget(target);
        }
    }

    public static void Release(Transform target)
    {
        if (_target != target)
        {
            return;
        }

        _target = null;
        QuarterViewCamera rig = Object.FindFirstObjectByType<QuarterViewCamera>();
        // 조종 구조에서는 조작하지 않는 캐릭터도 PlayerMovement가 켜져 있으므로 파티가 아는 조종 캐릭터를 먼저 쓴다
        GameObject party = BoneBreaker.PartyControl.Controlled;
        PlayerMovement controlled = party != null ? party.GetComponent<PlayerMovement>() : FindControlled();
        if (rig != null && controlled != null)
        {
            rig.SetTarget(controlled.transform);
        }
    }

    private static PlayerMovement FindControlled()
    {
        foreach (PlayerMovement movement in Object.FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None))
        {
            if (movement.isActiveAndEnabled)
            {
                return movement;
            }
        }

        return null;
    }
}
