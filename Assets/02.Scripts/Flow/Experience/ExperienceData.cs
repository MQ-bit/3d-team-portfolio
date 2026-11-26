using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 경험치 수치 (JH23-1). 레벨별 필요 경험치, 적 종류별 경험치, 경험치 뼛조각(구슬)과 풀 설정.
    /// 기획서에 수치가 없어서 모두 가안이다. 특성 포인트·체력 성장은 LevelTableData를 쓴다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Experience Data", fileName = "ExperienceData")]
    public class ExperienceData : ScriptableObject
    {
        [Header("레벨 (가안)")]
        [Tooltip("가안. [0] = Lv. 1→2에 필요한 경험치, [1] = Lv. 2→3 … 길이 + 1이 최대 레벨")]
        [SerializeField] private int[] _expToNextLevel = CreateDefaultCurve();

        [Header("적 처치 경험치 (가안)")]
        [Tooltip("가안. 적 종류별 경험치와 구슬 수 (11/26: 잡몹 1개, 특수 몹은 3~5개). 구슬 수가 0이면 아래 조각 규칙으로 나눈다")]
        [SerializeField]
        private EnemyExp[] _enemyExp =
        {
            new EnemyExp(EnemyType.Minion, 4),
            new EnemyExp(EnemyType.Rogue, 25),
            new EnemyExp(EnemyType.Brute, 40)
        };

        [Header("뼛조각 (가안)")]
        [Tooltip("적 하나가 떨어뜨리는 최대 조각 수. 경험치를 나눠 담는다")]
        [SerializeField, Min(1)] private int _maxShardsPerDrop = 3;
        [Tooltip("조각 하나에 담는 최소 경험치. 경험치가 적으면 조각 수를 줄인다")]
        [SerializeField, Min(1)] private int _minExpPerShard = 2;
        [Tooltip("떨어질 때 흩어지는 거리 (m)")]
        [SerializeField] private float _scatterRadius = 1.4f;
        [Tooltip("흩어지는 데 걸리는 시간 (초). 이 동안은 줍지 않는다")]
        [SerializeField] private float _scatterSeconds = 0.35f;
        [Tooltip("가안. 흩어진 뒤 이 시간(초) 동안 그 자리에 떠 있고, 가까이 있어도 빨려 가지 않는다. 0이면 흩어지자마자 끌려간다 (11/23: 0.3, 떨어진 뼈 모양이 보이게)")]
        [SerializeField, Min(0f)] private float _restSeconds = 1.2f;
        [Tooltip("이 거리(m) 안에 파티원이 오면 빨려 간다")]
        [SerializeField] private float _magnetRadius = 5f;
        [Tooltip("이 거리(m) 안에 닿으면 줍는다")]
        [SerializeField] private float _pickupRadius = 0.7f;
        [Tooltip("빨려 가는 가속도 (m/s²)와 최고 속도 (m/s)")]
        [SerializeField] private float _magnetAcceleration = 40f;
        [SerializeField] private float _magnetMaxSpeed = 18f;
        [Tooltip("아무도 줍지 않으면 이 시간(초) 뒤 거리와 상관없이 플레이어에게 날아간다 (11/26 가안 0.5: 떨어지자마자 빨려 들어오게)")]
        [SerializeField] private float _autoCollectSeconds = 8f;

        [Header("풀 (가안)")]
        [Tooltip("시작할 때 미리 만들어 두는 조각 수")]
        [SerializeField, Min(0)] private int _poolPrewarm = 60;
        [Tooltip("동시에 나와 있을 수 있는 최대 조각 수. 넘으면 가장 가까운 조각에 경험치를 더한다")]
        [SerializeField, Min(1)] private int _maxActiveShards = 150;

        [Header("임시 증강 (11/26 플레이테스트용, 가안)")]
        [Tooltip("켜면 아래 표의 레벨에 그 칸의 특성 카드를 골라 무료로 배우고, 특성 포인트는 주지 않는다 (TempAugments)")]
        [SerializeField] private bool _tempAugments = true;
        [Tooltip("가안. 레벨업 때 띄우는 특성 카드 수 (최대 3)")]
        [SerializeField, Range(1, 3)] private int _augmentChoices = 3;
        [Tooltip("가안 (11/26). 이 레벨이 되면 그 칸의 특성 중에서만 고른다. Q·E·R 해금 레벨은 SkillRules")]
        [SerializeField]
        private AugmentStep[] _augmentSteps =
        {
            new AugmentStep(5, SkillSlot.Basic),
            new AugmentStep(9, SkillSlot.Heavy),
            new AugmentStep(11, SkillSlot.Passive),
            new AugmentStep(13, SkillSlot.Q),
            new AugmentStep(15, SkillSlot.E),
            new AugmentStep(17, SkillSlot.Dodge),
            new AugmentStep(20, SkillSlot.R),
        };

        public int MaxLevel => _expToNextLevel.Length + 1;
        public int MaxShardsPerDrop => _maxShardsPerDrop;
        public int MinExpPerShard => _minExpPerShard;
        public float ScatterRadius => _scatterRadius;
        public float ScatterSeconds => _scatterSeconds;
        public float RestSeconds => _restSeconds;
        public float MagnetRadius => _magnetRadius;
        public float PickupRadius => _pickupRadius;
        public float MagnetAcceleration => _magnetAcceleration;
        public float MagnetMaxSpeed => _magnetMaxSpeed;
        public float AutoCollectSeconds => _autoCollectSeconds;
        public int PoolPrewarm => _poolPrewarm;
        public int MaxActiveShards => _maxActiveShards;
        public bool TempAugments => _tempAugments;
        public int AugmentChoices => _augmentChoices;
        public IReadOnlyList<AugmentStep> AugmentSteps => _augmentSteps ?? System.Array.Empty<AugmentStep>();

        /// <summary>적 종류별 구슬 수. 표에 없거나 0이면 0 (조각 규칙으로 나눈다).</summary>
        public int GetEnemyOrbs(EnemyType type)
        {
            foreach (EnemyExp entry in _enemyExp)
            {
                if (entry.Type == type)
                {
                    return entry.Orbs;
                }
            }

            return 0;
        }

        /// <summary>level에서 다음 레벨까지 필요한 경험치. 최대 레벨이면 0.</summary>
        public int GetExpToNext(int level)
        {
            int index = level - 1;
            return index >= 0 && index < _expToNextLevel.Length ? Mathf.Max(1, _expToNextLevel[index]) : 0;
        }

        /// <summary>적 종류별 경험치. 표에 없으면 0.</summary>
        public int GetEnemyExp(EnemyType type)
        {
            foreach (EnemyExp entry in _enemyExp)
            {
                if (entry.Type == type)
                {
                    return entry.Exp;
                }
            }

            return 0;
        }

        // 가안: Lv. 1→2는 20, 레벨마다 12씩 늘어 Lv. 19→20은 236 (합계 약 2,400 = 잡몹 600마리)
        private static int[] CreateDefaultCurve()
        {
            int[] curve = new int[19];
            for (int i = 0; i < curve.Length; i++)
            {
                curve[i] = 20 + 12 * i;
            }

            return curve;
        }
    }

    /// <summary>임시 증강 표 한 줄: 이 레벨에 이 칸의 특성을 고른다.</summary>
    [Serializable]
    public struct AugmentStep
    {
        public int Level;
        public SkillSlot Slot;

        public AugmentStep(int level, SkillSlot slot)
        {
            Level = level;
            Slot = slot;
        }
    }

    [Serializable]
    public struct EnemyExp
    {
        [SerializeField] private EnemyType _type;
        [SerializeField] private int _exp;
        [Tooltip("가안. 떨어뜨리는 구슬 수 (경험치를 나눠 담는다). 0이면 조각 규칙(최대 조각 수·조각당 최소 경험치)")]
        [SerializeField, Min(0)] private int _orbs;

        public EnemyExp(EnemyType type, int exp)
        {
            _type = type;
            _exp = exp;
            _orbs = 0;
        }

        public EnemyType Type => _type;
        public int Exp => _exp;
        public int Orbs => _orbs;
    }
}
