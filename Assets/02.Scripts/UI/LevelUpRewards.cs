using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 레벨업 보상의 규칙: 지금 얻을 수 있는 후보를 모으고 그중 세 장을 고른다. 카드를 그리고 고르는 화면은 UI_LevelUpReward가 맡는다.
/// </summary>
internal static class LevelUpRewards
{
    internal enum RewardKind
    {
        Stat,
        Trait,
        Skill
    }

    internal readonly struct Option
    {
        public readonly RewardKind Kind;
        public readonly Sprite Icon;
        public readonly string Title;
        public readonly string Change;
        public readonly string Description;
        public readonly Action Apply;
        public readonly string Glyph;      // 아이콘 그림이 없을 때 대신 보이는 한 글자
        public readonly string RankText;   // 카드 위쪽 분류 옆에 붙는 단계 (예: 2/5단계)

        public Option(RewardKind kind, Sprite icon, string title, string change, string description, Action apply,
            string glyph = null, string rankText = null)
        {
            Kind = kind;
            Icon = icon;
            Title = title;
            Change = change;
            Description = description;
            Apply = apply;
            Glyph = glyph;
            RankText = rankText;
        }
    }

    private static readonly Color DeltaColor = new(0.62f, 0.90f, 0.46f);   // 어두운 판 위에서 새 값을 강조하는 연두

    // 후보는 지금 얻을 수 있는 것만 모은다: 배울 수 있는 특성(해금된 칸, 아직 안 배운 칸), 해금된 Q·E·R의 다음 랭크, 최대가 아닌 능력치 강화.
    // 어떤 항목이든 이전 단계를 거쳐야만 후보가 되므로 뒷단계가 먼저 뜨지 않는다
    internal static List<Option> Build(PartyMember hero)
    {
        var traits = new List<Option>();
        var pool = new List<Option>();
        if (hero.Object.TryGetComponent(out TraitBook book) && hero.Object.TryGetComponent(out SkillBook skills))
        {
            foreach (TraitData trait in book.Traits)
            {
                if (trait == null || !skills.IsUnlocked(trait.Slot) || !book.CanLearn(trait))
                {
                    continue;
                }

                // 패시브 칸은 ClassStats.GetSkill에 없어서(null) HUD·책과 같은 UI_SkillBar.GetIcon으로 찾는다
                hero.Object.TryGetComponent(out MageOrbMana traitOrbMana);
                Sprite icon = UI_SkillBar.GetIcon(hero.Object.GetComponent<PlayerMovement>()?.ClassStats, trait.Slot, traitOrbMana);
                traits.Add(new Option(RewardKind.Trait, icon, trait.DisplayName,
                    "<size=22>새 특성</size>", UIKit.PlayerText(trait.Description), () => book.TryLearn(trait)));
            }

            foreach (SkillSlot slot in SkillRankSlots)
            {
                AddSkillOption(pool, hero, skills, slot);
            }
        }

        HeroUpgrades upgrades = HeroUpgrades.Current;
        if (upgrades != null && upgrades.Data != null)
        {
            AddStatOption(pool, hero, upgrades, HeroUpgrade.MaxHealth, "최대 체력", "최대 체력이 증가하고 늘어난 만큼 회복한다.", "0.#", "체", hero.Health?.Max ?? 0f);
            AddStatOption(pool, hero, upgrades, HeroUpgrade.BasicDamage, "기본 공격", "좌클릭·우클릭 피해가 증가한다.", PercentFormat, "공");
            if (hero.Class == ClassType.Mage)
            {
                AddStatOption(pool, hero, upgrades, HeroUpgrade.SkillRecovery, "구슬 회복 시간 감소", "마법 구슬이 더 빨리 회복된다.", "0.#%", "속");
            }
            else
            {
                AddStatOption(pool, hero, upgrades, HeroUpgrade.SkillRecovery, "스킬 대기시간 감소", "스킬 대기시간이 줄어든다.", "0.#%", "속");
            }
            // 직업 고유 자원 이름으로 쓴다 (광전사 분노, 쌍석궁 기력, 마법사 마나)
            string resourceName = hero.Object.GetComponent<IClassResource>()?.DisplayName ?? "자원";
            AddStatOption(pool, hero, upgrades, HeroUpgrade.ResourceRecovery, $"{resourceName} 회복", $"{resourceName} 회복량이 증가한다.", "+0.##", "회");
            AddStatOption(pool, hero, upgrades, HeroUpgrade.ResourceCapacity, $"최대 {resourceName}", $"{resourceName} 최대치가 증가한다.", "+0", "량");
        }

        return Pick(traits, pool);
    }

    /// <summary>카드 세 장을 고른다. 배울 수 있는 특성이 있으면 한 장은 꼭 넣고, 나머지는 강화 후보에서 뽑고, 모자라면 남은 특성으로 채운다.</summary>
    internal static List<T> Pick<T>(List<T> traits, List<T> pool)
    {
        // 배울 수 있는 특성이 있으면 한 장은 꼭 넣고(특성 포인트가 쌓이지 않게), 나머지는 강화 후보에서 무작위로 뽑는다
        Shuffle(traits);
        Shuffle(pool);
        var options = new List<T>(3);
        if (traits.Count > 0)
        {
            options.Add(traits[0]);
            traits.RemoveAt(0);
        }

        for (int i = 0; i < pool.Count && options.Count < 3; i++)
        {
            options.Add(pool[i]);
        }

        // 강화 후보가 모자라면 남은 특성으로 채운다
        for (int i = 0; i < traits.Count && options.Count < 3; i++)
        {
            options.Add(traits[i]);
        }

        Shuffle(options);
        return options;
    }

    private static readonly SkillSlot[] SkillRankSlots = { SkillSlot.Q, SkillSlot.E, SkillSlot.R };

    private static void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    // 해금된 Q·E·R의 다음 랭크 카드: 그 스킬의 피해 배율이 오른다
    private static void AddSkillOption(List<Option> pool, PartyMember hero, SkillBook skills, SkillSlot slot)
    {
        if (!skills.CanRankUp(slot))
        {
            return;
        }

        ClassStatsData stats = hero.Object.GetComponent<PlayerMovement>()?.ClassStats;
        hero.Object.TryGetComponent(out MageOrbMana orbMana);
        string name = UI_SkillBar.GetName(stats, slot, orbMana) ?? slot.ToString();
        int rank = skills.GetRank(slot);
        // 11/28: 배율(×1.10) 대신 늘어난 비율(+10%)로 보여 준다
        float current = skills.GetDamageMultiplier(slot, rank) - 1f;
        float next = skills.GetDamageMultiplier(slot, rank + 1) - 1f;
        string change = $"{current.ToString(PercentFormat)} → <color=#{ColorUtility.ToHtmlStringRGB(DeltaColor)}>{next.ToString(PercentFormat)}</color>";
        pool.Add(new Option(RewardKind.Skill, UI_SkillBar.GetIcon(stats, slot, orbMana), name, change,
            $"{name}의 피해가 증가한다.", () => skills.TryRankUp(slot), null, $"Lv.{rank + 1}"));
    }

    // 11/28: 피해 배율은 "×1.04" 대신 늘어난 비율 "+4%"로 통일한다
    private const string PercentFormat = "+0.#%";

    private static void AddStatOption(List<Option> options, PartyMember hero, HeroUpgrades upgrades,
        HeroUpgrade upgrade, string title, string description, string format, string glyph, float baseline = 0f)
    {
        if (!upgrades.CanAdd(hero.Class, upgrade))
        {
            return;
        }

        int rank = upgrades.Rank(hero.Class, upgrade);
        float oldBonus = upgrades.Data.Bonus(upgrade, rank);
        float newBonus = upgrades.Data.Bonus(upgrade, rank + 1);
        float current = upgrade == HeroUpgrade.MaxHealth ? baseline : baseline + oldBonus;
        float next = current + newBonus - oldBonus;
        // 새 값만 강조한다 (늘어나는 양은 "이전 → 새 값"으로 이미 보이므로 따로 적지 않는다)
        string change = $"{current.ToString(format)} → <color=#{ColorUtility.ToHtmlStringRGB(DeltaColor)}>{next.ToString(format)}</color>";
        // 능력치별 아이콘은 Resources/LevelUpIcons/<강화 이름>.png에 넣으면 쓰이고, 없으면 한 글자를 보여 준다
        Sprite icon = Resources.Load<Sprite>("LevelUpIcons/" + upgrade);
        options.Add(new Option(RewardKind.Stat, icon, title, change, description,
            () => upgrades.TryAddRanks(hero.Object, upgrade), glyph, $"{rank + 1}단계"));
    }
}
