using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 레벨업 보상의 규칙: 지금 얻을 수 있는 후보를 모으고 그중 세 장을 고른다. 카드에 쓸 그림과 글은 LevelUpCardText가 만들고,
/// 카드를 그리고 고르는 화면은 UI_LevelUpReward가 맡는다.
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

    private static readonly HeroUpgrade[] StatUpgrades =
    {
        HeroUpgrade.MaxHealth, HeroUpgrade.BasicDamage, HeroUpgrade.SkillRecovery,
        HeroUpgrade.ResourceRecovery, HeroUpgrade.ResourceCapacity,
    };

    // 후보는 지금 얻을 수 있는 것만 모은다: 배울 수 있는 특성(해금된 칸, 아직 안 배운 칸), 해금된 Q·E·R의 다음 랭크, 능력치 강화.
    // 어떤 항목이든 이전 단계를 거쳐야만 후보가 되므로 뒷단계가 먼저 뜨지 않는다
    internal static List<Option> Build(PartyMember hero)
    {
        var traits = new List<Option>();
        var pool = new List<Option>();
        if (hero.Object.TryGetComponent(out TraitBook book) && hero.Object.TryGetComponent(out SkillBook skills))
        {
            foreach (TraitData trait in book.Traits)
            {
                if (trait != null && skills.IsUnlocked(trait.Slot) && book.CanLearn(trait))
                {
                    traits.Add(LevelUpCardText.Trait(hero, book, trait));
                }
            }

            foreach (SkillSlot slot in SkillRankSlots)
            {
                if (skills.CanRankUp(slot))
                {
                    pool.Add(LevelUpCardText.Skill(hero, skills, slot));
                }
            }
        }

        HeroUpgrades upgrades = HeroUpgrades.Current;
        if (upgrades != null && upgrades.Data != null)
        {
            foreach (HeroUpgrade upgrade in StatUpgrades)
            {
                if (upgrades.CanAdd(hero.Class, upgrade))
                {
                    pool.Add(LevelUpCardText.Stat(hero, upgrades, upgrade));
                }
            }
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
}
