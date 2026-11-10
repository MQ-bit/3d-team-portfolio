using System;
using UnityEngine;

namespace BoneBreaker
{
    [Serializable]
    public struct SpawnSegment
    {
        /// <summary>구간이 시작되는 진행률 (0~1).</summary>
        public float StartProgress;
        /// <summary>잡몹 동시 등장 목표 수.</summary>
        public int MinionCount;
        /// <summary>이 구간에서 등장하는 특수 몬스터.</summary>
        public EnemyType[] Specials;
    }

    /// <summary>스폰 구간과 규칙 (상세 기획 메모 9장, 적 상세 기획서 9장). 제안값은 베타 밸런스(HJ26)에서 조정한다.</summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Spawn Table", fileName = "SpawnTable")]
    public class SpawnTableData : ScriptableObject
    {
        [SerializeField]
        private SpawnSegment[] _segments =
        {
            new SpawnSegment { StartProgress = 0f, MinionCount = 10, Specials = new EnemyType[0] },
            new SpawnSegment { StartProgress = 0.2f, MinionCount = 13, Specials = new[] { EnemyType.Brute } },
            new SpawnSegment { StartProgress = 0.4f, MinionCount = 16, Specials = new[] { EnemyType.Brute, EnemyType.Rogue } },
            new SpawnSegment { StartProgress = 0.7f, MinionCount = 20, Specials = new[] { EnemyType.Brute, EnemyType.Rogue } },
        };

        [Tooltip("탈출 지점 버티기 동안의 잡몹 동시 수")]
        [SerializeField] private int _escapeMinionCount = 25;
        [Tooltip("Brute·Rogue 합계 동시 최대")]
        [SerializeField] private int _maxSpecialAtOnce = 3;
        [Tooltip("처치 후 재등장 대기 (제안값)")]
        [SerializeField] private float _bruteRespawnSeconds = 20f;
        [SerializeField] private float _rogueRespawnSeconds = 15f;
        [Tooltip("특수 몬스터끼리 스폰 최소 간격 (제안값)")]
        [SerializeField] private float _specialMinGapSeconds = 8f;

        [Header("스폰 리듬 (제안값)")]
        [SerializeField] private float _buildUpSeconds = 20f;
        [SerializeField, Range(0f, 1f)] private float _buildUpStartRatio = 0.5f;
        [SerializeField] private float _peakSeconds = 40f;
        [SerializeField] private float _relaxSeconds = 15f;
        [SerializeField, Range(0f, 1f)] private float _relaxRatio = 0.3f;

        [Header("공격 슬롯")]
        [Tooltip("대상 하나당 동시 공격 Minion 수")]
        [SerializeField] private int _attackSlotsPerTarget = 5;

        [Header("진행률별 적 체력 배율 (기본 사용 안 함)")]
        [SerializeField] private bool _useHpMultiplier;
        [SerializeField] private float[] _hpMultipliers = { 1f, 1.1f, 1.2f, 1.3f };

        public int SegmentCount => _segments.Length;
        public int EscapeMinionCount => _escapeMinionCount;
        public int MaxSpecialAtOnce => _maxSpecialAtOnce;
        public float BruteRespawnSeconds => _bruteRespawnSeconds;
        public float RogueRespawnSeconds => _rogueRespawnSeconds;
        public float SpecialMinGapSeconds => _specialMinGapSeconds;
        public float BuildUpSeconds => _buildUpSeconds;
        public float BuildUpStartRatio => _buildUpStartRatio;
        public float PeakSeconds => _peakSeconds;
        public float RelaxSeconds => _relaxSeconds;
        public float RelaxRatio => _relaxRatio;
        public int AttackSlotsPerTarget => _attackSlotsPerTarget;

        public SpawnSegment GetSegment(int index)
        {
            return _segments[Mathf.Clamp(index, 0, _segments.Length - 1)];
        }

        /// <summary>진행률이 속한 구간의 번호.</summary>
        public int GetSegmentIndex(float progress)
        {
            int index = 0;
            for (int i = 0; i < _segments.Length; i++)
            {
                if (progress >= _segments[i].StartProgress)
                {
                    index = i;
                }
            }

            return index;
        }

        /// <summary>진행률에 따른 적 체력 배율. 사용하지 않으면 1.</summary>
        public float GetHpMultiplier(int segmentIndex)
        {
            if (!_useHpMultiplier || _hpMultipliers == null || _hpMultipliers.Length == 0)
            {
                return 1f;
            }

            return _hpMultipliers[Mathf.Clamp(segmentIndex, 0, _hpMultipliers.Length - 1)];
        }
    }
}
