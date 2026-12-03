using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

using Option = LevelUpRewards.Option;
using RewardKind = LevelUpRewards.RewardKind;

/// <summary>
/// 레벨업 카드 한 장에 쓸 그림과 글: 제목, "이전 → 새 값", 설명, 고르면 실행할 일. 어떤 후보가 카드가 되는지는 LevelUpRewards가 정한다.
/// </summary>
internal static class LevelUpCardText
{
    private static readonly Color DeltaColor = new(0.62f, 0.90f, 0.46f);   // 어두운 판 위에서 새 값을 강조하는 연두

    // 11/28: 피해 배율은 "×1.04" 대신 늘어난 비율 "+4%"로 통일한다
    private const string PercentFormat = "+0.#%";

    internal static Option Trait(PartyMember hero, TraitBook book, TraitData trait)
    {
        // 패시브 칸은 ClassStats.GetSkill에 없어서(null) HUD·책과 같은 UI_SkillBar.GetIcon으로 찾는다
        hero.Object.TryGetComponent(out MageOrbMana orbMana);
        Sprite icon = UI_SkillBar.GetIcon(hero.Object.GetComponent<PlayerMovement>()?.ClassStats, trait.Slot, orbMana);
        return new Option(RewardKind.Trait, icon, trait.DisplayName,
            "<size=22>새 특성</size>", UIKit.PlayerText(trait.Description), () => book.TryLearn(trait));
    }

    // 해금된 Q·E·R의 다음 랭크 카드: 그 스킬의 피해 배율이 오른다
    internal static Option Skill(PartyMember hero, SkillBook skills, SkillSlot slot)
    {
        ClassStatsData stats = hero.Object.GetComponent<PlayerMovement>()?.ClassStats;
        hero.Object.TryGetComponent(out MageOrbMana orbMana);
        string name = UI_SkillBar.GetName(stats, slot, orbMana) ?? slot.ToString();
        int rank = skills.GetRank(slot);
        // 11/28: 배율(×1.10) 대신 늘어난 비율(+10%)로 보여 준다
        float current = skills.GetDamageMultiplier(slot, rank) - 1f;
        float next = skills.GetDamageMultiplier(slot, rank + 1) - 1f;
        return new Option(RewardKind.Skill, UI_SkillBar.GetIcon(stats, slot, orbMana), name,
            Change(current.ToString(PercentFormat), next.ToString(PercentFormat)),
            $"{name}의 피해가 증가한다.", () => skills.TryRankUp(slot), null, $"Lv.{rank + 1}");
    }

    internal static Option Stat(PartyMember hero, HeroUpgrades upgrades, HeroUpgrade upgrade)
    {
        // 직업 고유 자원 이름으로 쓴다 (광전사 분노, 쌍석궁 기력, 마법사 마나)
        string resource = hero.Object.GetComponent<IClassResource>()?.DisplayName ?? "자원";
        bool mage = hero.Class == ClassType.Mage;
        (string title, string description, string format, string glyph) = upgrade switch
        {
            HeroUpgrade.MaxHealth => ("최대 체력", "최대 체력이 증가하고 늘어난 만큼 회복한다.", "0.#", "체"),
            HeroUpgrade.BasicDamage => ("기본 공격", "좌클릭·우클릭 피해가 증가한다.", PercentFormat, "공"),
            HeroUpgrade.SkillRecovery => mage
                ? ("구슬 회복 시간 감소", "마법 구슬이 더 빨리 회복된다.", "0.#%", "속")
                : ("스킬 대기시간 감소", "스킬 대기시간이 줄어든다.", "0.#%", "속"),
            HeroUpgrade.ResourceRecovery => ($"{resource} 회복", $"{resource} 회복량이 증가한다.", "+0.##", "회"),
            _ => ($"최대 {resource}", $"{resource} 최대치가 증가한다.", "+0", "량"),
        };
        float baseline = upgrade == HeroUpgrade.MaxHealth ? hero.Health?.Max ?? 0f : 0f;

        int rank = upgrades.Rank(hero.Class, upgrade);
        float oldBonus = upgrades.Data.Bonus(upgrade, rank);
        float newBonus = upgrades.Data.Bonus(upgrade, rank + 1);
        float current = upgrade == HeroUpgrade.MaxHealth ? baseline : baseline + oldBonus;
        float next = current + newBonus - oldBonus;
        // 능력치별 아이콘은 Resources/LevelUpIcons/<강화 이름>.png에 넣으면 쓰이고, 없으면 한 글자를 보여 준다
        Sprite icon = Resources.Load<Sprite>("LevelUpIcons/" + upgrade);
        return new Option(RewardKind.Stat, icon, title, Change(current.ToString(format), next.ToString(format)), description,
            () => upgrades.TryAddRanks(hero.Object, upgrade), glyph, $"{rank + 1}단계");
    }

    // 새 값만 강조한다 (늘어나는 양은 "이전 → 새 값"으로 이미 보이므로 따로 적지 않는다)
    private static string Change(string current, string next)
    {
        return $"{current} → <color=#{ColorUtility.ToHtmlStringRGB(DeltaColor)}>{next}</color>";
    }
}
