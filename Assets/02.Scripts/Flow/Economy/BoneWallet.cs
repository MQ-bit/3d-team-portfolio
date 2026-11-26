using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 뼈 지갑 (11/23 성장 개편). 플레이어 몸에 붙고(PlayerSpawner), 파티 공용이다: 동료가 주운 뼈도 여기로 들어온다.
    /// - Bones: 지금 가진 뼈. TotalCollected: 이번 판에 모은 뼈(쓴 것 포함, 난이도 기준).
    /// - 스킬 해금: Q·E·R은 누적 획득량으로 자동 해금되며 파티가 공유한다.
    /// - 특성·동료 구출도 이 지갑에서 낸다.
    /// 예전 레벨 시스템(ILeveling)을 쓰던 코드가 그대로 돌도록 ILeveling을 구현한다:
    /// Level은 항상 1(레벨 피해·체력 성장 없음), TraitPoints는 지금 가진 뼈, TrySpendTraitPoints는 뼈를 쓴다.
    /// 가격은 BoneEconomyData. 판마다 새로 만들어지므로 따로 초기화하지 않는다.
    /// </summary>
    public sealed class BoneWallet : MonoBehaviour, ILeveling
    {
        private readonly HashSet<SkillSlot> _unlocked = new HashSet<SkillSlot>();
        private readonly Dictionary<(ClassType, BoneUpgrade), int> _upgradeRanks = new();
        private BoneEconomyData _economy;

        /// <summary>지금 판의 지갑 (플레이어). 없으면 예전 레벨 규칙(시험 씬)으로 돈다.</summary>
        public static BoneWallet Current { get; private set; }

        public BoneEconomyData Economy => _economy;
        public int Bones { get; private set; }
        public int TotalCollected { get; private set; }

        /// <summary>스킬을 열 때마다 1씩 오른다 (스킬북이 바뀐 것을 알아채는 데 쓴다).</summary>
        public int UnlockVersion { get; private set; }

        /// <summary>뼈 수·해금이 바뀐 뒤 (UI).</summary>
        public event Action Changed;

        /// <summary>뼈를 얻었을 때 (얻은 양). 화면 연출이 듣는다.</summary>
        public event Action<int> Gained;

        // ── ILeveling (예전 코드 호환) ──
        public int Level => 1;
        public int SkillPoints => 0;
        public int TraitPoints => Bones;
        public bool TrySpendSkillPoint() => false;
        public bool TrySpendTraitPoints(int cost) => TrySpend(cost);

        public void Init(BoneEconomyData economy)
        {
            _economy = economy;
            Current = this;
            RefreshUnlocks();
            Changed?.Invoke();
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
            }
        }

        public void Add(int amount)
        {
            if (amount <= 0)
            {
                return;
            }

            Bones += amount;
            TotalCollected += amount;
            if (RefreshUnlocks())
            {
                SoundManager.Play(SoundId.UI_LevelUp, transform.position);
            }

            Gained?.Invoke(amount);
            Changed?.Invoke();
        }

        public bool CanAfford(int cost) => cost <= Bones;

        public bool TrySpend(int cost)
        {
            if (cost < 0 || cost > Bones)
            {
                return false;
            }

            Bones -= cost;
            Changed?.Invoke();
            return true;
        }

        internal int UpgradeRank(ClassType heroClass, BoneUpgrade upgrade) =>
            _upgradeRanks.TryGetValue((heroClass, upgrade), out int rank) ? rank : 0;

        internal float UpgradeBonus(ClassType heroClass, BoneUpgrade upgrade) =>
            _economy != null ? _economy.UpgradeBonus(upgrade, UpgradeRank(heroClass, upgrade)) : 0f;

        internal bool TryQuoteUpgrades(ClassType heroClass, IReadOnlyDictionary<BoneUpgrade, int> upgrades, out int cost)
        {
            cost = 0;
            if (_economy == null || upgrades.Count == 0)
            {
                return false;
            }

            long total = 0;
            foreach ((BoneUpgrade upgrade, int count) in upgrades)
            {
                int rank = UpgradeRank(heroClass, upgrade);
                if (count <= 0 || count > _economy.UpgradeMaxRank - rank)
                {
                    return false;
                }

                for (int i = 0; i < count; i++)
                {
                    int rankCost = _economy.UpgradeCost(rank + i);
                    if (rankCost < 0)
                    {
                        return false;
                    }

                    total += rankCost;
                }
            }

            if (total > int.MaxValue)
            {
                return false;
            }

            cost = (int)total;
            return true;
        }

        internal bool TryApplyUpgrades(GameObject hero, IReadOnlyDictionary<BoneUpgrade, int> upgrades)
        {
            if (this != Current || !Party.TryGetMember(hero, out PartyMember member)
                || !TryQuoteUpgrades(member.Class, upgrades, out int cost) || !CanAfford(cost))
            {
                return false;
            }

            ClassType heroClass = member.Class;
            Health health = null;
            if (upgrades.ContainsKey(BoneUpgrade.MaxHealth) && !hero.TryGetComponent(out health))
            {
                return false;
            }

            float previousHealthBonus = UpgradeBonus(heroClass, BoneUpgrade.MaxHealth);
            float previousRecovery = UpgradeBonus(heroClass, BoneUpgrade.SkillRecovery);
            Bones -= cost;
            foreach ((BoneUpgrade upgrade, int count) in upgrades)
            {
                _upgradeRanks[(heroClass, upgrade)] = UpgradeRank(heroClass, upgrade) + count;
            }

            if (health != null)
            {
                float increase = UpgradeBonus(heroClass, BoneUpgrade.MaxHealth) - previousHealthBonus;
                health.SetMaxHp(health.Max + increase);
            }

            if (upgrades.ContainsKey(BoneUpgrade.SkillRecovery) && hero.TryGetComponent(out SkillCooldowns cooldowns))
            {
                float recovery = UpgradeBonus(heroClass, BoneUpgrade.SkillRecovery);
                cooldowns.ScaleRunningSkillCooldowns((1f - recovery) / (1f - previousRecovery));
            }

            Changed?.Invoke();
            return true;
        }

        // ── 스킬 해금 ──

        public bool IsUnlocked(SkillSlot slot) => !BoneEconomyData.HasUnlockThreshold(slot) || _unlocked.Contains(slot);

        private bool RefreshUnlocks()
        {
            if (_economy == null)
            {
                return false;
            }

            bool unlocked = false;
            foreach (SkillSlot slot in BoneEconomyData.ProgressionSlots)
            {
                if (TotalCollected >= _economy.GetSkillUnlockThreshold(slot) && _unlocked.Add(slot))
                {
                    UnlockVersion++;
                    unlocked = true;
                }
            }

            return unlocked;
        }

        /// <summary>그 칸의 특성을 처음 사는 가격 (뼈).</summary>
        public int GetTraitCost(SkillSlot slot) => _economy != null ? _economy.GetTraitCost(slot) : 0;

        /// <summary>모은 뼈로 본 난이도 0~1.</summary>
        public float Difficulty => _economy != null ? _economy.GetDifficulty(TotalCollected) : 0f;
    }
}
