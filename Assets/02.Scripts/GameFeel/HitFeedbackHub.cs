using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 피격 연출(타격 파티클, 데미지 숫자, 깜빡임)의 이벤트 창구. 씬에 하나 둔다 (GameFeel 프리팹).
/// 적을 건드리지 않고 때린 쪽(플레이어·동료)의 CombatEvents.HitLanded를 구독해, 적이 맞은 적중만 Hit으로 다시 알린다.
/// 중간에 생기는 캐릭터(구출된 동료)도 잡도록 개별 캐릭터 대신 CombatEvents.AnyHitLanded를 구독한다. 연출 컴포넌트는 Hit만 구독한다.
/// </summary>
public class HitFeedbackHub : MonoBehaviour
{
    /// <summary>적이 피해를 받아들인 적중 (FinalAmount 0 포함).</summary>
    public static event Action<HitReport> Hit;

    private void OnEnable()
    {
        CombatEvents.AnyHitLanded += OnHitLanded;
    }

    private void OnDisable()
    {
        CombatEvents.AnyHitLanded -= OnHitLanded;
    }

    private static void OnHitLanded(HitReport report)
    {
        if (report.Target == null || report.Target.Team != Team.Enemy)
        {
            return;
        }

        Hit?.Invoke(report);
    }
}
