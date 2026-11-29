using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 동료 쓰러짐·부활 수치와 연출 (JH33). 부활 대기는 11/11 확정 규칙: 15 + 10 × (쓰러진 횟수 − 1)초, 최대 45초.
    /// 몸이 사라지는 시간·부활 거리·체력·무적은 일정표 JH33 완료 기준 값이고, 포탈을 먼저 여는 시간만 가안이다.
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

        [Header("쓰러짐·부활 (JH33 완료 기준)")]
        [Tooltip("쓰러진 뒤 몸이 사라지기까지 시간 (초)")]
        [SerializeField] private float _hideBodySeconds = 2f;
        [Tooltip("플레이어 뒤쪽 이 거리(m)에 나온다 (기준: 플레이어 주변 3~5m 이동 가능 지점). 길이 없으면 플레이어 근처")]
        [SerializeField] private float _reviveDistance = 4f;
        [Tooltip("부활할 때 체력 비율 (0~1)")]
        [SerializeField, Range(0.05f, 1f)] private float _reviveHpRatio = 0.5f;
        [Tooltip("부활 직후 무적 시간 (초)")]
        [SerializeField] private float _invulnerableSeconds = 2f;

        [Header("부활 연출 (가안)")]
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

        [Header("쓰러질 때 대사 (11/29 가안)")]
        [Tooltip("가안. 광전사가 쓰러질 때 말풍선 (하나를 무작위로)")]
        [SerializeField] private string[] _berserkerDownLines = { "크윽… 금방 돌아간다!", "이 정도로… 안 끝나!" };
        [Tooltip("가안. 쌍석궁이 쓰러질 때 말풍선")]
        [SerializeField] private string[] _crossbowDownLines = { "윽… 잠깐만 버텨 줘!", "미안… 먼저 쉴게…" };
        [Tooltip("가안. 마법사가 쓰러질 때 말풍선")]
        [SerializeField] private string[] _mageDownLines = { "마나가… 바닥났어…", "조금만… 기다려 줘!" };

        public float HideBodySeconds => _hideBodySeconds;
        public float ReviveDistance => _reviveDistance;
        public float ReviveHpRatio => _reviveHpRatio;
        public float InvulnerableSeconds => _invulnerableSeconds;
        public float PortalLeadSeconds => _portalLeadSeconds;
        public GameObject DownVfx => _downVfx;
        public GameObject PortalVfx => _portalVfx;
        public AnimationClip ReviveClip => _reviveClip;
        public AnimationClip OriginalReviveClip => _originalReviveClip;
        public float VfxLifetime => _vfxLifetime;

        /// <summary>그 직업이 쓰러질 때 할 말 하나 (무작위). 없으면 null.</summary>
        public string PickDownLine(ClassType classType)
        {
            string[] lines = classType switch
            {
                ClassType.Crossbow => _crossbowDownLines,
                ClassType.Mage => _mageDownLines,
                _ => _berserkerDownLines,
            };

            return lines != null && lines.Length > 0 ? lines[Random.Range(0, lines.Length)] : null;
        }

        /// <summary>downCount번째로 쓰러졌을 때 부활 대기 시간 (1부터).</summary>
        public float GetWaitSeconds(int downCount)
        {
            return Mathf.Min(_baseWaitSeconds + _waitPerDown * (Mathf.Max(1, downCount) - 1), _maxWaitSeconds);
        }
    }
}
