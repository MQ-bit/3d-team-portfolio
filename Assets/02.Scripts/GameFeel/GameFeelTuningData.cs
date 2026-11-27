using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 게임필 보강 실험 수치 (features/GameFeelTest). 전부 가안이다.
    /// 공용 SO(GameFeelData)에 필드를 더하려면 팀 합의가 필요해서, 합의 전까지 이 에셋에 따로 둔다.
    /// 씬의 GameFeel 프리팹에 붙은 GameFeelTuning이 이 에셋을 Current로 등록한다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Game Feel Tuning (가안)", fileName = "GameFeelTuning")]
    public class GameFeelTuningData : ScriptableObject
    {
        [Header("히트스톱 (가안, 실제 시간 초). 조작 캐릭터의 적중에만 건다")]
        [Tooltip("히트스톱 동안의 시간 배율 (0이면 완전히 멈춤)")]
        [SerializeField, Range(0f, 1f)] private float _hitStopTimeScale = 0.05f;
        [SerializeField, Min(0f)] private float _hitStopBasic = 0.035f;
        [Tooltip("평타 마지막 타(광전사 3타 등)와 강공격")]
        [SerializeField, Min(0f)] private float _hitStopHeavy = 0.07f;
        [Tooltip("스킬 적중 (틱 피해 제외)")]
        [SerializeField, Min(0f)] private float _hitStopSkill = 0.03f;
        [SerializeField, Min(0f)] private float _hitStopKill = 0.06f;
        [Tooltip("연계 3명 적중")]
        [SerializeField, Min(0f)] private float _hitStopCombo = 0.09f;
        [Tooltip("히트스톱이 끝난 뒤 다음 히트스톱까지 쉬는 최소 시간: 다단히트가 화면을 계속 끊지 않게")]
        [SerializeField, Min(0f)] private float _hitStopCooldown = 0.05f;

        [Header("일반 타격 넉백 (가안). 위치만 살짝 밀고 상태는 바꾸지 않는다")]
        [SerializeField, Min(0f)] private float _knockbackBasic = 0.25f;
        [SerializeField, Min(0f)] private float _knockbackHeavy = 0.7f;
        [SerializeField, Min(0f)] private float _knockbackSkill = 0.15f;
        [SerializeField, Min(0.01f)] private float _knockbackSeconds = 0.1f;

        [Header("처치 연출 (가안)")]
        [Tooltip("이 반경 안에 살아 있는 적이 없으면 '마지막 처치'로 보고 슬로모션을 건다")]
        [SerializeField, Min(0f)] private float _lastKillRadius = 18f;
        [SerializeField, Range(0.05f, 1f)] private float _lastKillTimeScale = 0.25f;
        [Tooltip("슬로모션 길이 (실제 시간 초)")]
        [SerializeField, Min(0f)] private float _lastKillSeconds = 0.45f;
        [Tooltip("처치·강타 화면 펀치(색수차·비네트) 세기 0~1")]
        [SerializeField, Range(0f, 1f)] private float _punchKill = 0.35f;
        [SerializeField, Range(0f, 1f)] private float _punchHeavy = 0.25f;
        [SerializeField, Range(0f, 1f)] private float _punchLastKill = 1f;
        [Tooltip("화면 펀치가 사라지는 시간 (실제 시간 초)")]
        [SerializeField, Min(0.01f)] private float _punchSeconds = 0.25f;

        [Header("근접 조준 보정 (가안). 조작 캐릭터의 근접 평타·강공격에만")]
        [Tooltip("조준 방향에서 이 각도(도) 안에 있는 적 쪽으로 방향을 돌려 준다")]
        [SerializeField, Range(0f, 90f)] private float _meleeAssistAngle = 35f;
        [Tooltip("공격 사거리에 곱하는 탐색 거리 배율")]
        [SerializeField, Min(1f)] private float _meleeAssistRangeScale = 1.4f;

        [Header("저스트 회피 (가안)")]
        [Tooltip("회피를 누르고 이 시간(초) 안에 적 공격을 무적으로 흘리면 저스트 회피")]
        [SerializeField, Min(0f)] private float _perfectDodgeWindow = 0.2f;
        [SerializeField, Range(0.05f, 1f)] private float _perfectDodgeTimeScale = 0.3f;
        [Tooltip("저스트 회피 슬로모션 길이 (실제 시간 초)")]
        [SerializeField, Min(0f)] private float _perfectDodgeSeconds = 0.5f;
        [Tooltip("저스트 회피 보상: Q·E·R 남은 쿨타임을 이 초만큼 줄인다")]
        [SerializeField, Min(0f)] private float _perfectDodgeCooldownRefund = 1f;
        [Tooltip("저스트 회피가 다시 터지기까지의 최소 간격 (실제 시간 초)")]
        [SerializeField, Min(0f)] private float _perfectDodgeInterval = 1f;

        public float HitStopTimeScale => _hitStopTimeScale;
        public float HitStopBasic => _hitStopBasic;
        public float HitStopHeavy => _hitStopHeavy;
        public float HitStopSkill => _hitStopSkill;
        public float HitStopKill => _hitStopKill;
        public float HitStopCombo => _hitStopCombo;
        public float HitStopCooldown => _hitStopCooldown;

        public float KnockbackBasic => _knockbackBasic;
        public float KnockbackHeavy => _knockbackHeavy;
        public float KnockbackSkill => _knockbackSkill;
        public float KnockbackSeconds => _knockbackSeconds;

        public float LastKillRadius => _lastKillRadius;
        public float LastKillTimeScale => _lastKillTimeScale;
        public float LastKillSeconds => _lastKillSeconds;
        public float PunchKill => _punchKill;
        public float PunchHeavy => _punchHeavy;
        public float PunchLastKill => _punchLastKill;
        public float PunchSeconds => _punchSeconds;

        public float MeleeAssistAngle => _meleeAssistAngle;
        public float MeleeAssistRangeScale => _meleeAssistRangeScale;

        public float PerfectDodgeWindow => _perfectDodgeWindow;
        public float PerfectDodgeTimeScale => _perfectDodgeTimeScale;
        public float PerfectDodgeSeconds => _perfectDodgeSeconds;
        public float PerfectDodgeCooldownRefund => _perfectDodgeCooldownRefund;
        public float PerfectDodgeInterval => _perfectDodgeInterval;
    }
}
