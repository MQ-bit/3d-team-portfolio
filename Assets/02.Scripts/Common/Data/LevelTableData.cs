using System;
using UnityEngine;

namespace BoneBreaker
{
    [Serializable]
    public struct LevelEntry
    {
        public int Level;
        /// <summary>이 레벨이 되는 진행률 (0~1).</summary>
        public float ProgressThreshold;
        public int SkillPoints;
        public int TraitPoints;
    }

    /// <summary>
    /// 레벨 1~20 표와 해금·랭크·성장 규칙 (직업별 기획서 6장). 진행률로 레벨을 정하고 레벨을 한 번에 여러 단계 넘겨도
    /// 지나간 레벨의 포인트를 모두 지급할 수 있게 레벨마다 한 줄씩 둔다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Level Table", fileName = "LevelTable")]
    public class LevelTableData : ScriptableObject
    {
        [SerializeField] private LevelEntry[] _levels = CreateDefaultLevels();
        [Tooltip("Q·E 중 하나를 고르는 레벨")]
        [SerializeField] private int _firstChoiceLevel = 2;
        [Tooltip("나머지 Q·E가 자동 해금되는 레벨")]
        [SerializeField] private int _secondUnlockLevel = 3;
        [SerializeField] private int _rUnlockLevel = 6;
        [Tooltip("Q·E의 2~5랭크에 필요한 레벨")]
        [SerializeField] private int[] _qeRankLevels = { 5, 7, 9, 11 };
        [Tooltip("R의 2~3랭크에 필요한 레벨")]
        [SerializeField] private int[] _rRankLevels = { 11, 16 };
        [Tooltip("레벨당 최대 체력 증가 (Lv. 1 기본값 기준)")]
        [SerializeField] private float _hpGrowthPerLevel = 0.015f;
        [Tooltip("레벨당 평타·강공격 피해 증가")]
        [SerializeField] private float _basicDamageGrowthPerLevel = 0.01f;

        public int MaxLevel => _levels.Length;
        public int FirstChoiceLevel => _firstChoiceLevel;
        public int SecondUnlockLevel => _secondUnlockLevel;
        public int RUnlockLevel => _rUnlockLevel;

        /// <summary>레벨 1~MaxLevel의 한 줄. 범위를 벗어나면 가장 가까운 줄.</summary>
        public LevelEntry GetEntry(int level)
        {
            return _levels[Mathf.Clamp(level, 1, _levels.Length) - 1];
        }

        /// <summary>진행률(0~1)에 해당하는 레벨. 진행률은 줄어들지 않는 값이라고 가정한다.</summary>
        public int GetLevelForProgress(float progress)
        {
            int level = 1;
            for (int i = 0; i < _levels.Length; i++)
            {
                if (progress >= _levels[i].ProgressThreshold)
                {
                    level = _levels[i].Level;
                }
            }

            return level;
        }

        /// <summary>Lv. 1 기본값에 곱하는 최대 체력 배율: 1 + 0.015 × (레벨 − 1).</summary>
        public float GetHpMultiplier(int level)
        {
            return 1f + _hpGrowthPerLevel * (Mathf.Clamp(level, 1, MaxLevel) - 1);
        }

        /// <summary>평타·강공격 기본 피해에 곱하는 배율: 1 + 0.01 × (레벨 − 1).</summary>
        public float GetBasicDamageMultiplier(int level)
        {
            return 1f + _basicDamageGrowthPerLevel * (Mathf.Clamp(level, 1, MaxLevel) - 1);
        }

        /// <summary>해당 랭크가 되기 위해 필요한 레벨. 2랭크 이상의 Q·E·R만 해당하고, 그 외는 -1.</summary>
        public int GetRankRequiredLevel(SkillSlot slot, int rank)
        {
            int[] levels = slot == SkillSlot.R ? _rRankLevels : slot == SkillSlot.Q || slot == SkillSlot.E ? _qeRankLevels : null;
            int index = rank - 2;
            if (levels == null || index < 0 || index >= levels.Length)
            {
                return -1;
            }

            return levels[index];
        }

        private static LevelEntry[] CreateDefaultLevels()
        {
            // Lv. 2~5는 5%p마다, Lv. 6~10은 6%p마다 (Lv. 6 = 26%), Lv. 11~20은 4%p마다 (Lv. 20 = 90%)
            float[] thresholds =
            {
                0f, 0.05f, 0.10f, 0.15f, 0.20f, 0.26f, 0.32f, 0.38f, 0.44f, 0.50f,
                0.54f, 0.58f, 0.62f, 0.66f, 0.70f, 0.74f, 0.78f, 0.82f, 0.86f, 0.90f
            };
            int[] skillPointLevels = { 5, 7, 8, 9, 11, 12, 14, 16, 17, 18 };
            var levels = new LevelEntry[thresholds.Length];
            for (int i = 0; i < levels.Length; i++)
            {
                int level = i + 1;
                levels[i].Level = level;
                levels[i].ProgressThreshold = thresholds[i];
                levels[i].SkillPoints = Array.IndexOf(skillPointLevels, level) >= 0 ? 1 : 0;
                levels[i].TraitPoints = GetDefaultTraitPoints(level);
            }

            return levels;
        }

        private static int GetDefaultTraitPoints(int level)
        {
            switch (level)
            {
                case 4: return 2;
                case 7: return 3;
                case 10: return 4;
                case 13: return 3;
                case 16: return 4;
                case 20: return 4;
                default: return 0;
            }
        }
    }
}
