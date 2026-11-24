using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 뼈 지갑 (11/23 성장 개편). 플레이어 몸에 붙고(PlayerSpawner), 파티 공용이다: 동료가 주운 뼈도 여기로 들어온다.
    /// - Bones: 지금 가진 뼈. TotalCollected: 이번 판에 모은 뼈(쓴 것 포함, 난이도 기준).
    /// - 스킬 해금: Q·E·R은 처음엔 잠겨 있고 뼈로 산다. 산 스킬은 동료도 쓸 수 있다 (SkillBook이 Current를 본다).
    /// - 특성·동료 구출도 이 지갑에서 낸다.
    /// 예전 레벨 시스템(ILeveling)을 쓰던 코드가 그대로 돌도록 ILeveling을 구현한다:
    /// Level은 항상 1(레벨 피해·체력 성장 없음), TraitPoints는 지금 가진 뼈, TrySpendTraitPoints는 뼈를 쓴다.
    /// 가격은 BoneEconomyData. 판마다 새로 만들어지므로 따로 초기화하지 않는다.
    /// </summary>
    public sealed class BoneWallet : MonoBehaviour, ILeveling
    {
        private readonly HashSet<SkillSlot> _unlocked = new HashSet<SkillSlot>();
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

        // ── 스킬 해금 ──

        public bool IsUnlocked(SkillSlot slot) => !BoneEconomyData.IsPurchasable(slot) || _unlocked.Contains(slot);

        public int GetUnlockCost(SkillSlot slot) => _economy != null ? _economy.GetSkillCost(slot) : 0;

        /// <summary>뼈를 내고 스킬을 연다. 이미 열려 있거나 뼈가 모자라면 false.</summary>
        public bool TryUnlock(SkillSlot slot)
        {
            if (IsUnlocked(slot) || !TrySpend(GetUnlockCost(slot)))
            {
                return false;
            }

            _unlocked.Add(slot);
            UnlockVersion++;
            SoundManager.Play(SoundId.UI_LevelUp, transform.position);
            Debug.Log($"[BoneWallet] {slot} 해금 (남은 뼈 {Bones})", this);
            Changed?.Invoke();
            return true;
        }

        /// <summary>그 칸의 특성을 처음 사는 가격 (뼈).</summary>
        public int GetTraitCost(SkillSlot slot) => _economy != null ? _economy.GetTraitCost(slot) : 0;

        /// <summary>모은 뼈로 본 난이도 0~1.</summary>
        public float Difficulty => _economy != null ? _economy.GetDifficulty(TotalCollected) : 0f;
    }
}
