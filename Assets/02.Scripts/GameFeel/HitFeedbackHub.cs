using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 피격 연출(타격 파티클, 데미지 숫자, 깜빡임)의 이벤트 창구. 씬에 하나 둔다 (GameFeel 프리팹).
/// 적을 건드리지 않고 때린 쪽(플레이어·동료)의 CombatEvents.HitLanded를 구독해, 적이 맞은 적중만 Hit으로 다시 알린다.
/// 캐릭터는 중간에 생길 수 있으므로(구출된 동료) 주기적으로 다시 찾아 구독한다. 연출 컴포넌트는 Hit만 구독한다.
/// </summary>
public class HitFeedbackHub : MonoBehaviour
{
    private const float ScanInterval = 0.5f;

    private readonly HashSet<CombatEvents> _subscribed = new();
    private readonly List<CombatEvents> _removed = new();
    private float _nextScanTime;

    /// <summary>적이 피해를 받아들인 적중 (FinalAmount 0 포함).</summary>
    public static event Action<HitReport> Hit;

    private void OnEnable()
    {
        _nextScanTime = 0f;
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextScanTime)
        {
            return;
        }

        _nextScanTime = Time.unscaledTime + ScanInterval;
        Scan();
    }

    private void OnDisable()
    {
        foreach (CombatEvents events in _subscribed)
        {
            if (events != null)
            {
                events.HitLanded -= OnHitLanded;
            }
        }

        _subscribed.Clear();
    }

    // 사라진 캐릭터는 목록에서 빼고, 새 캐릭터는 구독한다
    private void Scan()
    {
        _removed.Clear();
        foreach (CombatEvents events in _subscribed)
        {
            if (events == null)
            {
                _removed.Add(events);
            }
        }

        foreach (CombatEvents events in _removed)
        {
            _subscribed.Remove(events);
        }

        foreach (CombatEvents events in FindObjectsByType<CombatEvents>(FindObjectsSortMode.None))
        {
            if (_subscribed.Add(events))
            {
                events.HitLanded += OnHitLanded;
            }
        }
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
