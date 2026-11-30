using System;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 동료 궁극기 지시 타이밍 힌트 (말풍선). 궁극기 쿨타임이 끝났고, 지금 지시하면 자리 잡을 필요 없이 바로 쓸 수 있으며,
    /// 범위 안에 적이 충분히 몰려 있으면 동료가 "난사 각이야!"처럼 말로 요청한다. 기획서에 없는 값이라 수치는 모두 가안이다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Ultimate Hint Data", fileName = "UltimateHintData")]
    public class UltimateHintData : ScriptableObject
    {
        [Serializable]
        private struct ClassLines
        {
            public ClassType ClassType;
            [TextArea(1, 2)] public string[] Lines;
        }

        [Header("각 판정 (가안)")]
        [Tooltip("가안. 궁극기 범위 안 적 점수가 이 값 이상이면 요청한다. 일반 적 1점, 특수 몬스터는 아래 점수")]
        [SerializeField, Min(1f)] private float _minScore = 6f;
        [Tooltip("가안. 특수 몬스터 한 마리의 점수")]
        [SerializeField, Min(1f)] private float _specialScore = 3f;
        [Tooltip("가안. 조건이 이 시간(초) 이어져야 요청한다 (적이 잠깐 스쳐 모인 것은 무시)")]
        [SerializeField, Min(0f)] private float _holdSeconds = 0.5f;

        [Header("빈도 (가안)")]
        [Tooltip("가안. 한 동료가 다시 요청하기까지 최소 시간 (초)")]
        [SerializeField, Min(0f)] private float _cooldownSeconds = 15f;
        [Tooltip("가안. 동료 둘이 연달아 요청하지 않도록 파티 전체에 두는 간격 (초)")]
        [SerializeField, Min(0f)] private float _partyGapSeconds = 6f;
        [Tooltip("판정 주기 (초)")]
        [SerializeField, Min(0.05f)] private float _checkInterval = 0.25f;

        [Header("대사")]
        [SerializeField]
        private ClassLines[] _lines =
        {
            new ClassLines { ClassType = ClassType.Berserker, Lines = new[] { "다 모였다! 지금이야!", "지금 날뛰면 싹 쓸어!", "나 지금 터뜨린다?" } },
            new ClassLines { ClassType = ClassType.Crossbow, Lines = new[] { "난사 각이야!", "저기 다 뭉쳤어!", "지금 쏘면 다 맞아!" } },
            new ClassLines { ClassType = ClassType.Mage, Lines = new[] { "구체 한 방이면 끝나!", "지금 딱 좋아!", "저 무리 날려 줄게!" } },
        };
        [Tooltip("직업 대사가 없을 때")]
        [SerializeField] private string[] _defaultLines = { "지금이야!" };

        public float MinScore => _minScore;
        public float SpecialScore => _specialScore;
        public float HoldSeconds => _holdSeconds;
        public float CooldownSeconds => _cooldownSeconds;
        public float PartyGapSeconds => _partyGapSeconds;
        public float CheckInterval => _checkInterval;

        /// <summary>직업 대사 하나를 고른다. 대사가 없으면 null.</summary>
        public string PickLine(ClassType classType)
        {
            string[] lines = _defaultLines;
            if (_lines != null)
            {
                foreach (ClassLines entry in _lines)
                {
                    if (entry.ClassType == classType && entry.Lines != null && entry.Lines.Length > 0)
                    {
                        lines = entry.Lines;
                        break;
                    }
                }
            }

            if (lines == null || lines.Length == 0)
            {
                return null;
            }

            return lines[UnityEngine.Random.Range(0, lines.Length)];
        }
    }
}
