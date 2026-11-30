using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 소리 하나의 값 (「사운드 큐 설계표」 한 줄). 클립을 비워 두면 재생 요청이 와도 조용히 넘어간다.
    /// 소리를 구해 오면 클립만 넣고, 들어보고 볼륨을 고친다. 런타임에 값을 바꾸지 않는다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Sound/Sound Cue", fileName = "SFX_")]
    public sealed class SoundCue : ScriptableObject
    {
        [Tooltip("여러 개면 매번 하나를 고른다 (직전과 같은 건 피함)")]
        [SerializeField] private AudioClip[] _clips = new AudioClip[0];

        [SerializeField] private SoundCategory _category = SoundCategory.Character;
        [SerializeField] private SoundPriority _priority = SoundPriority.Normal;

        [Tooltip("큐 자체 크기. 최종 크기 = 분류 볼륨 × 이 값")]
        [SerializeField, Range(0f, 1f)] private float _volume = 1f;

        [Tooltip("음높이 흔들림 (0.05 = ±5%)")]
        [SerializeField, Range(0f, 0.5f)] private float _pitchVariation = 0.05f;

        [Tooltip("같은 큐를 다시 내기까지 최소 간격 (초)")]
        [SerializeField, Min(0f)] private float _minInterval = 0.05f;

        [Tooltip("같은 큐가 동시에 나는 최대 개수")]
        [SerializeField, Min(1)] private int _maxConcurrent = 3;

        [Tooltip("켜면 위치 없이 들린다 (UI·BGM·전역 신호)")]
        [SerializeField] private bool _is2D;

        [Tooltip("이보다 멀면 재생하지 않는다 (m). 2D는 무시")]
        [SerializeField, Min(1f)] private float _maxDistance = 25f;

        [Tooltip("반복 소리 (PlayLoop로 켜고 핸들로 끈다)")]
        [SerializeField] private bool _loop;

        [Tooltip("이 소리가 날 때 다른 소리를 줄이는 효과. 동료가 낸 소리는 효과 없음")]
        [SerializeField] private DuckPreset _duck = DuckPreset.None;

        [Tooltip("켜면 동료가 낼 때는 재생하지 않는다 (걸음)")]
        [SerializeField] private bool _playerOnly;

        [Header("연발 (여러 발이 한꺼번에 나가는 소리)")]
        [Tooltip("한 번 부르면 이 개수만큼 겹쳐 낸다. 1이면 끔 (11/24 쌍석궁 우클릭용)")]
        [SerializeField, Min(1)] private int _burstCount = 1;

        [Tooltip("연발 사이 간격 (초)")]
        [SerializeField, Min(0f)] private float _burstSpacing = 0.05f;

        [Tooltip("뒤 발마다 곱하는 크기 (0.8이면 두 번째 0.8, 세 번째 0.64)")]
        [SerializeField, Range(0f, 1f)] private float _burstVolume = 0.8f;

        [Header("연속 재생 음높이 상승 (경험치 줍기)")]
        [Tooltip("연속으로 날 때마다 올리는 음높이 (0.02 = +2%). 0이면 끔")]
        [SerializeField, Min(0f)] private float _rampStep;

        [Tooltip("최대 상승 (0.2 = +20%)")]
        [SerializeField, Min(0f)] private float _rampMax;

        [Tooltip("이 시간(초) 동안 다시 안 나면 처음 음높이로")]
        [SerializeField, Min(0f)] private float _rampResetSeconds = 1f;

        public AudioClip[] Clips => _clips;
        public SoundCategory Category => _category;
        public SoundPriority Priority => _priority;
        public float Volume => _volume;
        public float PitchVariation => _pitchVariation;
        public float MinInterval => _minInterval;
        public int MaxConcurrent => _maxConcurrent;
        public bool Is2D => _is2D;
        public float MaxDistance => _maxDistance;
        public bool Loop => _loop;
        public DuckPreset Duck => _duck;
        public bool PlayerOnly => _playerOnly;
        public int BurstCount => _burstCount;
        public float BurstSpacing => _burstSpacing;
        public float BurstVolume => _burstVolume;
        public float RampStep => _rampStep;
        public float RampMax => _rampMax;
        public float RampResetSeconds => _rampResetSeconds;

        public bool HasClip
        {
            get
            {
                if (_clips == null)
                {
                    return false;
                }

                foreach (AudioClip clip in _clips)
                {
                    if (clip != null)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

#if UNITY_EDITOR
        /// <summary>에디터 도구·테스트에서 값을 한 번에 채울 때만 쓴다.</summary>
        public void EditorInit(SoundCategory category, SoundPriority priority, float volume, float pitchVariation,
            float minInterval, int maxConcurrent, bool is2D, float maxDistance, bool loop, DuckPreset duck, bool playerOnly)
        {
            _category = category;
            _priority = priority;
            _volume = volume;
            _pitchVariation = pitchVariation;
            _minInterval = minInterval;
            _maxConcurrent = maxConcurrent;
            _is2D = is2D;
            _maxDistance = maxDistance;
            _loop = loop;
            _duck = duck;
            _playerOnly = playerOnly;
        }
#endif
    }
}
