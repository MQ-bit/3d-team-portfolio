using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 플레이테스트용 임시 증강 (11/26, 송재현). 김문규 님 증강 시스템이 들어오면 지운다.
    /// - Q·E·R은 SkillRules의 레벨에 그대로 열린다 (Q 2 · E 3 · R 6).
    /// - ExperienceData.AugmentSteps 표의 레벨이 되면 그 칸(좌클릭 5 · 우클릭 9 · 패시브 11 · Q 13 · E 15 · Space 17 · R 20)의
    ///   특성만 카드로 띄우고, 고른 특성을 조종 중인 영웅이 무료로 배운다 (TraitBook.TryGrant, 이미 고른 칸이면 TrySelect로 교체).
    ///   표에 없는 레벨은 카드가 없다. 고른 칸은 책·스킬 바에서 그 칸 안의 다른 특성으로 무료 교체된다.
    /// - 켜져 있는 동안 레벨업 특성 포인트는 주지 않는다 (특성은 증강으로만 얻는다).
    /// - 카드 UI는 김문규 님 UI_LevelUpReward. 다른 창이 시간을 멈춘 동안(튜토리얼 등)에는 닫힐 때까지 기다렸다 띄운다.
    /// 수치(켜기, 카드 수, 레벨 표)는 ExperienceData. PlayerSpawner가 플레이어에 붙인다.
    /// </summary>
    public sealed class TempAugments : MonoBehaviour
    {
        private readonly Queue<SkillSlot> _pending = new Queue<SkillSlot>();
        private readonly List<UI_LevelUpReward.Option> _options = new List<UI_LevelUpReward.Option>();
        private readonly List<TraitData> _picks = new List<TraitData>();
        private ExperienceData _data;
        private UI_LevelUpReward _cards;
        private TraitBook _pickBook;
        private int _lastLevel = 1;

        public void Init(ExperienceData data, PlayerLeveling leveling)
        {
            _data = data;
            if (leveling != null)
            {
                leveling.GrantTraitPoints = false;
                _lastLevel = leveling.Level;
            }
        }

        private void OnEnable() => GameEvents.LevelChanged += OnLevelChanged;

        private void OnDisable() => GameEvents.LevelChanged -= OnLevelChanged;

        // 한 번에 여러 레벨을 넘으면 지나간 레벨마다 표를 본다
        private void OnLevelChanged(int level)
        {
            if (_data != null)
            {
                for (int l = _lastLevel + 1; l <= level; l++)
                {
                    foreach (AugmentStep step in _data.AugmentSteps)
                    {
                        if (step.Level == l)
                        {
                            _pending.Enqueue(step.Slot);
                        }
                    }
                }
            }

            _lastLevel = Mathf.Max(_lastLevel, level);
        }

        private void Update()
        {
            if (_pending.Count == 0 || (_cards != null && _cards.IsOpen) || TimeControl.IsPaused || Time.timeScale <= 0f)
            {
                return;
            }

            SkillSlot slot = _pending.Peek();
            if (!BuildOptions(slot, out string heroName, out ClassType heroClass))
            {
                _pending.Dequeue();   // 이 칸에 고를 특성이 없다: 건너뛴다
                return;
            }

            if (_cards == null)
            {
                _cards = gameObject.AddComponent<UI_LevelUpReward>();
            }

            if (_cards.Show(heroName, heroClass, _options, OnSelected))
            {
                _pending.Dequeue();
            }
        }

        private void OnSelected(UI_LevelUpReward.Option option)
        {
            int index = _options.IndexOf(option);
            if (_pickBook == null || index < 0 || index >= _picks.Count)
            {
                return;
            }

            TraitData trait = _picks[index];
            if (!_pickBook.TryGrant(trait))
            {
                _pickBook.TrySelect(trait);   // 이미 고른 칸이면 그 칸 안에서 바꾼다
            }
        }

        // 조종 중인 영웅의 그 칸 특성만 카드로 만든다 (무작위 순서, 최대 AugmentChoices장)
        private bool BuildOptions(SkillSlot slot, out string heroName, out ClassType heroClass)
        {
            heroName = string.Empty;
            heroClass = ClassType.Berserker;
            _options.Clear();
            _picks.Clear();
            _pickBook = null;
            GameObject hero = PartyControl.Controlled;
            if (hero == null || !hero.TryGetComponent(out TraitBook book) || !hero.TryGetComponent(out PlayerMovement movement)
                || movement.ClassStats == null)
            {
                return false;
            }

            foreach (TraitData trait in book.Traits)
            {
                if (trait != null && trait.Slot == slot && !book.IsActive(trait))
                {
                    _picks.Add(trait);
                }
            }

            for (int i = _picks.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (_picks[i], _picks[j]) = (_picks[j], _picks[i]);
            }

            int count = Mathf.Min(_picks.Count, _data != null ? _data.AugmentChoices : 3);
            if (count == 0)
            {
                return false;
            }

            _picks.RemoveRange(count, _picks.Count - count);
            ClassStatsData stats = movement.ClassStats;
            MageOrbMana mana = hero.GetComponent<MageOrbMana>();
            string skillName = UI_SkillBar.GetName(stats, slot, mana) ?? string.Empty;
            Sprite icon = UI_SkillBar.GetIcon(stats, slot, mana);
            foreach (TraitData trait in _picks)
            {
                _options.Add(new UI_LevelUpReward.Option(UI_LevelUpReward.RewardKind.Trait, icon, trait.DisplayName,
                    $"{SlotLabel(slot)} · {skillName}", trait.Description));
            }

            _pickBook = book;
            heroClass = stats.ClassType;
            heroName = heroClass switch
            {
                ClassType.Berserker => "Berserker",
                ClassType.Crossbow => "Rogue",
                _ => "Mage",
            };
            return true;
        }

        private static string SlotLabel(SkillSlot slot) => slot switch
        {
            SkillSlot.Basic => "좌클릭",
            SkillSlot.Heavy => "우클릭",
            SkillSlot.Dodge => "Space",
            SkillSlot.Passive => "패시브",
            _ => slot.ToString(),
        };
    }
}
