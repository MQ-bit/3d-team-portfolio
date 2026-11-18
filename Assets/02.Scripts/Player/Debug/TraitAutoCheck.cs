#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 테스트 전용(에디터에서만 동작): 조종 캐릭터 직업의 특성을 차례로 시험해 PASS/FAIL을 적는다. TraitTestOverlay의 F8이 시작한다.
/// 이 파일은 광전사 6개, 쌍석궁 2개는 TraitAutoCheck.Crossbow.cs. 직업은 RogueHatred가 있으면 쌍석궁, 아니면 광전사로 가른다.
/// 평타·우클릭·회피는 입력을 흉내 내지 않고 광전사의 실제 판정·회피 함수를 직접 불러 표적(Health)에 닿게 한다.
/// 기댓값(+1m, +30%, +20%, x1.08, x0.7, 충전 회복 시간)은 특성 에셋에서 읽으므로 수치를 바꿔도 점검이 따라간다.
/// 끝나면 켜 둔 특성을 처음 상태로 돌린다. 시간이 걸리는 시험(4초 해제, 2초 만료, 충전 회복)은 실시간으로 기다린다.
/// </summary>
public static partial class TraitAutoCheck
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const float TestDamage = 10f;
    private const float Tolerance = 0.02f;
    private const float WaitLimit = 6f;
    private const float MotionStartLimit = 0.5f;

    private static int _pass;
    private static int _fail;
    private static GameObject _bz;      // 점검 대상과 시작 위치: 회피를 시험할 때마다 시작 위치로 되돌린다 (뒤로 구르다 벽에 막히지 않게)
    private static Vector3 _origin;

    public static IEnumerator Run(TraitTestOverlay overlay, GameObject bz, List<string> lines)
    {
        lines.Clear();
        _pass = 0;
        _fail = 0;
        _bz = bz;
        _origin = bz.transform.position;

        if (bz.TryGetComponent(out RogueHatred _))
        {
            yield return RunCrossbow(overlay, bz, lines);
            yield break;
        }

        ITraitRunner runner = bz.GetComponent<ITraitRunner>();
        bz.TryGetComponent(out BerserkerAttack attack);
        bz.TryGetComponent(out BerserkerFury fury);
        bz.TryGetComponent(out PlayerDodge dodge);
        bz.TryGetComponent(out PlayerMovement movement);
        bz.TryGetComponent(out PlayerAnimator animator);
        bz.TryGetComponent(out Health health);
        bz.TryGetComponent(out SkillCooldowns cooldowns);
        if (runner == null || attack == null || fury == null || dodge == null || movement == null || animator == null || health == null || cooldowns == null)
        {
            lines.Add("점검 불가: 조종 캐릭터가 광전사·쌍석궁이 아니다 (광전사는 TraitRunner·BerserkerAttack·BerserkerFury·PlayerDodge·SkillCooldowns 필요). Tab으로 광전사나 쌍석궁으로 바꾼 뒤 F8");
            yield break;
        }

        // 쿨타임·충전은 DebugManager가 꺼 두는 것이 기본이라(끄면 쿨타임 없이 계속 쓴다), 점검하는 동안만 켠다
        bool wasForced = DebugManager.ForceCooldown;
        DebugManager.SetForceCooldown(true);

        // 처음 켜져 있던 특성을 기억해 두고 모두 끈 상태에서 시작한다
        var was = new Dictionary<TraitData, bool>();
        foreach (TraitData trait in overlay.AllTraits)
        {
            was[trait] = TraitTestOverlay.IsActive(runner, trait);
            TraitDebugPanel.SetTrait(runner, trait, false);
        }

        overlay.RespawnDummies(bz);
        yield return new WaitForFixedUpdate();
        Health d0 = overlay.Dummies.Count > 0 ? overlay.Dummies[0].GetComponent<Health>() : null;
        if (d0 == null)
        {
            DebugManager.SetForceCooldown(wasForced);
            lines.Add("점검 불가: 표적을 세우지 못했다");
            yield break;
        }

        FaceAim(bz);

        yield return CheckHeavyCooldownLink(attack, cooldowns, lines);
        yield return CheckShatteredGround(overlay, runner, attack, lines);
        yield return CheckFuriousBlow(overlay, runner, attack, d0, lines);
        yield return CheckShotOfFury(overlay, runner, attack, fury, d0, lines);
        yield return CheckNoEscape(overlay, runner, attack, fury, movement, lines);
        yield return CheckSkillBlocksDodge(dodge, animator, bz, lines);
        yield return CheckDodgeInvulnerability(dodge, animator, health, bz, lines);
        yield return CheckAcrobat(overlay, runner, dodge, animator, cooldowns, lines);
        yield return CheckToughAsNails(overlay, runner, dodge, animator, health, bz, lines);

        foreach (KeyValuePair<TraitData, bool> entry in was)
        {
            TraitDebugPanel.SetTrait(runner, entry.Key, entry.Value);
        }

        ReturnToOrigin();
        health.Heal(health.Max);
        DebugManager.SetForceCooldown(wasForced);
        lines.Add($"점검 끝: PASS {_pass} / FAIL {_fail}  (켜 둔 특성은 처음 상태로 돌렸다)");
    }

    private static void FaceAim(GameObject bz)
    {
        if (!bz.TryGetComponent(out PlayerAim aim))
        {
            return;
        }

        Vector3 direction = aim.AttackDirection;
        direction.y = 0f;
        if (direction.sqrMagnitude > 0.0001f)
        {
            bz.transform.rotation = Quaternion.LookRotation(direction.normalized);
        }
    }

    private static void Report(List<string> lines, bool ok, string name, string detail)
    {
        _pass += ok ? 1 : 0;
        _fail += ok ? 0 : 1;
        lines.Add($"{(ok ? "PASS" : "FAIL")}  {name}: {detail}");
    }

    // 비공개 함수를 이름으로 부른다. 못 찾거나 예외가 나면 FAIL 한 줄을 남기고 false
    private static bool Call(object target, string method, List<string> lines, params object[] args)
    {
        MethodInfo info = target.GetType().GetMethod(method, Any);
        if (info == null)
        {
            Report(lines, false, "점검 도구", $"{target.GetType().Name}.{method}를 찾지 못했다 (이름이 바뀌었나?)");
            return false;
        }

        try
        {
            info.Invoke(target, args);
            return true;
        }
        catch (Exception exception)
        {
            Report(lines, false, "점검 도구", $"{target.GetType().Name}.{method} 호출 중 예외: {exception.InnerException?.Message ?? exception.Message}");
            return false;
        }
    }

    private static float DamageOf(Health target, object owner, string method, List<string> lines)
    {
        float before = target.Current;
        Call(owner, method, lines);
        return before - target.Current;
    }

    private static IEnumerator WaitUntil(Func<bool> condition, float timeout)
    {
        float end = Time.time + timeout;
        while (!condition() && Time.time < end)
        {
            yield return null;
        }
    }

    // 우클릭 쿨타임이 ISkillCooldowns(Heavy 슬롯)에 연결됐는지: 시전을 시작하면 HUD가 읽는 값(충전·남은 시간)이 바뀐다
    private static IEnumerator CheckHeavyCooldownLink(BerserkerAttack attack, SkillCooldowns cooldowns, List<string> lines)
    {
        cooldowns.ResetCooldown(SkillSlot.Heavy);
        int before = cooldowns.GetCharges(SkillSlot.Heavy);
        Call(attack, "StartHeavy", lines);
        float remaining = cooldowns.GetRemaining(SkillSlot.Heavy);
        float duration = cooldowns.GetDuration(SkillSlot.Heavy);
        int after = cooldowns.GetCharges(SkillSlot.Heavy);
        Report(lines, duration > 0f && before == 1 && after == 0 && remaining > 0f && remaining <= duration, "쿨타임 연결 (우클릭)",
            $"시전 직후 충전 {before}→{after}, 남은 {remaining:F2}/{duration:F2}초 (HUD가 읽는 ISkillCooldowns 값)");
        yield return new WaitForSeconds(1.2f);   // 판정과 후딜이 끝나길 기다린다
        cooldowns.ResetCooldown(SkillSlot.Heavy);
    }

    // 갈라진 대지: 충격파가 닿는 거리가 특성의 ShockDistance 수정만큼 늘어난다
    private static IEnumerator CheckShatteredGround(TraitTestOverlay overlay, ITraitRunner runner, BerserkerAttack attack, List<string> lines)
    {
        TraitData trait = overlay.Find("Trait_BZ_Heavy_ShatteredGround");
        if (trait == null)
        {
            Report(lines, false, "갈라진 대지", "특성 에셋을 찾지 못했다");
            yield break;
        }

        float expected = 0f;
        foreach (StatModifier modifier in trait.Modifiers)
        {
            expected += modifier.Key == "ShockDistance" && modifier.Op == ModOp.Add ? modifier.Value : 0f;
        }

        float before = attack.HeavyReach;
        TraitDebugPanel.SetTrait(runner, trait, true);
        float after = attack.HeavyReach;
        TraitDebugPanel.SetTrait(runner, trait, false);
        Report(lines, Mathf.Abs(after - before - expected) < 0.01f, "갈라진 대지", $"충격파 끝 {before:F2}m → {after:F2}m (기대 +{expected:F2}m)");
        yield return null;
    }

    // 격노의 일격: 빗나간 시전도 세고, N번째 시전의 피해만 비율만큼 늘어난다
    private static IEnumerator CheckFuriousBlow(TraitTestOverlay overlay, ITraitRunner runner, BerserkerAttack attack, Health d0, List<string> lines)
    {
        TraitData trait = overlay.Find("Trait_BZ_Heavy_FuriousBlow");
        if (trait == null || trait.Behaviour is not EveryNthCastBonusTrait nth)
        {
            Report(lines, false, "격노의 일격", "특성 에셋을 찾지 못했다");
            yield break;
        }

        TraitDebugPanel.SetTrait(runner, trait, true);
        overlay.SetDummiesActive(false);
        for (int i = 1; i < nth.Every; i++)
        {
            Call(attack, "StrikeHeavy", lines);
            yield return null;
        }

        overlay.SetDummiesActive(true);
        yield return new WaitForFixedUpdate();
        float boosted = DamageOf(d0, attack, "StrikeHeavy", lines);
        float normal = DamageOf(d0, attack, "StrikeHeavy", lines);
        float measured = normal > 0f ? boosted / normal - 1f : -1f;
        Report(lines, Mathf.Abs(measured - nth.BonusRatio) < Tolerance, "격노의 일격",
            $"빗나간 {nth.Every - 1}번 뒤 {nth.Every}번째 시전 {boosted:F1} vs 다음 시전 {normal:F1} (+{measured * 100f:F0}%, 기대 +{nth.BonusRatio * 100f:F0}%)");
        TraitDebugPanel.SetTrait(runner, trait, false);
    }

    // 격발하는 투지: 대지 베기 적중 뒤 시간 안의 첫 평타만 비율만큼 늘어나고, 시간이 지나면 사라진다
    private static IEnumerator CheckShotOfFury(TraitTestOverlay overlay, ITraitRunner runner, BerserkerAttack attack, BerserkerFury fury, Health d0, List<string> lines)
    {
        TraitData trait = overlay.Find("Trait_BZ_Passive_ShotOfFury");
        if (trait == null || trait.Behaviour is not EmpoweredNextAttackTrait empowered)
        {
            Report(lines, false, "격발하는 투지", "특성 에셋을 찾지 못했다");
            yield break;
        }

        TraitDebugPanel.SetTrait(runner, trait, true);
        FaceAim(attack.gameObject);
        ResetStacks(fury, lines);
        float baseline = DamageOf(d0, attack, "StrikeBasic", lines);
        ResetStacks(fury, lines);
        Call(attack, "StrikeHeavy", lines);
        ResetStacks(fury, lines);
        float boosted = DamageOf(d0, attack, "StrikeBasic", lines);
        ResetStacks(fury, lines);
        float second = DamageOf(d0, attack, "StrikeBasic", lines);
        float measured = baseline > 0f ? boosted / baseline - 1f : -1f;
        Report(lines, Mathf.Abs(measured - empowered.BonusRatio) < Tolerance && Mathf.Abs(second - baseline) < 0.01f, "격발하는 투지",
            $"평타 {baseline:F1} → 대지 베기 뒤 첫 평타 {boosted:F1} (+{measured * 100f:F0}%, 기대 +{empowered.BonusRatio * 100f:F0}%), 두 번째 평타 {second:F1}");

        ResetStacks(fury, lines);
        Call(attack, "StrikeHeavy", lines);
        yield return new WaitForSeconds(empowered.WindowSeconds + 0.3f);
        ResetStacks(fury, lines);
        float late = DamageOf(d0, attack, "StrikeBasic", lines);
        Report(lines, Mathf.Abs(late - baseline) < 0.01f, "격발하는 투지 만료", $"{empowered.WindowSeconds:F1}초가 지난 뒤 평타 {late:F1} (강화 없음 기대 {baseline:F1})");
        TraitDebugPanel.SetTrait(runner, trait, false);
        ResetStacks(fury, lines);
    }

    // 추격 본능: 투지 최대 중첩 동안 이동 속도 배율이 걸리고, 중첩이 초기화되면 풀린다
    private static IEnumerator CheckNoEscape(TraitTestOverlay overlay, ITraitRunner runner, BerserkerAttack attack, BerserkerFury fury, PlayerMovement movement, List<string> lines)
    {
        TraitData trait = overlay.Find("Trait_BZ_Passive_NoEscape");
        if (trait == null || trait.Behaviour is not SpeedAtMaxFuryTrait speed)
        {
            Report(lines, false, "추격 본능", "특성 에셋을 찾지 못했다");
            yield break;
        }

        TraitDebugPanel.SetTrait(runner, trait, true);
        FaceAim(attack.gameObject);
        ResetStacks(fury, lines);
        int swings = 0;
        while (fury.Stacks < fury.MaxStacks && swings < 8)
        {
            Call(attack, "StrikeBasic", lines);
            swings++;
            yield return null;
        }

        float scale = movement.SpeedScale;
        Report(lines, fury.Stacks == fury.MaxStacks && Mathf.Abs(scale - speed.SpeedMultiplier) < 0.001f, "추격 본능",
            $"투지 {fury.Stacks}/{fury.MaxStacks} ({swings}번 베기)에서 이동 배율 x{scale:F2} (기대 x{speed.SpeedMultiplier:F2})");

        float start = Time.time;
        yield return WaitUntil(() => fury.Stacks == 0, WaitLimit + 2f);
        Report(lines, fury.Stacks == 0 && Mathf.Abs(movement.SpeedScale - 1f) < 0.001f, "추격 본능 해제",
            $"마지막 적중 {Time.time - start:F1}초 뒤 투지 {fury.Stacks}, 이동 배율 x{movement.SpeedScale:F2}");
        TraitDebugPanel.SetTrait(runner, trait, false);
    }

    // 스킬 시전 중에는 Space 회피가 막힌다(SkillBehaviour.BlocksDodge): 이동도 충전 소모도 없어야 한다. 시전 중인 스킬이 없어서 Q·E·R 스킬 하나의 시전 중 표시를 잠깐 켠다
    private static IEnumerator CheckSkillBlocksDodge(PlayerDodge dodge, PlayerAnimator animator, GameObject bz, List<string> lines)
    {
        SkillBehaviour skill = null;
        foreach (SkillBehaviour candidate in bz.GetComponents<SkillBehaviour>())
        {
            skill = skill != null ? skill : candidate;
        }

        PropertyInfo casting = typeof(SkillBehaviour).GetProperty("IsCasting", Any);
        if (skill == null || casting == null)
        {
            Report(lines, false, "스킬 시전 중 회피 막힘", "시험할 스킬(SkillBehaviour)이나 IsCasting을 찾지 못했다");
            yield break;
        }

        yield return WaitUntil(() => dodge.Charges >= 1 && dodge.IntervalRemaining <= 0f && !animator.IsDodging, WaitLimit);
        ReturnToOrigin();
        int chargesBefore = dodge.Charges;
        Vector3 positionBefore = bz.transform.position;
        casting.SetValue(skill, true);
        bool blockedDodge = !TryDodge(dodge, lines, false);
        yield return null;
        float moved = Vector3.Distance(positionBefore, bz.transform.position);
        casting.SetValue(skill, false);
        Report(lines, blockedDodge && dodge.Charges == chargesBefore && moved < 0.05f, "스킬 시전 중 회피 막힘",
            $"{skill.GetType().Name} 시전 중 Space: 회피 {(blockedDodge ? "막힘" : "나감")}, 이동 {moved:F2}m, 충전 {chargesBefore}→{dodge.Charges} (기대: 막힘, 0m, 변화 없음)");
    }

    // 회피 무적: 구간 안에서는 피해가 0이고 Health.IsInvulnerable도 참이다(덮치기가 이것을 본다). 시간 무적을 지워도 수정자만으로 0이고,
    // 구간이 끝나면 피해를 받는다
    private static IEnumerator CheckDodgeInvulnerability(PlayerDodge dodge, PlayerAnimator animator, Health health, GameObject bz, List<string> lines)
    {
        yield return WaitUntil(() => dodge.Charges >= 1 && dodge.IntervalRemaining <= 0f && !animator.IsDodging, WaitLimit);
        float t0 = Time.time;
        bool dodged = TryDodge(dodge, lines, true);
        float from = dodge.InvincibleFromSeconds;
        float to = dodge.InvincibleToSeconds;

        yield return WaitUntil(() => Time.time >= t0 + (from + to) * 0.5f, 1f);
        bool timedInside = health.IsInvulnerable;
        float hitInside = Hit(health, bz);
        health.ClearInvulnerable();
        float hitModifierOnly = Hit(health, bz);

        yield return WaitUntil(() => Time.time >= t0 + to + 0.15f, 1f);
        bool timedAfter = health.IsInvulnerable;
        float hitAfter = Hit(health, bz);

        bool ok = dodged && timedInside && hitInside <= 0.001f && hitModifierOnly <= 0.001f && !timedAfter && hitAfter > 0.001f;
        Report(lines, ok, "회피 무적",
            $"구간({from:F2}~{to:F2}초) 안: 피해 {hitInside:F1}, IsInvulnerable {(timedInside ? "참" : "거짓")}, 시간 무적을 지워도(수정자만) 피해 {hitModifierOnly:F1} / 구간 뒤: 피해 {hitAfter:F1}, IsInvulnerable {(timedAfter ? "참" : "거짓")}");
    }

    // 연속 구르기: 짧은 간격으로 연속 회피, 충전이 없으면 막힘, 정해진 시간에 충전이 돌아옴
    private static IEnumerator CheckAcrobat(TraitTestOverlay overlay, ITraitRunner runner, PlayerDodge dodge, PlayerAnimator animator, SkillCooldowns cooldowns, List<string> lines)
    {
        TraitData trait = overlay.Find("Trait_BZ_Dodge_Acrobat");
        if (trait == null)
        {
            Report(lines, false, "연속 구르기", "특성 에셋을 찾지 못했다");
            yield break;
        }

        TraitDebugPanel.SetTrait(runner, trait, true);
        yield return WaitUntil(() => dodge.Charges >= dodge.MaxCharges && dodge.IntervalRemaining <= 0f && !animator.IsDodging, WaitLimit);

        float t0 = Time.time;
        bool first = TryDodge(dodge, lines, true);
        int linkedCharges = cooldowns.GetCharges(SkillSlot.Dodge);
        Report(lines, first && linkedCharges == dodge.Charges && cooldowns.GetRemaining(SkillSlot.Dodge) > 0f, "쿨타임 연결 (Space)",
            $"회피 직후 ISkillCooldowns 충전 {linkedCharges}/{dodge.MaxCharges}, 남은 {cooldowns.GetRemaining(SkillSlot.Dodge):F2}/{cooldowns.GetDuration(SkillSlot.Dodge):F2}초 (HUD가 읽는 값)");
        yield return WaitUntil(() => dodge.IntervalRemaining <= 0f && !animator.IsDodging, WaitLimit);
        float t1 = Time.time;
        bool secondOk = TryDodge(dodge, lines, true);
        bool thirdOk = TryDodge(dodge, lines, false);   // 같은 프레임: 충전이 없어 막혀야 한다 (이미 구르는 중이라 위치는 되돌리지 않는다)

        bool quick = first && secondOk && t1 - t0 < dodge.CooldownSeconds;
        Report(lines, quick, "연속 구르기 (연속 회피)",
            $"둘째 회피가 첫 회피 뒤 {t1 - t0:F2}초에 {(secondOk ? "성공" : "실패")} (특성 없으면 쿨 {dodge.CooldownSeconds:F1}초라 막힘)");
        Report(lines, first && secondOk && !thirdOk, "연속 구르기 (충전 소진)", $"셋째 회피 {(thirdOk ? "나감" : "막힘")} (충전 {dodge.Charges}/{dodge.MaxCharges}, 막힘 기대)");

        float regen = dodge.ChargeRegenSeconds;
        yield return WaitUntil(() => dodge.Charges >= 1, WaitLimit);
        float recovered = Time.time - t0;
        Report(lines, Mathf.Abs(recovered - regen) < 0.25f, "연속 구르기 (충전 회복)", $"첫 회피 뒤 {recovered:F2}초에 충전 1개 복구 (기대 {regen:F2}초)");
    }

    // 철갑 구르기: 회피 모션이 끝난 직후 첫 일반 공격 피해만 배율만큼 줄고, 바로 이어진 두 번째는 줄지 않는다
    private static IEnumerator CheckToughAsNails(TraitTestOverlay overlay, ITraitRunner runner, PlayerDodge dodge, PlayerAnimator animator, Health health, GameObject bz, List<string> lines)
    {
        TraitData trait = overlay.Find("Trait_BZ_Dodge_ToughAsNails");
        if (trait == null || trait.Behaviour is not GuardAfterDodgeTrait guard)
        {
            Report(lines, false, "철갑 구르기", "특성 에셋을 찾지 못했다");
            yield break;
        }

        TraitDebugPanel.SetTrait(runner, trait, true);
        yield return WaitUntil(() => dodge.Charges >= 1 && dodge.IntervalRemaining <= 0f && !animator.IsDodging, WaitLimit);
        bool dodged = TryDodge(dodge, lines, true);
        yield return WaitUntil(() => animator.IsDodging, MotionStartLimit);   // 애니메이터는 다음 프레임에야 회피 모션으로 들어간다
        yield return WaitUntil(() => !animator.IsDodging, WaitLimit);
        yield return null;   // 회피 끝 시각을 기록하는 감시자가 이번 프레임에 갱신되도록 한 프레임 기다린다

        float first = Hit(health, bz);
        float second = Hit(health, bz);
        float expected = TestDamage * guard.DamageMultiplier;
        Report(lines, dodged && Mathf.Abs(first - expected) < 0.05f && Mathf.Abs(second - TestDamage) < 0.05f, "철갑 구르기",
            $"회피 모션이 끝난 직후 받은 피해 {TestDamage:F0} → {first:F1} (기대 {expected:F1}), 바로 이어서 {second:F1} (기대 {TestDamage:F1})");
        TraitDebugPanel.SetTrait(runner, trait, false);
    }

    // 회피를 시도하고 실제로 나갔는지 돌려준다 (나간 횟수가 늘었는가). returnFirst면 시작 위치로 되돌린 뒤 시도한다
    private static bool TryDodge(PlayerDodge dodge, List<string> lines, bool returnFirst)
    {
        if (returnFirst)
        {
            ReturnToOrigin();
        }

        int before = dodge.DodgeCount;
        Call(dodge, "TryDodge", lines);
        return dodge.DodgeCount > before;
    }

    private static void ReturnToOrigin()
    {
        if (_bz == null)
        {
            return;
        }

        if (_bz.TryGetComponent(out PlayerMovement movement))
        {
            movement.CancelLeap();
        }

        if (_bz.TryGetComponent(out Rigidbody body))
        {
            body.position = _origin;
            body.linearVelocity = Vector3.zero;
        }

        _bz.transform.position = _origin;
    }

    private static float Hit(Health health, GameObject bz)
    {
        var info = new DamageInfo(TestDamage, null, Team.Enemy, bz.transform.position, DamageKind.Basic, SkillSlot.None, AttackIds.Next(), AttackIds.Next());
        return health.TakeDamage(info).FinalAmount;
    }

    // 투지 배율이 평타 피해에 곱해지므로, 피해를 비교하기 전에 중첩을 0으로 맞춘다
    private static void ResetStacks(BerserkerFury fury, List<string> lines)
    {
        Call(fury, "SetStacks", lines, 0);
    }
}
#endif
