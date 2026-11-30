using System;
using System.Collections.Generic;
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
        /// <summary>사용 안 함 (11/24): 특수 몬스터 등장은 SpawnTableData._specialRules의 UnlockProgress로 정한다.</summary>
        public EnemyType[] Specials;
    }

    /// <summary>특수 몬스터 한 종류의 등장 규칙 (공식 HJ19, 11/26 맵 진행률 기준).</summary>
    [Serializable]
    public struct SpecialSpawnRule
    {
        public EnemyType Type;
        [Tooltip("진행률(맵 진행률: 밟은 가장 먼 주 경로 구역 비율)이 이 이상이면 등장한다")]
        [Range(0f, 1f)] public float UnlockProgress;
        [Tooltip("이 종류의 동시 최대 수 (특수 전체 최대 MaxSpecialAtOnce와 둘 다 지킨다)")]
        [Min(0)] public int MaxAtOnce;
        [Tooltip("이 종류가 처치된 뒤 다시 나오기까지(초). 화면 밖 정리로 돌아간 것은 기다리지 않는다")]
        [Min(0f)] public float RespawnSeconds;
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
            new SpawnSegment { StartProgress = 0.7f, MinionCount = 18, Specials = new[] { EnemyType.Brute, EnemyType.Rogue } },
        };

        [Tooltip("사용 안 함 (11/27: 탈출 버티기 동안은 진행 구간 목표 수를 몰려오기 강도 1로 유지). 탈출 지점 버티기 동안의 잡몹 동시 수")]
        [SerializeField] private int _escapeMinionCount = 25;
        [Tooltip("탈출 버티기(레버) 동안 특수 몬스터가 처치된 뒤 같은 종류가 다시 나오기까지(초). 버티기 중에는 몰려오기 몫 없이 처치될 때마다 이 시간 뒤 다시 낸다 " +
                 "(종류별·전체 동시 최대는 그대로). 가안 20 (11/27)")]
        [SerializeField, Min(0f)] private float _escapeSpecialRespawnSeconds = 20f;
        [Tooltip("특수 몬스터(_specialRules에 있는 종류) 합계 동시 최대")]
        [SerializeField] private int _maxSpecialAtOnce = 3;
        [Tooltip("사용 안 함 (11/24): 특수 몬스터 규칙(_specialRules)의 RespawnSeconds로 옮김")]
        [SerializeField] private float _bruteRespawnSeconds = 20f;
        [Tooltip("사용 안 함 (11/24): 특수 몬스터 규칙(_specialRules)의 RespawnSeconds로 옮김")]
        [SerializeField] private float _rogueRespawnSeconds = 15f;
        [Tooltip("특수 몬스터끼리 스폰 최소 간격(초). 여러 마리가 한꺼번에 쏟아지지 않게 한다 (가안 4, 기획서 9.4는 8)")]
        [SerializeField] private float _specialMinGapSeconds = 4f;

        [Header("특수 몬스터 등장 (공식 HJ19, 11/26 맵 진행률 기준, 가안)")]
        [Tooltip("종류마다 한 줄. 진행률이 UnlockProgress 이상이 되면 등장한다. 종류별 동시 최대·처치 후 재등장 대기를 지키고, " +
                 "조건을 만족하는 종류가 여럿이면 무작위로 하나를 낸다. 폭탄병은 특수가 아니라 아래 일반 몹 규칙을 쓴다")]
        [SerializeField]
        private SpecialSpawnRule[] _specialRules =
        {
            new SpecialSpawnRule { Type = EnemyType.Brute, UnlockProgress = 0.2f, MaxAtOnce = 1, RespawnSeconds = 6f },
            new SpecialSpawnRule { Type = EnemyType.Rogue, UnlockProgress = 0.4f, MaxAtOnce = 1, RespawnSeconds = 6f },
            new SpecialSpawnRule { Type = EnemyType.Wizard, UnlockProgress = 0.6f, MaxAtOnce = 1, RespawnSeconds = 6f },
        };

        [Header("폭탄병 (11/24: 일반 몹 취급, 특수 몬스터 최대·간격에 세지 않음, 가안)")]
        [Tooltip("진행률이 이 이상이면 등장한다")]
        [SerializeField, Range(0f, 1f)] private float _bomberUnlockProgress = 0.5f;
        [Tooltip("동시 최대 수")]
        [SerializeField, Min(0)] private int _bomberMaxAtOnce = 1;
        [Tooltip("폭탄병이 처치(자폭 포함)된 뒤 다시 나오기까지(초). 화면 밖 정리로 돌아간 것은 기다리지 않는다")]
        [SerializeField, Min(0f)] private float _bomberRespawnSeconds = 5f;

        [Header("스폰 템포 (공식 HJ23 리듬, 11/24, 가안)")]
        [Tooltip("한 주기 동안의 강도 그래프 (x = 주기 안 위치 0~1, y = 강도 0~1). 쉬는 전투 → 몰려오는 전투 → 쉬는 전투로 오르내리고 주기마다 되풀이한다. " +
                 "Minion 목표 수 = 진행률 구간 목표 × 강도. 판은 x = 0(쉬는 구간)부터 시작한다")]
        [SerializeField] private AnimationCurve _tensionCurve = DefaultTensionCurve();
        [Tooltip("강도 그래프 한 주기의 길이(초). 가안 75 (쉬기 약 10초 → 오르기 약 17초 → 몰려오기 약 30초 → 내려가기·쉬기)")]
        [SerializeField, Min(1f)] private float _tensionCycleSeconds = 75f;
        [Tooltip("강도가 이 이상일 때만 특수 몬스터를 새로 낸다 (이미 나온 것은 그대로). 가안 0.7 = 몰려오는 전투 때만")]
        [SerializeField, Range(0f, 1f)] private float _specialMinIntensity = 0.7f;
        [Tooltip("강도가 이 이상일 때만 폭탄병을 새로 낸다. 가안 0.5")]
        [SerializeField, Range(0f, 1f)] private float _bomberMinIntensity = 0.5f;
        [Tooltip("특수 몬스터·폭탄병을 잡몹 무리와 함께 낸다 (11/26 송재현): 잡몹을 먼저 내고, 마지막 잡몹이 이 시간(초) 안에 나왔으면 그 자리 근처에 낸다. 0이면 끔. 가안 3")]
        [SerializeField, Min(0f)] private float _escortWindowSeconds = 3f;
        [Tooltip("강도 그래프에서 몰려오기가 끝나는 위치(x, 0~1). 이번 몰려오기의 특수 몬스터를 다 잡기 전에는 여기서 더 내려가지 않고 버틴다. " +
                 "다 잡으면 그 순간 여기로 건너뛰어 내려가기 → 쉬기가 온다. 기본 그래프 0.76")]
        [SerializeField, Range(0f, 1f)] private float _peakEndPosition = 0.76f;
        [Tooltip("특수 몬스터를 못 잡아도 몰려오기 끝에서 더 버티는 최대 시간(초). 지나면 쉬는 구간으로 넘어간다(남은 특수 몬스터는 계속 싸운다). " +
                 "가안 30 = 몰려오기가 길어야 약 60초")]
        [SerializeField, Min(0f)] private float _peakHoldMaxSeconds = 30f;

        [Header("자연스러운 접근 (11/24, 가안)")]
        [Tooltip("새로 나온 적이 아직 플레이어를 알아채기 전 걷는 속도 배율. 나오자마자 달려들지 않고 어슬렁 다가온다. 1이면 끔")]
        [SerializeField, Range(0.1f, 1f)] private float _approachSpeedMultiplier = 0.65f;
        [Tooltip("알아채기 전 상태의 최대 시간(초). 대상이 EnemyData.DetectRange 안에 들어오거나 맞으면 그 전에 바로 알아챈다")]
        [SerializeField, Min(0f)] private float _approachMaxSeconds = 4f;

        [Header("스폰 리듬 (사용 안 함, 11/24: 위 강도 그래프로 대체)")]
        [SerializeField] private float _buildUpSeconds = 20f;
        [SerializeField, Range(0f, 1f)] private float _buildUpStartRatio = 0.5f;
        [SerializeField] private float _peakSeconds = 40f;
        [SerializeField] private float _relaxSeconds = 15f;
        [SerializeField, Range(0f, 1f)] private float _relaxRatio = 0.3f;

        [Header("스폰 위치 (가안, 적 상세 기획서 9.1)")]
        [Tooltip("플레이어에게서 떨어진 스폰 거리 범위 (최소, 최대 m). 11/25부터 방향마다 화면 가장자리 바로 바깥에 내고, 그 거리를 이 범위로 자른다 " +
                 "(쿼터뷰라 화면 위쪽은 30m대, 아래쪽은 10m 안팎). 최소는 화면 안 대비책(막다른 방)의 최소 거리로도 쓴다")]
        [SerializeField] private Vector2 _spawnDistanceRange = new Vector2(12f, 40f);
        [Tooltip("화면 밖 판정 여유 (뷰포트 비율). 0.03 = 화면보다 3% 더 바깥이어야 스폰 (발·머리 둘 다). " +
                 "쿼터뷰 위쪽은 비율이 거리로 크게 늘어나므로 작게 둔다 (11/25: 0.1이면 위쪽 가장자리가 29m → 47m라 위쪽에 못 냈음)")]
        [SerializeField, Range(0f, 0.5f)] private float _spawnViewportMargin = 0.03f;
        [Tooltip("화면 가장자리(여유 포함)에서 더 바깥으로 떨어뜨리는 거리 (최소, 최대 m) (가안, 11/25)")]
        [SerializeField] private Vector2 _spawnBeyondEdgeRange = new Vector2(1f, 4f);
        [Tooltip("앞 / 옆 / 뒤 방향 비중 (11/11 기획: 40 / 30 / 30). 합이 1이 아니어도 비율로 계산. '앞' = 진행 방향(주 경로 다음 구역 쪽). " +
                 "이 비중대로 돌아가며 고르고(사방에서 고르게), 막힌 방향은 다음 방향으로 넘긴다")]
        [SerializeField] private Vector3 _spawnDirectionWeights = new Vector3(0.4f, 0.3f, 0.3f);

        [Header("보충 (가안, 적 상세 기획서 6.2·9.3)")]
        [Tooltip("보충 한 번에 낼 Minion 최대 수 (최소, 최대). 11/25부터 한 마리씩 따로 자리를 찾아 한 프레임에 한 마리씩 낸다 (줄줄이 따라오지 않게)")]
        [SerializeField] private Vector2Int _groupSizeRange = new Vector2Int(3, 5);
        [Tooltip("목표 수보다 적을 때 보충하는 간격(초)")]
        [SerializeField, Min(0.05f)] private float _refillInterval = 0.5f;
        [Tooltip("사용 안 함 (11/25 한 마리씩 스폰으로 바뀜). 묶음 기준점에서 Minion을 흩뿌리던 반경(m)")]
        [SerializeField] private float _groupScatterRadius = 1.5f;

        [Header("멀어진 적 재배치 (가안, 적 상세 기획서 5.5, 11/25 진행 방향 앞에 새 적으로 다시 냄)")]
        [Tooltip("플레이어에게서 이 거리(m)보다 멀고 진행 방향 앞쪽이 아니며")]
        [SerializeField] private float _offscreenDespawnDistance = 30f;
        [Tooltip("화면 밖에 이 시간(초) 넘게 있으면 풀에 돌려보내고 같은 종류를 진행 방향 앞 화면 밖에 새로 낸다 (체력·상태 처음부터, 처치로 세지 않음)")]
        [SerializeField] private float _offscreenDespawnSeconds = 5f;
        [Tooltip("화면 가장자리 여유 (뷰포트 비율). 이만큼 바깥까지는 보이는 것으로 친다")]
        [SerializeField, Range(0f, 0.5f)] private float _offscreenViewportMargin = 0.1f;
        [Tooltip("다시 낼 때 앞 / 옆 / 뒤 방향 비중 (가안, 11/25). 뒤처진 적이 다시 뒤에서 오지 않게 뒤는 0")]
        [SerializeField] private Vector3 _relocateDirectionWeights = new Vector3(0.5f, 0.5f, 0f);

        [Header("공격 슬롯")]
        [Tooltip("대상 하나당 동시 공격 Minion 수")]
        [SerializeField] private int _attackSlotsPerTarget = 5;
        [Tooltip("공격 슬롯이 놓이는 대상 둘레 원의 반지름(m). 슬롯을 받은 Minion이 이 자리에 서서 때린다 (가안)")]
        [SerializeField] private float _attackSlotRadius = 1.3f;

        [Header("진행률별 적 체력 배율 (기본 사용 안 함)")]
        [SerializeField] private bool _useHpMultiplier;
        [SerializeField] private float[] _hpMultipliers = { 1f, 1.1f, 1.2f, 1.3f };

        public int SegmentCount => _segments.Length;
        public int EscapeMinionCount => _escapeMinionCount;
        public float EscapeSpecialRespawnSeconds => _escapeSpecialRespawnSeconds;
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
        public float AttackSlotRadius => _attackSlotRadius;
        public Vector2 SpawnDistanceRange => _spawnDistanceRange;
        public float SpawnViewportMargin => _spawnViewportMargin;
        public Vector3 SpawnDirectionWeights => _spawnDirectionWeights;
        public Vector2 SpawnBeyondEdgeRange => _spawnBeyondEdgeRange;
        public Vector3 RelocateDirectionWeights => _relocateDirectionWeights;
        public Vector2Int GroupSizeRange => _groupSizeRange;
        public float RefillInterval => _refillInterval;
        public float GroupScatterRadius => _groupScatterRadius;
        public IReadOnlyList<SpecialSpawnRule> SpecialRules => _specialRules;
        public AnimationCurve TensionCurve => _tensionCurve;
        public float TensionCycleSeconds => _tensionCycleSeconds;
        public float SpecialMinIntensity => _specialMinIntensity;
        public float BomberMinIntensity => _bomberMinIntensity;
        public float EscortWindowSeconds => _escortWindowSeconds;
        public float PeakEndPosition => _peakEndPosition;
        public float PeakHoldMaxSeconds => _peakHoldMaxSeconds;
        public float ApproachSpeedMultiplier => _approachSpeedMultiplier;
        public float ApproachMaxSeconds => _approachMaxSeconds;
        public float BomberUnlockProgress => _bomberUnlockProgress;
        public int BomberMaxAtOnce => _bomberMaxAtOnce;
        public float BomberRespawnSeconds => _bomberRespawnSeconds;
        public float OffscreenDespawnDistance => _offscreenDespawnDistance;
        public float OffscreenDespawnSeconds => _offscreenDespawnSeconds;
        public float OffscreenViewportMargin => _offscreenViewportMargin;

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

        // 기본 강도 그래프: 쉬기(0.35) → S자로 오르기 → 몰려오기(1) → S자로 내려가기 → 쉬기. 키의 기울기를 0으로 둬 부드럽게 꺾인다
        private static AnimationCurve DefaultTensionCurve()
        {
            return new AnimationCurve(
                new Keyframe(0f, 0.35f, 0f, 0f),
                new Keyframe(0.13f, 0.35f, 0f, 0f),
                new Keyframe(0.36f, 1f, 0f, 0f),
                new Keyframe(0.76f, 1f, 0f, 0f),
                new Keyframe(0.9f, 0.35f, 0f, 0f),
                new Keyframe(1f, 0.35f, 0f, 0f));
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
