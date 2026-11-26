using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 특성 연출 진입점. 특성 코드가 효과를 낸 바로 그 자리에서 한 줄로 부른다 (효과·판정은 바꾸지 않는다).
/// 캐릭터에 TraitFeedbackPlayer가 없으면 아무것도 하지 않는다 (동료·더미 등).
/// 대기시간을 줄이거나 초기화한 특성은 SkillBoosted로도 알려, HUD가 그 스킬 칸을 반짝이게 한다.
/// </summary>
public static class TraitFeedback
{
    /// <summary>특성이 이 캐릭터의 이 슬롯 대기시간을 줄이거나 초기화했다 (HUD 스킬 칸 반짝임).</summary>
    public static event Action<GameObject, SkillSlot> SkillBoosted;

    /// <summary>A 발동형 강화: 강화가 터진 적중 지점에 섬광.</summary>
    public static void Proc(in TraitHost host, Vector3 point)
    {
        Proc(host.Owner, point);
    }

    /// <summary>적중 보고의 대상 몸통 중심에 섬광 (대상이 사라졌으면 판정 지점).</summary>
    public static void Proc(in TraitHost host, in HitReport report)
    {
        Proc(host.Owner, CenterOf(report));
    }

    public static void Proc(GameObject owner, Vector3 point)
    {
        if (TryGet(owner, out TraitFeedbackPlayer player))
        {
            player.PlayProc(point);
        }
    }

    /// <summary>C 회복·흡혈형: source(맞은 적)에서 캐릭터로 빛 줄기를 끌어오고 몸에서 회복 기운이 피어오른다.</summary>
    public static void Heal(in TraitHost host, Vector3? source)
    {
        if (TryGet(host.Owner, out TraitFeedbackPlayer player))
        {
            player.PlayHeal(source);
        }
    }

    public static void Heal(in TraitHost host, in HitReport report)
    {
        Heal(host, CenterOf(report));
    }

    /// <summary>적중 대상의 몸통 중심. 대상이 이미 사라졌으면 판정 지점을 쓴다.</summary>
    public static Vector3 CenterOf(in HitReport report)
    {
        return report.Target is Component component && component != null ? SkillTargeting.GetCenter(report.Target) : report.Info.HitPoint;
    }

    /// <summary>D 자원·대기시간 변동형: 발밑 펄스와 HUD 스킬 칸 반짝임.</summary>
    public static void Boost(in TraitHost host, SkillSlot slot)
    {
        Pulse(host);
        if (host.Owner != null)
        {
            SkillBoosted?.Invoke(host.Owner, slot);
        }
    }

    /// <summary>스킬 칸이 따로 없는 변화(유지 시간 연장, 중첩 획득 등): 발밑 펄스만.</summary>
    public static void Pulse(in TraitHost host)
    {
        if (TryGet(host.Owner, out TraitFeedbackPlayer player))
        {
            player.PlayPulse();
        }
    }

    /// <summary>B 상태 버프형 (이동 속도): 발밑 반딧불이 오라의 세기 0~1. 0이면 꺼진다. source는 특성마다 다른 키.</summary>
    public static void SpeedAura(GameObject owner, object source, float intensity)
    {
        if (TryGet(owner, out TraitFeedbackPlayer player))
        {
            player.SetSpeedAura(source, intensity);
        }
    }

    /// <summary>B 상태 버프형 (보호): 몸이 서서히 흑철로 변하기 시작한다 (회피 시작). 끝나는 시각은 Harden이 정한다.</summary>
    public static void HardenBegin(in TraitHost host)
    {
        if (TryGet(host.Owner, out TraitFeedbackPlayer player))
        {
            player.BeginHarden();
        }
    }

    /// <summary>B 상태 버프형 (보호): 지금부터 seconds 동안 흑철을 유지한 뒤 원래대로 돌아간다 (재질만 바꾼다).</summary>
    public static void Harden(in TraitHost host, float seconds)
    {
        if (TryGet(host.Owner, out TraitFeedbackPlayer player))
        {
            player.PlayHarden(seconds);
        }
    }

    /// <summary>B 상태 버프형 (해제): 둔화가 풀리는 순간 사방으로 퍼지는 공기 파동.</summary>
    public static void Whirl(in TraitHost host)
    {
        if (TryGet(host.Owner, out TraitFeedbackPlayer player))
        {
            player.PlayWhirl();
        }
    }

    private static bool TryGet(GameObject owner, out TraitFeedbackPlayer player)
    {
        player = null;
        return owner != null && owner.TryGetComponent(out player);
    }
}
