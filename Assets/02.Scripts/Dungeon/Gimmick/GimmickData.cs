using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 지형 기믹 수치 (탈출구 문, 막힌 벽, 가시 함정, 통·상자, 회복 제단). 벽 열기 홀드 시간은 CombatRulesData.WallHoldSeconds를 쓴다.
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

        [Header("통·상자 (가안)")]
        [Tooltip("가안. 작은 통·상자 체력. 1이면 어떤 공격이든 한 대에 부서진다")]
        [SerializeField, Min(1f)] private float _smallPropHp = 1f;
        [Tooltip("가안. 큰 통·상자 체력. 광전사·석궁 평타(12·10) 두 대, 메이지 평타(5) 네 대에 부서진다")]
        [SerializeField, Min(1f)] private float _largePropHp = 20f;

        public float EscapeDoorOpenSeconds => _escapeDoorOpenSeconds;
        public float EscapeLeverHoldSeconds => _escapeLeverHoldSeconds;
        public float WallOpenSeconds => _wallOpenSeconds;
        public float GatePassRatio => _gatePassRatio;
        public float GateRattleSeconds => _gateRattleSeconds;
        public float GateRattle => _gateRattle;
        public TrapTiming Spike => _spike;
        public float AltarRadius => _altarRadius;
        public float AltarHealPerSecond => _altarHealPerSecond;
        public float AltarActiveSeconds => _altarActiveSeconds;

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
