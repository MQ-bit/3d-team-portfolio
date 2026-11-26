using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 플레이어 레벨 (JH23-1~3). 경험치를 받아 ExperienceData의 레벨별 필요 경험치에 따라 Lv. 1~최대로 올린다.
    /// 한 번에 여러 단계를 넘어도 지나간 레벨마다 특성 포인트(LevelTableData)를 모두 준다.
    /// 레벨이 오르면 GameEvents.LevelChanged를 올린다 (스킬 해금 쪽이 듣고, 레벨업 증강 선택도 여기에 붙인다).
    /// 11/26: 레벨에 따른 최대 체력·평타 피해 자동 성장은 뺐다. 성장은 능력치 강화(HeroUpgrades)·특성·스킬 해금으로 한다.
    /// 플레이어 프리팹을 고치지 않도록 PlayerSpawner가 만들 때 붙이고 Init한다.
    /// 스킬 포인트는 11/13 회의로 폐지되어 항상 0이다 (ILeveling 정리는 팀 요청 후).
    /// </summary>
    public sealed class PlayerLeveling : MonoBehaviour, ILeveling
    {
        // 연출 값
        private const float LevelUpVfxSeconds = 3f;

        private ExperienceData _data;
        private LevelTableData _table;
        private GameObject _levelUpVfx;

        public int Level { get; private set; } = 1;
        /// <summary>지금 레벨 안에서 모은 경험치.</summary>
        public int Exp { get; private set; }
        /// <summary>다음 레벨까지 필요한 경험치. 최대 레벨이면 0.</summary>
        public int ExpToNext => _data != null && Level < MaxLevel ? _data.GetExpToNext(Level) : 0;
        /// <summary>다음 레벨까지 진행 (0~1). 최대 레벨이면 1.</summary>
        public float LevelProgress => ExpToNext > 0 ? Mathf.Clamp01((float)Exp / ExpToNext) : 1f;
        public int MaxLevel => _data == null ? 1 : _table != null ? Mathf.Min(_data.MaxLevel, _table.MaxLevel) : _data.MaxLevel;

        /// <summary>평타·강공격 기본 피해에 곱하는 레벨 배율 (CombatEvents.Deal이 파티 전원의 공격에 곱한다).</summary>

        public int SkillPoints => 0;
        public int TraitPoints { get; private set; }

        /// <summary>레벨업 때 특성 포인트를 줄지. 임시 증강(TempAugments)이 켜지면 false (특성은 증강으로만 얻는다).</summary>
        public bool GrantTraitPoints { get; set; } = true;

        public event Action Changed;

        public void Init(ExperienceData data, LevelTableData table, GameObject levelUpVfx)
        {
            _data = data;
            _table = table;
            _levelUpVfx = levelUpVfx;
            if (_data == null)
            {
                Debug.LogError($"[PlayerLeveling] {name}: ExperienceData가 없어 레벨이 오르지 않습니다.", this);
            }
        }

        /// <summary>경험치를 더한다. 필요 경험치를 넘을 때마다 레벨을 올린다.</summary>
        public void AddExp(int amount)
        {
            if (amount <= 0 || _data == null || Level >= MaxLevel)
            {
                return;
            }

            Exp += amount;
            int gained = 0;
            while (Level < MaxLevel && Exp >= ExpToNext)
            {
                Exp -= ExpToNext;
                Level++;
                gained++;
                TraitPoints += GrantTraitPoints && _table != null ? _table.GetEntry(Level).TraitPoints : 0;
            }

            if (Level >= MaxLevel)
            {
                Exp = 0;
            }

            if (gained > 0)
            {
                OnLeveledUp();
            }

            Changed?.Invoke();
        }

        /// <summary>디버그: 다음 레벨까지 남은 경험치를 한 번에 준다.</summary>
        public void AddExpToNextLevel() => AddExp(ExpToNext - Exp);

        public bool TrySpendSkillPoint() => false;

        public bool TrySpendTraitPoints(int cost)
        {
            if (cost <= 0 || cost > TraitPoints)
            {
                return false;
            }

            TraitPoints -= cost;
            Changed?.Invoke();
            return true;
        }

        private void OnLeveledUp()
        {
            GameEvents.RaiseLevelChanged(Level);
            if (_levelUpVfx != null)
            {
                GameObject vfx = Instantiate(_levelUpVfx, transform.position, Quaternion.identity, transform);
                Destroy(vfx, LevelUpVfxSeconds);
            }

            Debug.Log($"[PlayerLeveling] Lv. {Level} (특성 포인트 {TraitPoints})", this);
        }
    }
}
