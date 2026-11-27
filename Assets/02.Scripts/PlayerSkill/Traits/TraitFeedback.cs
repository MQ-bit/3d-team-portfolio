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
    // 위력 불티를 몸 중심에서 캐릭터 쪽으로 내어 띄우는 거리(m, 연출 파라미터)
    private const float SparkSurfaceOffset = 0.45f;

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
        Pulse(host.Owner);
    }

    /// <summary>수정값만 있는 특성(사냥꾼의 연사 등)처럼 TraitHost가 없는 쪽에서 부르는 발밑 펄스.</summary>
    public static void Pulse(GameObject owner)
    {
        if (TryGet(owner, out TraitFeedbackPlayer player))
        {
            player.PlayPulse();
        }
    }

    /// <summary>
    /// B 상태 버프형 (이동 속도·보호 등): 특성이 건 버프를 상태 효과로 건다. 연출은 status(StatusDef)에 연결된 유지 연출을 StatusVfxPresenter가 띄운다.
    /// 출처는 캐릭터 자신이다. seconds가 0이면 Unbuff로 풀 때까지 유지한다. status가 비어 있으면 아무것도 하지 않는다.
    /// </summary>
    public static void Buff(GameObject owner, StatusDef status, float seconds, float intensity = 1f)
    {
        if (owner != null && status != null && owner.TryGetComponent(out IStatusReceiver receiver))
        {
            receiver.Apply(new StatusEffect(status, seconds, owner, 0f, null, DamageKind.Skill, intensity));
        }
    }

    /// <summary>Buff로 건 상태 효과를 푼다.</summary>
    public static void Unbuff(GameObject owner, StatusDef status)
    {
        if (owner != null && status != null && owner.TryGetComponent(out IStatusReceiver receiver))
        {
            receiver.Remove(status, owner);
        }
    }

    /// <summary>G 수치형 (위력): 위력이 오른 공격이 맞은 대상에 작은 불티.</summary>
    public static void Spark(in TraitHost host, in HitReport report)
    {
        if (TryGet(host.Owner, out TraitFeedbackPlayer player))
        {
            // 맞은 적은 하얗게 번쩍여 몸 안의 불티가 묻힌다: 몸 표면 쪽(캐릭터를 향한 쪽)으로 조금 내어 띄운다
            Vector3 center = CenterOf(report);
            Vector3 toOwner = host.Owner.transform.position - center;
            toOwner.y = 0f;
            player.PlaySpark(toOwner.sqrMagnitude > 0.01f ? center + toOwner.normalized * SparkSurfaceOffset : center);
        }
    }

    /// <summary>D 자원 회복: 다시 차오른 구슬 표면에 빛이 비쳐 반들반들 빛난다.</summary>
    public static void Sheen(in TraitHost host, Transform orb)
    {
        if (TryGet(host.Owner, out TraitFeedbackPlayer player))
        {
            player.PlaySheen(orb);
        }
    }

    /// <summary>둔화를 풀어 내는 순간 사방으로 퍼지는 공기 파동.</summary>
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
