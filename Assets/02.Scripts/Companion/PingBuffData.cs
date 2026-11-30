using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 핑 버프 수치 (11/26 기획 변경: 핑마다 미미한 버프, 플레이어·동료만). 값은 모두 가안.
    /// 이동 핑: 핑 쪽으로 움직이면 빨라짐 / 방어 핑: 그 공간 안에서 받는 피해 감소 /
    /// 공격 핑: 찍힌 적과 그 무리에게 주는 피해 증가 / 위험 핑: 핑에서 멀어지는 쪽으로 움직이면 빨라짐.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Ping Buff Data", fileName = "PingBuffData")]
    public sealed class PingBuffData : ScriptableObject
    {
        [Header("이동 핑 (가안)")]
        [Tooltip("가안. 핑 쪽으로 움직일 때 이동속도 증가 비율 (0.1 = +10%)")]
        [Range(0f, 1f)] public float MoveSpeedBonus = 0.1f;
        [Tooltip("가안. 움직이는 방향과 핑 방향의 차이가 이 각도(도) 안이면 핑 쪽으로 움직이는 것으로 본다")]
        [Range(0f, 90f)] public float MoveAngle = 60f;
        [Tooltip("가안. 핑까지 이 거리(m) 안이면 도착한 것으로 보고 버프를 주지 않는다")]
        [Min(0f)] public float MoveArriveDistance = 2f;

        [Header("방어 핑 (가안)")]
        [Tooltip("가안. 방어 공간 안에서 받는 피해 감소 비율 (0.1 = -10%)")]
        [Range(0f, 1f)] public float DefendDamageReduction = 0.1f;
        [Tooltip("가안. 방어 공간 반경(m). 핑이 지키는 범위 원(Leash)을 그리면 그 반경을 쓰고, 없을 때 이 값")]
        [Min(0f)] public float DefendRadius = 5f;

        [Header("공격 핑 (가안)")]
        [Tooltip("가안. 찍힌 적과 무리에게 주는 피해 증가 비율 (0.1 = +10%)")]
        [Range(0f, 1f)] public float AttackDamageBonus = 0.1f;
        [Tooltip("가안. 핑을 찍은 땅 자리에서 이 반경(m) 안의 적을 한 무리로 본다 (찍힌 적은 멀어져도 계속 포함)")]
        [Min(0f)] public float AttackGroupRadius = 4f;

        [Header("위험 핑 (가안)")]
        [Tooltip("가안. 핑 반대쪽으로 움직일 때 이동속도 증가 비율 (0.1 = +10%)")]
        [Range(0f, 1f)] public float AvoidSpeedBonus = 0.1f;
        [Tooltip("가안. 움직이는 방향과 '핑에서 멀어지는 방향'의 차이가 이 각도(도) 안이면 반대쪽으로 움직이는 것으로 본다")]
        [Range(0f, 90f)] public float AvoidAngle = 60f;
        [Tooltip("가안. 핑에서 이 거리(m) 안에 있을 때만 버프를 준다 (멀리서 아무 데나 걸어도 빨라지지 않게). " +
                 "바닥 표시도 이 크기다. 11/30 12 → 5 (다른 핑 크기에 맞춤)")]
        [Min(0f)] public float AvoidRange = 5f;

        [Header("상태 효과 (수명·확인·발밑 고리 연출)")]
        [Tooltip("이동 핑 쪽으로 움직이는 동안 파티에게 건다")]
        public StatusDef MoveStatus;
        [Tooltip("위험 핑에서 멀어지는 동안 파티에게 건다")]
        public StatusDef AvoidStatus;
        [Tooltip("방어 공간 안에 있는 동안 파티에게 건다")]
        public StatusDef DefendStatus;
        [Tooltip("공격 핑이 붙은 적과 그 무리에게 건다")]
        public StatusDef AttackStatus;
    }
}
