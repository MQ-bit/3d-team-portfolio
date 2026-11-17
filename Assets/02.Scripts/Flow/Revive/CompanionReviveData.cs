using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 동료 쓰러짐·부활 수치와 연출 (JH33). 부활 대기는 11/11 확정 규칙: 15 + 10 × (쓰러진 횟수 − 1)초, 최대 45초.
    /// 나머지(부활 위치·체력·무적·포탈 시간)는 기획서에 없어 가안이다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Companion Revive Data", fileName = "CompanionReviveData")]
    public class CompanionReviveData : ScriptableObject
    {
        [Header("부활 대기 (11/11 확정)")]
        [Tooltip("첫 번째로 쓰러졌을 때 부활까지 걸리는 시간 (초)")]
        [SerializeField] private float _baseWaitSeconds = 15f;
        [Tooltip("다시 쓰러질 때마다 늘어나는 시간 (초)")]
        [SerializeField] private float _waitPerDown = 10f;
        [Tooltip("부활 대기 최대 시간 (초)")]
        [SerializeField] private float _maxWaitSeconds = 45f;

        [Header("부활 (가안)")]
        [Tooltip("가안. 플레이어 뒤쪽 이 거리(m)에 나온다. 길이 없으면 플레이어 자리")]
        [SerializeField] private float _reviveDistance = 2.5f;
        [Tooltip("가안. 부활할 때 체력 비율 (0~1)")]
        [SerializeField, Range(0.05f, 1f)] private float _reviveHpRatio = 1f;
        [Tooltip("가안. 부활 직후 무적 시간 (초). 나오는 모션 동안 맞지 않게")]
        [SerializeField] private float _invulnerableSeconds = 2f;
        [Tooltip("가안. 부활 몇 초 전에 포탈 이펙트를 먼저 띄울지 (초)")]
        [SerializeField] private float _portalLeadSeconds = 0.8f;

        [Header("연출")]
        [Tooltip("쓰러질 때 이펙트 (VFX_Game_CompanionDown)")]
        [SerializeField] private GameObject _downVfx;
        [Tooltip("부활 자리에 여는 포탈 이펙트 (VFX_Game_Respawn)")]
        [SerializeField] private GameObject _portalVfx;
        [Tooltip("동료 부활 모션 (포탈에서 나오는 Spawn_Air). 직업 컨트롤러의 Revive 상태 모션을 동료만 이것으로 바꿔 재생한다")]
        [SerializeField] private AnimationClip _reviveClip;
        [Tooltip("직업 컨트롤러의 Revive 상태에 들어 있는 원래 모션 (Death_A_Reverse). 이 모션을 위 모션으로 바꾼다")]
        [SerializeField] private AnimationClip _originalReviveClip;
        [Tooltip("이펙트를 지우기까지 시간 (초)")]
        [SerializeField] private float _vfxLifetime = 4f;

        public float ReviveDistance => _reviveDistance;
        public float ReviveHpRatio => _reviveHpRatio;
        public float InvulnerableSeconds => _invulnerableSeconds;
        public float PortalLeadSeconds => _portalLeadSeconds;
        public GameObject DownVfx => _downVfx;
        public GameObject PortalVfx => _portalVfx;
        public AnimationClip ReviveClip => _reviveClip;
        public AnimationClip OriginalReviveClip => _originalReviveClip;
        public float VfxLifetime => _vfxLifetime;

        /// <summary>downCount번째로 쓰러졌을 때 부활 대기 시간 (1부터).</summary>
        public float GetWaitSeconds(int downCount)
        {
            return Mathf.Min(_baseWaitSeconds + _waitPerDown * (Mathf.Max(1, downCount) - 1), _maxWaitSeconds);
        }
    }
}
