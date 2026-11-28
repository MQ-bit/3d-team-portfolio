using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 마우스가 클릭을 받는 HUD 칸(스킬 칸·미니맵) 위에 있는지 (11/28 송재현).
/// 그 칸들이 마우스가 들어오고 나갈 때 알리고, PlayerDeviceInput이 이 동안 좌·우클릭을 공격으로 넘기지 않는다
/// (칸을 눌러 책·전체 지도를 열 때 평타가 나가지 않게). 화면 전체를 덮는 UI(피격 비네트 등)까지 막지 않도록
/// EventSystem.IsPointerOverGameObject 대신 알린 칸만 본다. 꺼지거나 사라진 칸은 저절로 빠진다.
/// </summary>
public static class UIPointerBlock
{
    private static readonly HashSet<Object> Owners = new HashSet<Object>();
    private static readonly List<Object> Gone = new List<Object>();

    /// <summary>마우스가 알린 칸 위에 있는지.</summary>
    public static bool Active
    {
        get
        {
            if (Owners.Count == 0)
            {
                return false;
            }

            // 꺼지지 않고 파괴된 칸(씬 전환)은 빼고 본다
            Gone.Clear();
            foreach (Object owner in Owners)
            {
                if (owner == null)
                {
                    Gone.Add(owner);
                }
            }

            foreach (Object owner in Gone)
            {
                Owners.Remove(owner);
            }

            return Owners.Count > 0;
        }
    }

    public static void Enter(Object owner)
    {
        if (owner != null)
        {
            Owners.Add(owner);
        }
    }

    public static void Exit(Object owner)
    {
        Owners.Remove(owner);
    }
}
