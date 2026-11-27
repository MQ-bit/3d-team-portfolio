using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 지형 기믹 수치 (탈출구 문, 막힌 벽, 가시 함정, 통·상자, 회복 제단, 습격 방). 벽 열기 홀드 시간은 CombatRulesData.WallHoldSeconds를 쓴다.
    /// 기획서에 없는 값은 가안이다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Gimmick Data", fileName = "GimmickData")]
    public class GimmickData : ScriptableObject
    {
        [Header("탈출구 문")]
        [Tooltip("가안. 버티기가 끝난 뒤 문이 다 열리는 데 걸리는 시간 (초). 다 열려야 탈출할 수 있다")]
        [SerializeField] private float _escapeDoorOpenSeconds = 1.5f;
        [Tooltip("가안. 탈출구 레버를 당길 때 F를 누르고 있어야 하는 시간 (초). 0이면 한 번 누르기")]
        [SerializeField] private float _escapeLeverHoldSeconds;

        [Header("막힌 벽")]
        [Tooltip("가안. F 홀드가 끝난 뒤 창살이 다 올라가는 시간 (초). 감옥 문도 같이 쓴다")]
        [SerializeField] private float _wallOpenSeconds = 1.2f;
        [Tooltip("가안 (11/27). F 범위 상자의 앞뒤 두께 (m). 창살 앞뒤로 이 절반 + 상호작용 거리(CombatRules, 2m) 안에서 'F 벽 열기'가 뜬다")]
        [SerializeField] private float _wallInteractDepth = 56f;
        [Tooltip("가안 (11/28). 실제로 열 수 있는 상자의 앞뒤 두께 (m, 11/27 이전 F 범위 상자 값). 창살 앞뒤로 이 절반 + 상호작용 거리 안에서만 열린다. 그보다 멀면 F 안내만 뜨고 '가까이 가서 벽 열기'로 바뀐다")]
        [SerializeField] private float _wallOpenDepth = 3f;

        [Header("창살이 위로 올라가는 연출 (막힌 벽·감옥 문 공용, 연출 값)")]
        [Tooltip("창살이 이 비율(0~1)만큼 올라가면 지나갈 수 있게 길을 연다. 올라갈 높이는 창살 모델 높이로 정한다")]
        [SerializeField, Range(0f, 1f)] private float _gatePassRatio = 0.8f;
        [Tooltip("올라가기 전 덜컹거리는 시간 (초)")]
        [SerializeField] private float _gateRattleSeconds = 0.25f;
        [Tooltip("덜컹거리는 폭 (m)")]
        [SerializeField] private float _gateRattle = 0.05f;

        [Header("가시 함정 (가안)")]
        [SerializeField] private TrapTiming _spike = new TrapTiming(0.8f, 0.5f, 2.5f, 25f);

        [Header("회복 제단 (가안, 11/25)")]
        [Tooltip("가안. 제단 둘레 원의 반지름 (m). 이 안에 있는 파티원이 회복된다")]
        [SerializeField, Min(0.5f)] private float _altarRadius = 4f;
        [Tooltip("가안. 켜져 있는 동안 원 안의 파티원 한 명이 초마다 회복하는 체력")]
        [SerializeField, Min(0f)] private float _altarHealPerSecond = 20f;
        [Tooltip("가안. F로 켠 뒤 회복하는 시간 (초). 한 번 쓰면 다시 켤 수 없다")]
        [SerializeField, Min(0f)] private float _altarActiveSeconds = 5f;
        [Tooltip("가안 (11/26). 켜진 제단이 동료와 플레이어 둘 다에게서 이 거리(m) 안이면, 다친 동료가 따라가기·물러나기 때 원 안으로 간다")]
        [SerializeField, Min(0f)] private float _altarCompanionSeekRange = 14f;
        [Tooltip("가안 (11/26). 동료 체력 비율이 이보다 낮을 때만 켜진 제단 원 안으로 간다")]
        [SerializeField, Range(0f, 1f)] private float _altarCompanionHpRatio = 0.9f;

        [Header("습격 방 (가안, 11/26)")]
        [Tooltip("가안. 한 번 습격에 몰려오는 무리 횟수")]
        [SerializeField, Min(1)] private int _raidWaveCount = 3;
        [Tooltip("가안. 한 무리의 잡몹 수 = 지금 진행 구간의 잡몹 동시 수(SpawnTableData) × 이 배율. 11/27 0.5 → 1.2 (습격은 평소보다 많이)")]
        [SerializeField, Min(0f)] private float _raidMinionRatio = 1.2f;
        [Tooltip("가안. 한 무리를 방 안 몇 군데로 나눠 내는지 (최소, 최대)")]
        [SerializeField] private Vector2Int _raidGroupsPerWave = new Vector2Int(2, 3);
        [Tooltip("가안. 한 군데에서 나오는 적이 퍼지는 반지름 (m)")]
        [SerializeField, Min(0f)] private float _raidGroupSpread = 2.5f;
        [Tooltip("가안. 바닥 경고 표시가 뜬 뒤 적이 솟아날 때까지 (초)")]
        [SerializeField, Min(0f)] private float _raidTelegraphSeconds = 1.2f;
        [Tooltip("가안. 적이 솟아나는 자리는 플레이어에게서 이만큼 떨어진 곳만 쓴다 (m)")]
        [SerializeField, Min(0f)] private float _raidSpawnMinDistance = 7f;
        [Tooltip("가안. 이번 무리가 이 수 이하로 남으면 다음 무리가 온다")]
        [SerializeField, Min(0)] private int _raidNextWaveAlive = 2;
        [Tooltip("가안. 다 못 잡아도 이 시간(초)이 지나면 다음 무리가 온다 (마지막 무리는 다 잡아야 끝난다)")]
        [SerializeField, Min(1f)] private float _raidWaveMaxSeconds = 20f;
        [Tooltip("가안. 마지막 무리에 특수 몬스터를 하나 섞는다 (진행률로 해금된 종류, 평소 동시 최대를 지킨다)")]
        [SerializeField] private bool _raidSpecialOnLastWave = true;
        [Tooltip("가안. 플레이어가 방 가운데에서 이만큼 멀어지면 습격이 흐지부지 끝나고 보상이 없다 (m)")]
        [SerializeField, Min(1f)] private float _raidLeaveDistance = 35f;
        [Tooltip("가안. 습격을 다 막으면 방 가운데에 떨어지는 뼈 (적 처치 뼈와 별도. Minion 한 마리 4)")]
        [SerializeField, Min(0)] private int _raidRewardBones = 40;

        [Header("통·상자 (가안)")]
        [Tooltip("가안. 작은 통·상자 체력. 1이면 어떤 공격이든 한 대에 부서진다")]
        [SerializeField, Min(1f)] private float _smallPropHp = 1f;
        [Tooltip("가안. 큰 통·상자 체력. 광전사·석궁 평타(12·10) 두 대, 메이지 평타(5) 네 대에 부서진다")]
        [SerializeField, Min(1f)] private float _largePropHp = 20f;
        [Tooltip("가안 (11/26). 통·상자를 부수면 나오는 경험치 구슬 수 (최소, 최대). 그 사이에서 무작위")]
        [SerializeField] private Vector2Int _propExpOrbs = new Vector2Int(0, 2);
        [Tooltip("가안 (11/26). 통·상자 경험치 구슬 하나에 담긴 경험치 (잡몹 하나 = 4)")]
        [SerializeField, Min(1)] private int _propExpPerOrb = 2;

        public float EscapeDoorOpenSeconds => _escapeDoorOpenSeconds;
        public float EscapeLeverHoldSeconds => _escapeLeverHoldSeconds;
        public float WallOpenSeconds => _wallOpenSeconds;
        public float WallInteractDepth => _wallInteractDepth;
        public float WallOpenDepth => _wallOpenDepth;
        public float GatePassRatio => _gatePassRatio;
        public float GateRattleSeconds => _gateRattleSeconds;
        public float GateRattle => _gateRattle;
        public TrapTiming Spike => _spike;
        public float AltarRadius => _altarRadius;
        public float AltarHealPerSecond => _altarHealPerSecond;
        public float AltarActiveSeconds => _altarActiveSeconds;
        public float AltarCompanionSeekRange => _altarCompanionSeekRange;
        public float AltarCompanionHpRatio => _altarCompanionHpRatio;
        public int RaidWaveCount => _raidWaveCount;
        public float RaidMinionRatio => _raidMinionRatio;
        public Vector2Int RaidGroupsPerWave => _raidGroupsPerWave;
        public float RaidGroupSpread => _raidGroupSpread;
        public float RaidTelegraphSeconds => _raidTelegraphSeconds;
        public float RaidSpawnMinDistance => _raidSpawnMinDistance;
        public int RaidNextWaveAlive => _raidNextWaveAlive;
        public float RaidWaveMaxSeconds => _raidWaveMaxSeconds;
        public bool RaidSpecialOnLastWave => _raidSpecialOnLastWave;
        public float RaidLeaveDistance => _raidLeaveDistance;
        public int RaidRewardBones => _raidRewardBones;

        /// <summary>통·상자를 부쉈을 때 나올 구슬 수 (PropExpOrbs 사이 무작위).</summary>
        public int RollPropExpOrbs() => Random.Range(Mathf.Max(0, _propExpOrbs.x), Mathf.Max(_propExpOrbs.x, _propExpOrbs.y) + 1);

        public int PropExpPerOrb => _propExpPerOrb;

        public float GetPropHp(PropSize size) => size == PropSize.Large ? _largePropHp : _smallPropHp;
    }

    /// <summary>주기 함정의 수치. 경고 → 작동(피해) → 쉬기를 반복한다.</summary>
    [System.Serializable]
    public struct TrapTiming
    {
        [Tooltip("작동 전 경고 시간 (초). 이때 동료에게 위험 구역을 알린다")]
        [SerializeField] private float _warnSeconds;
        [Tooltip("피해를 주는 시간 (초). 이 동안 들어온 대상은 작동 한 번에 한 번만 맞는다")]
        [SerializeField] private float _activeSeconds;
        [Tooltip("작동 뒤 쉬는 시간 (초)")]
        [SerializeField] private float _cooldownSeconds;
        [Tooltip("한 번 맞을 때 피해. 플레이어·동료·적 모두 맞는다")]
        [SerializeField] private float _damage;

        public TrapTiming(float warn, float active, float cooldown, float damage)
        {
            _warnSeconds = warn;
            _activeSeconds = active;
            _cooldownSeconds = cooldown;
            _damage = damage;
        }

        public float WarnSeconds => _warnSeconds;
        public float ActiveSeconds => _activeSeconds;
        public float CooldownSeconds => _cooldownSeconds;
        public float Damage => _damage;
        public float CycleSeconds => _warnSeconds + _activeSeconds + _cooldownSeconds;
    }
}
