using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 캐릭터 책에 쓰는 글과 직업별 표시 값: 스킬 한두 줄 설명, 수치 줄, 패시브 줄, 직업 이름·색.
/// 화면을 만들고 배치하는 일은 UI_CharacterBook이 맡고, 무엇을 쓸지는 여기서 정한다. 직업이 늘면 이 파일을 고친다.
/// </summary>
internal static class BookText
{
    internal static readonly Color NumberInk = new(0.45f, 0.24f, 0.03f);

    /// <summary>스킬 칸 한두 줄 설명 (HUD 스킬 칸 마우스 설명이 쓴다). 패시브는 짧은 문장으로 따로 적는다. 없으면 null.</summary>
    internal static string Summary(ClassType classType, SkillSlot slot)
    {
        if (slot != SkillSlot.Passive)
        {
            return SkillSummary(classType, slot);
        }

        return classType switch
        {
            ClassType.Berserker => "기본·강공격을 맞힐수록 투지가 쌓여 기본 공격이 강해진다.",
            ClassType.Crossbow => "기본 사격을 맞힐수록 증오가 쌓여 피해와 이동 속도가 오른다.",
            ClassType.Mage => "Q·E·R은 마법 구슬과 마나를 쓴다. 구슬은 시간이 지나면 다시 생긴다.",
            _ => null,
        };
    }

    // 양피지 위 강조 글자색. 지금은 직업 구분 없이 황금색 하나 (직업색으로 돌아갈 수 있게 인자는 남겨 둔다)
    internal static Color ClassInk(ClassType classType)
    {
        return NumberInk;   // 수치 글씨: 밝은 금색은 종이 위에서 안 읽혀서 짙은 호박색으로 (직업 구분 없이)
    }

    internal static string TraitChange(TraitData trait)
    {
        foreach (StatModifier modifier in trait.Modifiers)
        {
            string label = modifier.Key switch
            {
                SkillKeys.Damage or SkillKeys.FirstHitDamage => "피해",
                SkillKeys.Radius => "범위",
                SkillKeys.Range => "사거리",
                SkillKeys.ProjectileSpeed => "투사체 속도",
                SkillKeys.Windup => "준비 시간",
                SkillKeys.ManaCost => "마나 소모",
                "Cooldown" => "재사용 대기",
                "Charges" => "충전 횟수",
                _ => null,
            };
            if (label == null)
            {
                continue;
            }

            return modifier.Op switch
            {
                ModOp.Add => $"{label} {modifier.Value:+0.##;-0.##;0}",
                ModOp.Mul => $"{label} {(modifier.Value - 1f) * 100f:+0.##;-0.##;0}%",
                _ => $"{label} {modifier.Value:0.##}",
            };
        }

        return string.Empty;
    }

    internal static string SkillName(BookPageData page, SkillSlot slot)
    {
        return UI_SkillBar.GetName(page.Stats, slot, page.OrbMana) ?? SlotKey(slot);
    }

    internal static string SlotKey(SkillSlot slot)
    {
        return slot == SkillSlot.Passive ? "Passive" : UI_SkillSlot.KeyName(slot) ?? slot.ToString();
    }

    // 스킬이 하는 일 한두 줄 (11/26 기획서 「플레이어 상세 기획서 — 스킬 변경 반영판」 기준). 조작 안내(TutorialData)와 같은 말투로 쓰되,
    // 안내가 옛 스킬 설명이라 다른 곳(광전사 E, 메이지 Q)은 기획서를 따랐다. 이름과 수치는 SkillData에서 읽으므로 여기에는 쓰지 않는다.
    // 스킬 설명이 데이터(SkillData)로 들어가면 이 표를 지운다
    internal static string SkillSummary(ClassType classType, SkillSlot slot)
    {
        return (classType, slot) switch
        {
            (ClassType.Berserker, SkillSlot.Basic) => "도끼를 X자로 세 번 이어서 벤다.",
            (ClassType.Berserker, SkillSlot.Heavy) => "제자리에서 내려찍고 충격파를 일으킨다.",
            (ClassType.Berserker, SkillSlot.Dodge) => "앞으로 크게 도약하며 피한다. 직후 Q·E를 이어 쓸 수 있다.",
            (ClassType.Berserker, SkillSlot.Q) => "뛰어올라 내려찍는다.",
            (ClassType.Berserker, SkillSlot.E) => "빠르게 한 번 크게 베고, 준 피해의 일부를 회복한다.",
            (ClassType.Berserker, SkillSlot.R) => "거대해져 강해진다. 끝나면 잠시 탈진한다.",
            (ClassType.Crossbow, SkillSlot.Basic) => "움직이면서 석궁을 연달아 쏜다.",
            (ClassType.Crossbow, SkillSlot.Heavy) => "앞쪽으로 화살을 부채꼴로 쏟아낸다.",
            (ClassType.Crossbow, SkillSlot.Dodge) => "멀리 도약해 피한다. 직후 첫 평타가 강해진다.",
            (ClassType.Crossbow, SkillSlot.Q) => "유도 볼트가 주변 적에게 튕겨 나간다.",
            (ClassType.Crossbow, SkillSlot.E) => "앞쪽에 화살비를 내린다.",
            (ClassType.Crossbow, SkillSlot.R) => "시간을 늦추고 사방으로 난사한다. 그동안 무적이다.",
            (ClassType.Mage, SkillSlot.Basic) => "세 발이 한 점으로 모여 적을 관통한다.",
            (ClassType.Mage, SkillSlot.Heavy) => "중력장을 만들어 안의 적을 느리게 한다.",
            (ClassType.Mage, SkillSlot.Dodge) => "짧은 거리를 순간이동한다.",
            (ClassType.Mage, SkillSlot.Q) => "구슬이 공중에 멈춰 적을 중독시킨다. 중독된 적을 E·R로 맞히면 폭발한다.",
            (ClassType.Mage, SkillSlot.E) => "폭풍이 터지며 적을 날려 보낸다.",
            (ClassType.Mage, SkillSlot.R) => "적을 빨아들이는 구체. 멀리 갈수록 강하다.",
            _ => null,
        };
    }

    internal static string SkillDetails(BookPageData page, SkillSlot slot)
    {
        if (slot == SkillSlot.Passive)
        {
            return PassiveEffect(page);
        }

        SkillData skill = page.Stats != null ? page.Stats.GetSkill(slot) : null;
        if (skill == null)
        {
            return "스킬 정보 없음";
        }

        int rank = Mathf.Max(1, page.Skills != null ? page.Skills.GetRank(slot) : 1);
        var details = new List<string>();
        if (page.Member.Object != null && page.Member.Object.TryGetComponent(out SkillCooldowns cooldowns))
        {
            float cost = cooldowns.GetResourceCost(slot);
            if (cost > 0f)
            {
                details.Add($"{cooldowns.ResourceName} {cost:0.##}");
            }

            int orbCost = cooldowns.GetOrbCost(slot);
            if (orbCost > 0)
            {
                details.Add($"마법 구슬 {orbCost}개");
            }
        }

        // 레벨업 보상으로 올린 스킬 랭크와 그 피해 배율
        if (page.Skills != null && (slot == SkillSlot.Q || slot == SkillSlot.E || slot == SkillSlot.R))
        {
            details.Add($"Lv. {rank}");
            if (rank > 1)
            {
                details.Add($"피해 {page.Skills.GetDamageMultiplier(slot) - 1f:+0.#%}");
            }
        }

        if (skill.Has(SkillKeys.Damage))
        {
            details.Add($"기본 피해 {skill.Get(SkillKeys.Damage, rank):0.##}");
        }
        else if (skill.Has(SkillKeys.TickDamage))
        {
            details.Add($"타격당 기본 피해 {skill.Get(SkillKeys.TickDamage, rank):0.##}");
        }
        else if (skill.Has(SkillKeys.MinDamage) && skill.Has(SkillKeys.MaxDamage))
        {
            details.Add($"기본 피해 {skill.Get(SkillKeys.MinDamage, rank):0.##}–{skill.Get(SkillKeys.MaxDamage, rank):0.##}");
        }
        else if (skill.Has(SkillKeys.FirstHitDamage))
        {
            details.Add($"첫 타격 기본 피해 {skill.Get(SkillKeys.FirstHitDamage, rank):0.##}");
        }

        if (skill.Has(SkillKeys.Duration))
        {
            details.Add($"지속 {skill.Get(SkillKeys.Duration, rank):0.##}초");
        }

        if (skill.Has(SkillKeys.Radius))
        {
            details.Add($"반경 {skill.Get(SkillKeys.Radius, rank):0.##}m");
        }
        else if (skill.Has(SkillKeys.Range))
        {
            details.Add($"사거리 {skill.Get(SkillKeys.Range, rank):0.##}m");
        }

        return details.Count > 0 ? string.Join("  ·  ", details) : $"입력 {SlotKey(slot)}";
    }

    // 왼쪽 패시브 칸의 "항목 · 값" 줄 (PassiveEffect와 같은 수치, 최대 4줄)
    internal static (string Label, string Value)[] PassiveRows(BookPageData page)
    {
        MageOrbMana orbMana = page.OrbMana;
        if (orbMana != null)
        {
            return new[]
            {
                ("마법 구슬", $"최대 {orbMana.Max}개"),
                ("구슬 회복", $"{orbMana.RechargeSeconds:0.##}초마다 1개"),
                ("마나", $"{orbMana.MaxMana:0} · 초당 {orbMana.ManaRegenPerSecond:0.##}"),
                ("Q·E·R 비용", "구슬 + 마나"),
            };
        }

        PassiveData passive = page.Stats != null ? page.Stats.Passive : null;
        if (passive == null)
        {
            return new[] { ("패시브 정보", "없음") };
        }

        return page.Member.Class switch
        {
            ClassType.Berserker => new[]
            {
                ("중첩 (기본·강공격 적중)", $"최대 {passive.Get("MaxStacks"):0}"),
                ("중첩당 기본 피해", $"+{passive.Get("DamageBonusPerStack"):0.##%}"),
                ("최대 중첩 강공격 범위", $"+{passive.Get("HeavyRangeBonusAtMax"):0.##%}"),
                ("미적중 시 초기화", $"{passive.Get("ResetSeconds"):0.##}초"),
            },
            ClassType.Crossbow => new[]
            {
                ("중첩 (기본 사격 적중)", $"최대 {passive.Get("MaxStacks"):0}"),
                ("중첩당 기본 피해", $"+{passive.Get("DamageBonusPerStack"):0.##%}"),
                ("중첩당 이동 속도", $"+{passive.Get("MoveBonusPerStack"):0.##%}"),
                ("미적중 시 초기화", $"{passive.Get("ResetSeconds"):0.##}초"),
            },
            _ => new[] { ("패시브 정보", "없음") },
        };
    }

    internal static string PassiveEffect(BookPageData page)
    {
        MageOrbMana orbMana = page.OrbMana;
        if (orbMana != null)
        {
            return $"마법 구슬을 최대 {orbMana.Max}개 보유하고 {orbMana.RechargeSeconds:0.##}초마다 1개씩 회복한다.\n" +
                $"마나는 최대 {orbMana.MaxMana:0}, 초당 {orbMana.ManaRegenPerSecond:0.##} 회복한다. Q·E·R은 구슬과 마나를 쓴다.";
        }

        PassiveData passive = page.Stats != null ? page.Stats.Passive : null;
        if (passive == null)
        {
            return "패시브 정보 없음";
        }

        return page.Member.Class switch
        {
            ClassType.Berserker => $"기본·강공격 적중 시 투지 획득 (최대 {passive.Get("MaxStacks"):0}중첩)\n" +
                $"중첩당 기본 공격 피해 +{passive.Get("DamageBonusPerStack"):0.##%}, 최대 시 강공격 범위 +{passive.Get("HeavyRangeBonusAtMax"):0.##%}\n" +
                $"{passive.Get("ResetSeconds"):0.##}초간 적중하지 않으면 초기화",
            ClassType.Crossbow => $"기본 사격 적중 시 증오 획득 (최대 {passive.Get("MaxStacks"):0}중첩)\n" +
                $"중첩당 기본 공격 피해 +{passive.Get("DamageBonusPerStack"):0.##%}, 이동 속도 +{passive.Get("MoveBonusPerStack"):0.##%}\n" +
                $"{passive.Get("ResetSeconds"):0.##}초간 증오를 얻지 못하면 초기화",
            _ => string.Empty,
        };
    }

    internal static string ClassName(ClassType classType)
    {
        return classType switch
        {
            ClassType.Berserker => "Berserker",
            ClassType.Crossbow => "Ranger",
            ClassType.Mage => "Mage",
            _ => classType.ToString(),
        };
    }

    internal static string ClassSubtitle(ClassType classType)
    {
        return classType switch
        {
            ClassType.Berserker => "근접 딜러",
            ClassType.Crossbow => "원거리 딜러",
            ClassType.Mage => "원거리 광역 딜러",
            _ => string.Empty,
        };
    }

    internal static Color ClassColor(ClassType classType)
    {
        return classType switch
        {
            ClassType.Berserker => new Color(0.84f, 0.36f, 0.30f),   // 핏빛 빨강을 양피지에 맞게 누른 색
            ClassType.Crossbow => new Color(0.48f, 0.78f, 0.69f),
            ClassType.Mage => new Color(0.70f, 0.58f, 0.87f),
            _ => Color.gray,
        };
    }
}

/// <summary>책 펼침면 하나(영웅 한 명)가 읽는 것들.</summary>
internal sealed class BookPageData
{
    public PartyMember Member;
    public ClassStatsData Stats;
    public TraitBook Book;
    public SkillBook Skills;
    public MageOrbMana OrbMana;
}
