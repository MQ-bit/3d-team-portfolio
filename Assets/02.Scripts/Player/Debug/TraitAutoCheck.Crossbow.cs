#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 쌍석궁 패시브·회피 특성의 자동 점검. 광전사 점검(TraitAutoCheck.cs)과 같은 도구를 쓴다.
/// 평타·Q·E·R 적중은 입력을 흉내 내지 않고 표적에 ICombatEvents.Deal로 직접 넣는다. 증오는 HitLanded를 받아 쌓이므로 실제 적중과 같은 길을 탄다.
/// 단 볼트가 곱하는 평타 증오 배율(RogueHatred.DamageMultiplier)은 볼트 코드에 있어 이 점검의 피해에는 들어가지 않는다.
/// 끓어오르는 증오가 대상으로 삼는 슬롯(Q·E·R)은 기획 문구 그대로 점검 쪽에도 적어 두었다.
/// </summary>
public static partial class TraitAutoCheck
{
    private const string PursuitName = "Trait_CB_Passive_Pursuit";
    private const string BoilingName = "Trait_CB_Passive_Boiling";
    private const float DamageTolerance = 0.05f;

    private static readonly SkillSlot[] BoilingSlots = { SkillSlot.Q, SkillSlot.E, SkillSlot.R };
    private static readonly SkillSlot[] NotBoilingSlots = { SkillSlot.Basic, SkillSlot.Heavy };

    private static IEnumerator RunCrossbow(TraitTestOverlay overlay, GameObject cb, List<string> lines)
    {
        ITraitRunner runner = cb.GetComponent<ITraitRunner>();
        cb.TryGetComponent(out RogueHatred hatred);
        cb.TryGetComponent(out PlayerMovement movement);
        cb.TryGetComponent(out Health health);
        ICombatEvents combat = cb.GetComponent<ICombatEvents>();
        if (runner == null || hatred == null || movement == null || health == null || combat == null)
        {
            lines.Add("점검 불가: 쌍석궁에 TraitRunner·RogueHatred·PlayerMovement·Health·CombatEvents가 필요하다 (Rogue.prefab에 TraitRunner가 있는지 확인)");
            yield break;
        }

        var was = new Dictionary<TraitData, bool>();
        foreach (TraitData trait in overlay.AllTraits)
        {
            was[trait] = TraitTestOverlay.IsActive(runner, trait);
            TraitDebugPanel.SetTrait(runner, trait, false);
        }

        overlay.RespawnDummies(cb);
        yield return new WaitForFixedUpdate();
        Health target = overlay.Dummies.Count > 0 ? overlay.Dummies[0].GetComponent<Health>() : null;
        if (target == null)
        {
            lines.Add("점검 불가: 표적을 세우지 못했다");
            yield break;
        }

        yield return CheckPursuit(overlay, runner, hatred, movement, combat, cb, target, lines);
        yield return CheckBoiling(overlay, runner, hatred, combat, cb, target, lines);
        CheckCrossbowBasicTraits(overlay, runner, hatred, combat, cb, target, lines);
        CheckCrossbowDodgeTraits(overlay, runner, combat, cb, target, lines);

        foreach (KeyValuePair<TraitData, bool> entry in was)
        {
            TraitDebugPanel.SetTrait(runner, entry.Key, entry.Value);
        }

        Call(hatred, "SetStacks", lines, 0);
        lines.Add($"점검 끝: PASS {_pass} / FAIL {_fail}  (켜 둔 특성은 처음 상태로 돌렸다)");
    }

    private static void CheckCrossbowBasicTraits(TraitTestOverlay overlay, ITraitRunner runner, RogueHatred hatred,
                                               ICombatEvents combat, GameObject cb, Health target, List<string> lines)
    {
        RogueAttack attack = cb.GetComponent<RogueAttack>();
        TraitData longRange = overlay.Find("Trait_CB_Basic_LongRangeVolley");
        TraitData hunter = overlay.Find("Trait_CB_Basic_HuntersVolley");
        if (attack == null || longRange == null || hunter == null)
        {
            Report(lines, false, "쌍석궁 평타 특성", "특성 에셋 또는 RogueAttack이 없다");
            return;
        }

        Call(hatred, "SetStacks", lines, 0);
        float range = attack.BasicRange;
        float interval = attack.BasicInterval;
        TraitDebugPanel.SetTrait(runner, longRange, true);
        float normalRange = attack.BasicRange;
        BuildHatred(hatred, combat, cb, target, hatred.MaxStacks, lines);
        float maxRange = attack.BasicRange;
        Call(hatred, "SetStacks", lines, 0);
        Report(lines, Mathf.Approximately(normalRange, range * 1.15f) && Mathf.Approximately(maxRange, range * 1.25f) &&
            Mathf.Approximately(attack.BasicRange, normalRange), "장거리 연사",
            $"평타 사거리 {range:F2} → {normalRange:F2}m · 증오 최대 {maxRange:F2}m");

        TraitDebugPanel.SetTrait(runner, hunter, true);
        float accelerated = attack.BasicInterval;
        Report(lines, Mathf.Approximately(accelerated, interval * 0.88f), "사냥꾼의 연사",
            $"평타 발사 간격 {interval:F3} → {accelerated:F3}초");

        TraitDebugPanel.SetTrait(runner, hunter, false);
        TraitDebugPanel.SetTrait(runner, longRange, false);
        Report(lines, Mathf.Approximately(attack.BasicRange, range) && Mathf.Approximately(attack.BasicInterval, interval),
            "쌍석궁 평타 특성 해제", "기본 사거리와 발사 간격으로 돌아간다");
    }

    private static void CheckCrossbowDodgeTraits(TraitTestOverlay overlay, ITraitRunner runner, ICombatEvents combat,
                                               GameObject cb, Health target, List<string> lines)
    {
        SkillCooldowns cooldowns = cb.GetComponent<SkillCooldowns>();
        TraitData rapid = overlay.Find("Trait_CB_Dodge_RapidBolt");
        TraitData finishing = overlay.Find("Trait_CB_Dodge_FinishingShot");
        if (cooldowns == null || rapid == null || finishing == null)
        {
            Report(lines, false, "쌍석궁 회피 특성", "특성 에셋 또는 SkillCooldowns가 없다");
            return;
        }

        bool wasForced = DebugManager.ForceCooldown;
        DebugManager.SetForceCooldown(true);
        try
        {
            cooldowns.ResetCooldown(SkillSlot.Q);
            cooldowns.ResetCooldown(SkillSlot.Dodge);
            TraitDebugPanel.SetTrait(runner, rapid, true);
            var cast = new SkillCastContext(cb, SkillSlot.Dodge, null, cb.transform.position, 1,
                AttackIds.Next(), 1f, StatSnapshot.Empty, runner.GetActiveTraits(SkillSlot.Dodge));
            combat.RaiseCastEnded(cast); // Q가 준비된 상태는 발동 간격을 소모하지 않는다
            cooldowns.StartCooldown(SkillSlot.Q);
            float before = cooldowns.GetRemaining(SkillSlot.Q);
            combat.RaiseCastEnded(cast);
            float after = cooldowns.GetRemaining(SkillSlot.Q);
            Report(lines, before > 0f && Mathf.Approximately(after, Mathf.Max(0f, before - 1.5f)),
                "연발 볼트", $"도약 완료 이벤트 후 Q 쿨타임 {before:F2} → {after:F2}초");

            cooldowns.ResetCooldown(SkillSlot.Q);
            cooldowns.StartCooldown(SkillSlot.Q);
            before = cooldowns.GetRemaining(SkillSlot.Q);
            combat.RaiseCastEnded(cast);
            Report(lines, before > 0f && Mathf.Approximately(before, cooldowns.GetRemaining(SkillSlot.Q)),
                "연발 볼트 발동 간격", "즉시 다음 도약 완료 이벤트에서는 Q 쿨타임이 줄지 않는다");

            TraitDebugPanel.SetTrait(runner, finishing, true);
            cooldowns.StartCooldown(SkillSlot.Dodge);
            before = cooldowns.GetRemaining(SkillSlot.Dodge);
            var info = new DamageInfo(target.Current * 2f, cb, Team.Player, target.transform.position,
                DamageKind.Skill, SkillSlot.Q, AttackIds.Next(), AttackIds.Next());
            DamageResult result = combat.Deal(target.GetComponent<IDamageable>(), in info);
            Report(lines, before > 0f && result.IsKilled && cooldowns.GetRemaining(SkillSlot.Dodge) <= 0f,
                "마무리 사격", "Q로 표적을 처치하면 도약 쿨타임이 초기화된다");
        }
        finally
        {
            TraitDebugPanel.SetTrait(runner, rapid, false);
            TraitDebugPanel.SetTrait(runner, finishing, false);
            cooldowns.ResetCooldown(SkillSlot.Q);
            cooldowns.ResetCooldown(SkillSlot.Dodge);
            DebugManager.SetForceCooldown(wasForced);
        }
    }

    // 슬롯 하나의 적중을 표적에 넣고 실제로 깎인 체력을 돌려준다
    private static float HitAs(ICombatEvents combat, GameObject attacker, Health target, SkillSlot slot)
    {
        DamageKind kind = slot == SkillSlot.Basic ? DamageKind.Basic : slot == SkillSlot.Heavy ? DamageKind.Heavy : DamageKind.Skill;
        float before = target.Current;
        var info = new DamageInfo(TestDamage, attacker, Team.Player, target.transform.position, kind, slot, AttackIds.Next(), AttackIds.Next());
        combat.Deal(target.GetComponent<IDamageable>(), in info);
        return before - target.Current;
    }

    // 증오를 처음부터 count 중첩까지 평타 적중으로 쌓는다 (평타 한 번에 1중첩)
    private static void BuildHatred(RogueHatred hatred, ICombatEvents combat, GameObject cb, Health target, int count, List<string> lines)
    {
        Call(hatred, "SetStacks", lines, 0);
        for (int i = 0; i < count + 2 && hatred.Stacks < count; i++)
        {
            HitAs(combat, cb, target, SkillSlot.Basic);
        }
    }

    // 추격자의 증오: 중첩당 이동 증가가 에셋 값으로 바뀌고, 켜고 끌 때 이미 쌓인 중첩에도 바로 적용되며, 중첩이 사라지면 배율이 풀린다
    private static IEnumerator CheckPursuit(TraitTestOverlay overlay, ITraitRunner runner, RogueHatred hatred, PlayerMovement movement,
                                            ICombatEvents combat, GameObject cb, Health target, List<string> lines)
    {
        TraitData trait = overlay.Find(PursuitName);
        if (trait == null || !(trait.Behaviour is PursuitHatredTrait pursuit))
        {
            Report(lines, false, "추격자의 증오", "특성 에셋을 찾지 못했다");
            yield break;
        }

        float perStack = pursuit.MoveBonusPerStack;
        BuildHatred(hatred, combat, cb, target, hatred.MaxStacks, lines);
        yield return null;
        float baseScale = movement.SpeedScale;
        float baseExpected = 1f + hatred.MaxStacks * hatred.MoveBonusPerStack;
        Report(lines, hatred.IsMaxed && Mathf.Abs(baseScale - baseExpected) < 0.001f, "추격자의 증오 전",
            $"증오 {hatred.Stacks}/{hatred.MaxStacks}에서 이동 배율 x{baseScale:F3} (기본 중첩당 +{hatred.MoveBonusPerStack * 100f:F1}%)");

        TraitDebugPanel.SetTrait(runner, trait, true);
        yield return null;
        float expected = 1f + hatred.MaxStacks * perStack;
        Report(lines, Mathf.Abs(movement.SpeedScale - expected) < 0.001f && hatred.Stacks == hatred.MaxStacks, "추격자의 증오",
            $"특성을 켜자 이동 배율 x{baseScale:F3} → x{movement.SpeedScale:F3} (기대 x{expected:F3}, 중첩당 +{perStack * 100f:F1}%)");

        TraitDebugPanel.SetTrait(runner, trait, false);
        yield return null;
        Report(lines, Mathf.Abs(movement.SpeedScale - baseScale) < 0.001f, "추격자의 증오 해제",
            $"특성을 끄자 이동 배율 x{movement.SpeedScale:F3} (기대 x{baseScale:F3})");

        TraitDebugPanel.SetTrait(runner, trait, true);
        Call(hatred, "SetStacks", lines, 0);
        yield return null;
        Report(lines, Mathf.Abs(movement.SpeedScale - 1f) < 0.001f, "추격자의 증오 초기화", $"중첩이 사라지면 이동 배율 x{movement.SpeedScale:F3} (기대 x1.000)");
        TraitDebugPanel.SetTrait(runner, trait, false);
    }

    // 끓어오르는 증오: 최대 중첩일 때만, Q·E·R 적중에만 추가 타격이 붙는다. 평타·우클릭은 그대로이고, 중첩이 사라지거나 특성을 끄면 사라진다
    private static IEnumerator CheckBoiling(TraitTestOverlay overlay, ITraitRunner runner, RogueHatred hatred, ICombatEvents combat,
                                            GameObject cb, Health target, List<string> lines)
    {
        TraitData trait = overlay.Find(BoilingName);
        if (trait == null || trait.Behaviour is not BonusDamageAtMaxHatredTrait boiling)
        {
            Report(lines, false, "끓어오르는 증오", "특성 에셋을 찾지 못했다");
            yield break;
        }

        TraitDebugPanel.SetTrait(runner, trait, true);
        float expected = TestDamage * (1f + boiling.BonusRatio);

        BuildHatred(hatred, combat, cb, target, hatred.MaxStacks - 1, lines);
        float below = HitAs(combat, cb, target, SkillSlot.Q);
        Report(lines, !hatred.IsMaxed && Mathf.Abs(below - TestDamage) < DamageTolerance, "끓어오르는 증오 (최대 전)",
            $"증오 {hatred.Stacks}/{hatred.MaxStacks}에서 Q 적중 {below:F1} (추가 타격 없음 기대 {TestDamage:F1})");

        BuildHatred(hatred, combat, cb, target, hatred.MaxStacks, lines);
        foreach (SkillSlot slot in BoilingSlots)
        {
            float damage = HitAs(combat, cb, target, slot);
            Report(lines, Mathf.Abs(damage - expected) < DamageTolerance, $"끓어오르는 증오 ({slot})",
                $"최대 중첩 {slot} 적중 {damage:F1} (기대 {expected:F1} = +{boiling.BonusRatio * 100f:F0}%)");
        }

        foreach (SkillSlot slot in NotBoilingSlots)
        {
            float damage = HitAs(combat, cb, target, slot);
            Report(lines, Mathf.Abs(damage - TestDamage) < DamageTolerance, $"끓어오르는 증오 ({slot} 제외)",
                $"최대 중첩 {slot} 적중 {damage:F1} (추가 타격 없음 기대 {TestDamage:F1})");
        }

        // Q·E·R 적중은 증오 초기화 시간을 새로 세지 않으므로 마지막 평타·우클릭 적중 뒤 시간이 지나면 중첩이 사라진다
        float start = Time.time;
        yield return WaitUntil(() => hatred.Stacks == 0, WaitLimit + 2f);
        float after = HitAs(combat, cb, target, SkillSlot.Q);
        Report(lines, hatred.Stacks == 0 && Mathf.Abs(after - TestDamage) < DamageTolerance, "끓어오르는 증오 해제",
            $"마지막 적중 {Time.time - start:F1}초 뒤 증오 {hatred.Stacks}, Q 적중 {after:F1} (기대 {TestDamage:F1})");

        BuildHatred(hatred, combat, cb, target, hatred.MaxStacks, lines);
        TraitDebugPanel.SetTrait(runner, trait, false);
        float off = HitAs(combat, cb, target, SkillSlot.Q);
        Report(lines, Mathf.Abs(off - TestDamage) < DamageTolerance, "끓어오르는 증오 끔",
            $"특성을 끈 뒤 최대 중첩 Q 적중 {off:F1} (기대 {TestDamage:F1})");
    }
}
#endif
