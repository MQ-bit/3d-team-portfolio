using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 파티 능력치 강화 단계 (11/26, 송재현). 뼈 지갑에 있던 능력치 투자 효과만 떼어 왔다: 무엇으로 사는지는 없다.
    /// 단계는 직업마다 따로 쌓이고(같은 직업 = 같은 캐릭터), 효과는 HeroUpgradeData(가안).
    /// - 효과 읽기: Bonus(직업, 종류). CombatEvents(평타·스킬 피해), SkillCooldowns(스킬 대기), ClassResource·MageOrbMana(자원)가 읽는다.
    /// - 단계 올리기: TryAddRanks(캐릭터, 종류, 수). 최대 체력은 바로 늘리고, 돌고 있는 스킬 대기는 새 비율로 줄인다.
    ///   레벨업 증강 선택(김문규 님 작업 예정)이 이것을 부르면 된다. 지금은 아무도 부르지 않아 모든 단계가 0이다.
    /// 플레이어 몸에 붙고(PlayerSpawner) 판마다 새로 만들어진다.
    /// </summary>
    public sealed class HeroUpgrades : MonoBehaviour
    {
        private readonly Dictionary<(ClassType, HeroUpgrade), int> _ranks = new Dictionary<(ClassType, HeroUpgrade), int>();
        private HeroUpgradeData _data;

        /// <summary>지금 판의 강화 단계. 없으면(시험 씬 등) 모든 효과 0.</summary>
        public static HeroUpgrades Current { get; private set; }

        public HeroUpgradeData Data => _data;
        /// <summary>단계가 바뀐 뒤 (UI).</summary>
        public event Action Changed;

        public void Init(HeroUpgradeData data)
        {
            _data = data;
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

        public int Rank(ClassType heroClass, HeroUpgrade upgrade) =>
            _ranks.TryGetValue((heroClass, upgrade), out int rank) ? rank : 0;

        public float Bonus(ClassType heroClass, HeroUpgrade upgrade) =>
            _data != null ? _data.Bonus(upgrade, Rank(heroClass, upgrade)) : 0f;

        /// <summary>지금 판의 효과 (Current가 없으면 0). 효과를 읽는 쪽이 쓰는 지름길.</summary>
        public static float CurrentBonus(ClassType heroClass, HeroUpgrade upgrade) =>
            Current != null ? Current.Bonus(heroClass, upgrade) : 0f;

        // 단계 상한은 없다 (11/27). 데이터가 없거나 올릴 단계가 0 이하면 올릴 수 없다
        public bool CanAdd(ClassType heroClass, HeroUpgrade upgrade, int count = 1) =>
            _data != null && count > 0;

        /// <summary>hero(파티원)의 강화를 count단계 올린다. 파티원이 아니면 false.</summary>
        public bool TryAddRanks(GameObject hero, HeroUpgrade upgrade, int count = 1)
        {
            if (hero == null || !Party.TryGetMember(hero, out PartyMember member) || !CanAdd(member.Class, upgrade, count))
            {
                return false;
            }

            ClassType heroClass = member.Class;
            float previousHealth = Bonus(heroClass, HeroUpgrade.MaxHealth);
            float previousRecovery = Bonus(heroClass, HeroUpgrade.SkillRecovery);
            float previousCapacity = Bonus(heroClass, HeroUpgrade.ResourceCapacity);
            _ranks[(heroClass, upgrade)] = Rank(heroClass, upgrade) + count;

            if (upgrade == HeroUpgrade.MaxHealth && hero.TryGetComponent(out Health health))
            {
                // 늘어난 최대 체력만큼 현재 체력도 실제로 회복한다 (SetMaxHp는 비율만 유지해 일부만 오른다)
                float before = health.Current;
                float added = Bonus(heroClass, HeroUpgrade.MaxHealth) - previousHealth;
                health.SetMaxHp(health.Max + added);
                health.Heal(before + added - health.Current);
                RecoveryBurst.Play(hero.transform, RecoveryBurst.HealthColor, _data.RecoveryGlowMaterial);
            }

            // 11/28: 최대 자원도 늘어난 만큼 지금 자원을 채우고 직업색으로 회복 연출을 띄운다
            if (upgrade == HeroUpgrade.ResourceCapacity)
            {
                float added = Bonus(heroClass, HeroUpgrade.ResourceCapacity) - previousCapacity;
                if (hero.TryGetComponent(out MageOrbMana mana))
                {
                    mana.RestoreMana(added);
                }
                else if (hero.TryGetComponent(out ClassResource resource))
                {
                    resource.Restore(added);
                }

                RecoveryBurst.Play(hero.transform, ResourceColor(heroClass), _data.RecoveryGlowMaterial);
            }

            if (upgrade == HeroUpgrade.SkillRecovery && hero.TryGetComponent(out SkillCooldowns cooldowns))
            {
                float recovery = Bonus(heroClass, HeroUpgrade.SkillRecovery);
                cooldowns.ScaleRunningSkillCooldowns((1f - recovery) / Mathf.Max(0.01f, 1f - previousRecovery));
            }

            Changed?.Invoke();
            return true;
        }

        // 자원 회복 연출 색: 레벨업 카드·HUD 자원 구슬과 같은 직업색 (연출 값)
        private static Color ResourceColor(ClassType heroClass) => heroClass switch
        {
            ClassType.Berserker => new Color(0.90f, 0.42f, 0.16f),
            ClassType.Crossbow => new Color(0.26f, 0.72f, 0.62f),
            _ => new Color(0.45f, 0.62f, 1f),
        };
    }
}
