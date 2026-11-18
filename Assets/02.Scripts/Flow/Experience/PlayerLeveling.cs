using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 플레이어 레벨 (JH23-1~3). 경험치를 받아 ExperienceData의 레벨별 필요 경험치에 따라 Lv. 1~최대로 올린다.
    /// 한 번에 여러 단계를 넘어도 지나간 레벨마다 특성 포인트(LevelTableData)를 모두 준다.
    /// 레벨이 오르면 GameEvents.LevelChanged를 올리고(스킬 해금 쪽이 듣는다), 파티 전원의 최대 체력을 레벨 배율로 올린다
    /// (현재 체력 비율 유지, 동료도 플레이어 레벨로 같은 성장). 평타·강공격 피해 배율은 공격 코드가 LevelTableData에서 읽는다.
    /// 플레이어 프리팹을 고치지 않도록 PlayerSpawner가 만들 때 붙이고 Init한다.
    /// 스킬 포인트는 11/13 회의로 폐지되어 항상 0이다 (ILeveling 정리는 팀 요청 후).
    /// </summary>
    public sealed class PlayerLeveling : MonoBehaviour, ILeveling
    {
        // 연출 값
        private const float LevelUpVfxSeconds = 3f;

        private readonly Dictionary<IHealth, float> _baseMaxHp = new Dictionary<IHealth, float>();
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
        public float BasicDamageMultiplier => _table != null ? _table.GetBasicDamageMultiplier(Level) : 1f;

        public int SkillPoints => 0;
        public int TraitPoints { get; private set; }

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

        private void OnEnable() => GameEvents.CompanionJoined += OnCompanionJoined;
        private void OnDisable() => GameEvents.CompanionJoined -= OnCompanionJoined;

        // 나중에 합류한 동료도 지금 레벨의 체력 성장을 받는다
        private void OnCompanionJoined(ClassType classType) => ApplyHpGrowth();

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
                TraitPoints += _table != null ? _table.GetEntry(Level).TraitPoints : 0;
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
            ApplyHpGrowth();
            GameEvents.RaiseLevelChanged(Level);
            if (_levelUpVfx != null)
            {
                GameObject vfx = Instantiate(_levelUpVfx, transform.position, Quaternion.identity, transform);
                Destroy(vfx, LevelUpVfxSeconds);
            }

            Debug.Log($"[PlayerLeveling] Lv. {Level} (특성 포인트 {TraitPoints})", this);
        }

        // 파티 전원의 최대 체력 = 처음 최대 체력 × 레벨 배율 (Health.SetMaxHp가 현재 체력 비율을 유지한다)
        private void ApplyHpGrowth()
        {
            if (_table == null)
            {
                return;
            }

            float multiplier = _table.GetHpMultiplier(Level);
            foreach (PartyMember member in Party.Members)
            {
                IHealth health = member.Health;
                if (health == null)
                {
                    continue;
                }

                if (!_baseMaxHp.TryGetValue(health, out float baseMax))
                {
                    baseMax = health.Max;
                    _baseMaxHp[health] = baseMax;
                }

                health.SetMaxHp(baseMax * multiplier);
            }
        }
    }
}
