using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 모든 소리의 입구 (「사운드 매니저 설계」). 씬에 하나 둔다 (03.Prefabs/Sound/SoundManager).
    /// 재생 요청이 오면 거리 → 최소 간격 → 같은 큐 동시 최대 → 전체 동시 최대 순서로 검사하고, 미리 만든 AudioSource 묶음에서 꺼내 낸다.
    /// 분류 볼륨·줄이기 효과·일시정지·듣는 위치(조작 캐릭터)도 여기서 처리한다.
    /// 매니저가 없거나 큐에 클립이 없으면 아무 일도 하지 않는다. 그래서 소리를 하나씩 넣어도 된다.
    /// 시간은 Time.unscaledTime 기준이다 (히트스톱·슬로우에 소리가 끌려가지 않게).
    /// </summary>
    public sealed class SoundManager : MonoBehaviour
    {
        // 묶음에 더 만들어 두는 자리. 밀려난 소리가 줄어드는 동안 새 소리가 쓸 자리다
        private const int FadingReserve = 8;
        private const int CategoryCount = 7;

        private sealed class Voice
        {
            public AudioSource Source;
            public SoundCue Cue;
            public SoundCategory Category;
            public SoundPriority Priority;
            public float BaseVolume;
            public float StartedAt;
            public float PlayAt;
            public int HandleId;
            public bool Active;
            public bool Stopping;
            public float StopStartedAt;
            public bool Paused;
            public float PausedAt;
            public Transform Follow;
            public bool HasFollow;
            public float AutoStopAt = -1f;
            public float FadeInSeconds;     // 11/30: 0이면 바로 제 크기
            public float StopFadeSeconds;   // 11/30: 0이면 설정의 StopFadeSeconds
        }

        private sealed class DuckInstance
        {
            public SoundSettings.DuckSettings Settings;
            public float StartedAt;
            public bool Released;
            public float ReleasedAt;
        }

        private struct RampState
        {
            public float LastTime;
            public float Pitch;
        }

        [SerializeField] private SoundLibrary _library;
        [SerializeField] private SoundSettings _settings;

        [Tooltip("켜면 시작할 때 다른 AudioListener(카메라)를 끄고, 조작 캐릭터를 따라가는 매니저의 것을 쓴다")]
        [SerializeField] private bool _takeOverListener = true;

        private static SoundManager _instance;

        private readonly List<Voice> _voices = new List<Voice>();
        private readonly List<DuckInstance> _ducks = new List<DuckInstance>();
        private readonly float[] _duckGain = new float[CategoryCount];
        private readonly Dictionary<(SoundCue, bool), float> _lastPlayed = new Dictionary<(SoundCue, bool), float>();
        private readonly Dictionary<SoundCue, int> _lastClip = new Dictionary<SoundCue, int>();
        private readonly Dictionary<SoundCue, RampState> _ramps = new Dictionary<SoundCue, RampState>();

        private Transform _listener;
        private Transform _orientation;
        private int _nextHandle = 1;

        private AudioSource _musicA;
        private AudioSource _musicB;
        private AudioSource _musicCurrent;
        private string _musicId;
        private float _musicFadeStart;
        private float _musicFadeSeconds;
        private float _musicBoost = 1f;
        private float _musicBoostTarget = 1f;
        private float _musicPreviousVolume;
        // 11/29 (송재현): 곡을 떠날 때 어디까지 들었는지. resume으로 돌아오면 그 자리부터 잇는다 (광폭화 곡 → 원래 곡)
        private static readonly Dictionary<AudioClip, float> MusicResumeTimes = new Dictionary<AudioClip, float>();

        // 배경음악 스피커는 씬이 바뀌어도 남겨 둔다. 다음 씬의 매니저가 이어받아, 같은 곡이면 끊기지 않고 다른 곡이면 교차 전환한다
        private static GameObject _sharedMusicHost;
        private static AudioSource _sharedMusicA;
        private static AudioSource _sharedMusicB;
        private static AudioSource _sharedMusicCurrent;
        private static AudioSource _sharedUi;   // 씬이 바뀌어도 끝까지 나는 UI 소리 (버튼 클릭으로 씬이 바로 넘어갈 때)
        private static string _sharedMusicId;
        private static float _sharedMusicBoost = 1f;

        public static SoundManager Instance => _instance;
        public static SoundSettings Settings => _instance != null ? _instance._settings : null;
        public static SoundLibrary Library => _instance != null ? _instance._library : null;

        /// <summary>위치 없이 (UI·전역 신호). 3D 큐면 듣는 위치에서 난다.</summary>
        public static SoundHandle Play(string id)
        {
            if (_instance == null)
            {
                return default;
            }

            return _instance.PlayInternal(id, _instance.ListenerPosition, null, 1f, 1f, 0f, null);
        }

        /// <summary>원샷. caster를 넘기면 플레이어/동료 자동 변환과 직업별 큐 선택이 된다.</summary>
        public static SoundHandle Play(string id, Vector3 position, GameObject caster = null)
        {
            return _instance != null ? _instance.PlayInternal(id, position, caster, 1f, 1f, 0f, null) : default;
        }

        /// <summary>음높이·볼륨 배율과 지연을 함께 준다 (적 종류별 음높이, 연계 단계, 순서가 있는 연출).</summary>
        public static SoundHandle PlayTuned(string id, Vector3 position, GameObject caster, float pitchScale,
            float volumeScale, float delay = 0f)
        {
            return _instance != null
                ? _instance.PlayInternal(id, position, caster, pitchScale, volumeScale, delay, null)
                : default;
        }

        /// <summary>반복. follow가 꺼지거나 사라지면 자동으로 꺼진다. 핸들로 끈다.</summary>
        public static SoundHandle PlayLoop(string id, GameObject follow, GameObject caster = null)
        {
            if (_instance == null || follow == null)
            {
                return default;
            }

            return _instance.PlayInternal(id, follow.transform.position, caster, 1f, 1f, 0f, follow.transform);
        }

        /// <summary>follow를 따라가는 반복음을 fadeInSeconds 동안 서서히 키우며 튼다 (11/30, 회복 제단처럼 은은하게 이어지는 소리).</summary>
        public static SoundHandle PlayLoop(string id, GameObject follow, float fadeInSeconds)
        {
            SoundHandle handle = PlayLoop(id, follow);
            Voice voice = _instance != null ? _instance.FindVoice(handle) : null;
            if (voice != null && fadeInSeconds > 0f)
            {
                voice.FadeInSeconds = fadeInSeconds;
                voice.Source.volume = 0f;
            }

            return handle;
        }

        /// <summary>fadeSeconds 동안 서서히 줄이며 끈다 (11/30).</summary>
        public static void Stop(SoundHandle handle, float fadeSeconds)
        {
            Voice voice = _instance != null ? _instance.FindVoice(handle) : null;
            if (voice == null)
            {
                return;
            }

            voice.StopFadeSeconds = fadeSeconds;
            _instance.BeginStop(voice);
        }

        private Voice FindVoice(SoundHandle handle)
        {
            if (!handle.IsValid)
            {
                return null;
            }

            foreach (Voice voice in _voices)
            {
                if (voice.Active && voice.HandleId == handle.Id)
                {
                    return voice;
                }
            }

            return null;
        }

        public static void Stop(SoundHandle handle)
        {
            if (_instance == null || !handle.IsValid)
            {
                return;
            }

            foreach (Voice voice in _instance._voices)
            {
                if (voice.Active && voice.HandleId == handle.Id)
                {
                    _instance.BeginStop(voice);
                    return;
                }
            }
        }

        /// <summary>반복 소리가 이 시각(unscaled)이 지나면 저절로 꺼지게 한다. 끝 알림이 없는 스킬의 안전장치.</summary>
        public static void StopAfter(SoundHandle handle, float seconds)
        {
            if (_instance == null || !handle.IsValid)
            {
                return;
            }

            foreach (Voice voice in _instance._voices)
            {
                if (voice.Active && voice.HandleId == handle.Id)
                {
                    voice.AutoStopAt = Time.unscaledTime + seconds;
                    return;
                }
            }
        }

        /// <summary>소리 없이 줄이기 효과만 건다.</summary>
        public static void Duck(DuckPreset preset)
        {
            if (_instance != null)
            {
                _instance.StartDuck(preset);
            }
        }

        /// <summary>유지 시간이 음수인 효과(사망)를 풀어 준다.</summary>
        public static void ReleaseDuck(DuckPreset preset)
        {
            if (_instance == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            foreach (DuckInstance duck in _instance._ducks)
            {
                if (duck.Settings.Preset == preset && !duck.Released)
                {
                    duck.Released = true;
                    duck.ReleasedAt = now;
                }
            }
        }

        /// <summary>
        /// 배경음악을 바꾼다. 같은 곡이면 키우는 양만 바꾼다. 곡이 비어 있으면 조용히 줄여 끈다.
        /// resume이면 그 곡을 마지막으로 떠났던 자리부터 다시 튼다 (처음 트는 곡이면 처음부터).
        /// </summary>
        public static void PlayMusic(string id, float fadeSeconds, float boostDecibels = 0f, bool resume = false)
        {
            if (_instance != null)
            {
                _instance.SwitchMusic(id, fadeSeconds, boostDecibels, resume);
            }
        }

        /// <summary>
        /// 씬이 바뀌어도 끊기지 않는 UI 소리 (버튼을 누르자마자 다음 씬으로 넘어가는 클릭음). 위치·겹침 검사 없이 한 번 낸다.
        /// </summary>
        public static void PlayPersistentUI(string id)
        {
            if (_instance == null || _instance._library == null || _instance._settings == null || _sharedUi == null)
            {
                return;
            }

            SoundCue cue = _instance._library.Find(id, null);
            if (cue == null || !cue.HasClip)
            {
                return;
            }

            float volume = cue.Volume * _instance._settings.GetCategoryVolume(cue.Category);
            _sharedUi.pitch = 1f + Random.Range(-cue.PitchVariation, cue.PitchVariation);
            _sharedUi.PlayOneShot(_instance.PickClip(cue), volume);
        }

        /// <summary>이 이름표의 큐에 소리가 들어 있는가 (BGM 전투 곡이 비었는지 확인 등).</summary>
        public static bool HasSound(string id)
        {
            if (_instance == null || _instance._library == null)
            {
                return false;
            }

            SoundCue cue = _instance._library.Find(id, null);
            return cue != null && cue.HasClip;
        }

        /// <summary>지금 조작 중인 캐릭터인가 (플레이어/동료 판정).</summary>
        public static bool IsControlled(GameObject obj)
        {
            GameObject controlled = PartyControl.Controlled;
            return obj != null && controlled != null &&
                   (obj == controlled || obj.transform.IsChildOf(controlled.transform));
        }

        /// <summary>파티원이면 그 직업. 직업별 큐를 고를 때 쓴다.</summary>
        public static bool TryGetClass(GameObject obj, out ClassType classType)
        {
            if (obj != null)
            {
                foreach (PartyMember member in Party.Members)
                {
                    if (member.Object != null &&
                        (member.Object == obj || obj.transform.IsChildOf(member.Object.transform)))
                    {
                        classType = member.Class;
                        return true;
                    }
                }
            }

            classType = default;
            return false;
        }

        private Vector3 ListenerPosition => _listener != null ? _listener.position : transform.position;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Debug.LogWarning("[SoundManager] 씬에 매니저가 둘 이상이라 나중 것을 끈다.", this);
                enabled = false;
                return;
            }

            _instance = this;
            int count = (_settings != null ? _settings.MaxVoices : 24) + FadingReserve;
            for (int i = 0; i < count; i++)
            {
                _voices.Add(new Voice { Source = CreateSource("Voice " + i) });
            }

            TakeOverMusic();

            for (int i = 0; i < CategoryCount; i++)
            {
                _duckGain[i] = 1f;
            }
        }

        private void Start()
        {
            SetUpListener();
        }

        private void OnEnable()
        {
            GameEvents.PlayerDied += OnPlayerDied;
            GameEvents.PlayerRespawned += OnPlayerRespawned;
            PartyControl.ControlledChanged += OnControlledChanged;
        }

        private void OnDisable()
        {
            GameEvents.PlayerDied -= OnPlayerDied;
            GameEvents.PlayerRespawned -= OnPlayerRespawned;
            PartyControl.ControlledChanged -= OnControlledChanged;
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
                _sharedMusicCurrent = _musicCurrent;
                _sharedMusicId = _musicId;
                _sharedMusicBoost = _musicBoost;
            }
        }

        private void TakeOverMusic()
        {
            if (_sharedMusicHost == null)
            {
                _sharedMusicHost = new GameObject("SoundManager Music");
                DontDestroyOnLoad(_sharedMusicHost);
                _sharedMusicA = CreateMusicSource("Music A");
                _sharedMusicB = CreateMusicSource("Music B");
                _sharedUi = CreateMusicSource("UI (persistent)");
                _sharedUi.loop = false;
                // 11/30: 일시정지 메뉴가 AudioListener.pause로 모든 소리를 멈춰도 메뉴 소리(클릭·열고 닫기·설정 막대)는 들리게 한다
                _sharedUi.ignoreListenerPause = true;
                _sharedMusicCurrent = _sharedMusicA;
                _sharedMusicId = null;
                _sharedMusicBoost = 1f;
            }

            _musicA = _sharedMusicA;
            _musicB = _sharedMusicB;
            _musicCurrent = _sharedMusicCurrent != null ? _sharedMusicCurrent : _sharedMusicA;
            _musicId = _sharedMusicId;
            _musicBoost = _sharedMusicBoost;
            _musicBoostTarget = _sharedMusicBoost;
            _musicPreviousVolume = 0f;
        }

        private static AudioSource CreateMusicSource(string sourceName)
        {
            var child = new GameObject(sourceName);
            child.transform.SetParent(_sharedMusicHost.transform, false);
            AudioSource source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            return source;
        }

        private void LateUpdate()
        {
            float now = Time.unscaledTime;
            FollowControlled();
            UpdateDucks(now);
            UpdateVoices(now);
            UpdateMusic(now);
        }

        private AudioSource CreateSource(string sourceName)
        {
            var child = new GameObject(sourceName);
            child.transform.SetParent(transform, false);
            AudioSource source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.dopplerLevel = 0f;
            return source;
        }

        // ── 재생 ──

        private SoundHandle PlayInternal(string id, Vector3 position, GameObject caster, float pitchScale,
            float volumeScale, float delay, Transform follow)
        {
            if (_library == null || _settings == null || string.IsNullOrEmpty(id))
            {
                return default;
            }

            ClassType? classType = TryGetClass(caster, out ClassType found) ? found : (ClassType?)null;
            SoundCue cue = _library.Find(id, classType);
            if (cue == null || !cue.HasClip)
            {
                return default;
            }

            bool byCompanion = cue.Category == SoundCategory.Character && caster != null && !IsControlled(caster);
            if (byCompanion && cue.PlayerOnly)
            {
                return default;
            }

            SoundCategory category = byCompanion ? SoundCategory.Companion : cue.Category;
            SoundPriority priority = cue.Priority;
            if (byCompanion && priority != SoundPriority.Essential && priority > SoundPriority.Low)
            {
                priority--;
            }

            float now = Time.unscaledTime;

            // 1. 거리
            if (!cue.Is2D && _listener != null &&
                (position - _listener.position).sqrMagnitude > cue.MaxDistance * cue.MaxDistance)
            {
                return default;
            }

            // 2. 최소 간격
            // 간격·동시 개수는 플레이어와 동료를 따로 센다 (동료 피격음이 내 피격음을 막지 않게)
            (SoundCue, bool) key = (cue, byCompanion);
            if (_lastPlayed.TryGetValue(key, out float last) && now - last < cue.MinInterval)
            {
                return default;
            }

            // 3. 같은 큐 동시 최대
            if (CountPlaying(cue, category) >= cue.MaxConcurrent)
            {
                if (priority < SoundPriority.High)
                {
                    return default;
                }

                BeginStop(FindOldest(cue, category));
            }

            // 4. 전체 동시 최대
            Voice voice = AcquireVoice(priority);
            if (voice == null)
            {
                return default;
            }

            _lastPlayed[key] = now;
            StartVoice(voice, cue, category, priority, position, pitchScale, cue.Volume * volumeScale, delay, follow, now);

            // 연발: 같은 큐를 짧은 간격으로 더 낸다 (쌍석궁 우클릭처럼 여러 발이 한꺼번에 나가는 소리). 반복 소리에는 쓰지 않는다
            if (cue.BurstCount > 1 && follow == null && !cue.Loop)
            {
                for (int i = 1; i < cue.BurstCount; i++)
                {
                    Voice extra = AcquireVoice(priority);
                    if (extra == null)
                    {
                        break;
                    }

                    float extraVolume = cue.Volume * volumeScale * Mathf.Pow(cue.BurstVolume, i);
                    StartVoice(extra, cue, category, priority, position, pitchScale, extraVolume, delay + cue.BurstSpacing * i, null, now);
                }
            }

            if (!byCompanion && cue.Duck != DuckPreset.None)
            {
                StartDuck(cue.Duck);
            }

            return new SoundHandle(voice.HandleId);
        }

        private void StartVoice(Voice voice, SoundCue cue, SoundCategory category, SoundPriority priority, Vector3 position,
            float pitchScale, float baseVolume, float delay, Transform follow, float now)
        {
            AudioSource source = voice.Source;
            source.clip = PickClip(cue);
            // PlayLoop으로 부르면 큐 설정과 상관없이 반복한다
            source.loop = cue.Loop || follow != null;
            source.pitch = (1f + Random.Range(-cue.PitchVariation, cue.PitchVariation)) * pitchScale * NextRamp(cue, now);
            source.spatialBlend = cue.Is2D ? 0f : _settings.SpatialBlend;
            source.minDistance = _settings.FullVolumeDistance;
            source.maxDistance = Mathf.Max(cue.MaxDistance, _settings.FullVolumeDistance + 0.1f);
            source.transform.position = position;

            voice.Cue = cue;
            voice.Category = category;
            voice.Priority = priority;
            voice.BaseVolume = baseVolume;
            voice.StartedAt = now;
            voice.PlayAt = now + delay;
            voice.HandleId = _nextHandle++;
            voice.Active = true;
            voice.Stopping = false;
            voice.Paused = false;
            voice.Follow = follow;
            voice.HasFollow = follow != null;
            voice.AutoStopAt = -1f;
            voice.FadeInSeconds = 0f;
            voice.StopFadeSeconds = 0f;
            source.volume = ComputeVolume(voice, 1f);

            if (delay > 0f)
            {
                source.PlayDelayed(delay);
            }
            else
            {
                source.Play();
            }
        }

        private int CountPlaying(SoundCue cue, SoundCategory category)
        {
            int count = 0;
            foreach (Voice voice in _voices)
            {
                if (voice.Active && !voice.Stopping && voice.Cue == cue && voice.Category == category)
                {
                    count++;
                }
            }

            return count;
        }

        private Voice FindOldest(SoundCue cue, SoundCategory category)
        {
            Voice oldest = null;
            foreach (Voice voice in _voices)
            {
                if (voice.Active && !voice.Stopping && voice.Cue == cue && voice.Category == category &&
                    (oldest == null || voice.StartedAt < oldest.StartedAt))
                {
                    oldest = voice;
                }
            }

            return oldest;
        }

        // 자리가 남으면 빈 자리, 모자라면 우선순위가 가장 낮고 오래된 소리를 밀어낸다.
        // 필수는 같은 필수도 밀어낸다. 낮음은 밀어내지 못한다.
        private Voice AcquireVoice(SoundPriority priority)
        {
            int playing = 0;
            foreach (Voice voice in _voices)
            {
                if (voice.Active && !voice.Stopping)
                {
                    playing++;
                }
            }

            if (playing >= _settings.MaxVoices)
            {
                Voice victim = null;
                foreach (Voice voice in _voices)
                {
                    if (!voice.Active || voice.Stopping)
                    {
                        continue;
                    }

                    bool canSteal = voice.Priority < priority ||
                                    (priority == SoundPriority.Essential && voice.Priority == SoundPriority.Essential);
                    if (!canSteal)
                    {
                        continue;
                    }

                    if (victim == null || voice.Priority < victim.Priority ||
                        (voice.Priority == victim.Priority && voice.StartedAt < victim.StartedAt))
                    {
                        victim = voice;
                    }
                }

                if (victim == null)
                {
                    return null;
                }

                BeginStop(victim);
            }

            foreach (Voice voice in _voices)
            {
                if (!voice.Active)
                {
                    return voice;
                }
            }

            // 줄어드는 소리가 자리를 다 차지했으면 가장 먼저 줄기 시작한 것을 바로 끈다
            Voice earliest = null;
            foreach (Voice voice in _voices)
            {
                if (voice.Stopping && (earliest == null || voice.StopStartedAt < earliest.StopStartedAt))
                {
                    earliest = voice;
                }
            }

            if (earliest != null)
            {
                Release(earliest);
            }

            return earliest;
        }

        private AudioClip PickClip(SoundCue cue)
        {
            AudioClip[] clips = cue.Clips;
            int valid = 0;
            foreach (AudioClip clip in clips)
            {
                if (clip != null)
                {
                    valid++;
                }
            }

            _lastClip.TryGetValue(cue, out int lastIndex);
            int pick = Random.Range(0, valid);
            if (valid > 1 && pick == lastIndex)
            {
                pick = (pick + 1) % valid;
            }

            _lastClip[cue] = pick;
            int seen = 0;
            foreach (AudioClip clip in clips)
            {
                if (clip == null)
                {
                    continue;
                }

                if (seen == pick)
                {
                    return clip;
                }

                seen++;
            }

            return null;
        }

        private float NextRamp(SoundCue cue, float now)
        {
            if (cue.RampStep <= 0f)
            {
                return 1f;
            }

            float pitch = 1f;
            if (_ramps.TryGetValue(cue, out RampState state) && now - state.LastTime <= cue.RampResetSeconds)
            {
                pitch = Mathf.Min(state.Pitch + cue.RampStep, 1f + cue.RampMax);
            }

            _ramps[cue] = new RampState { LastTime = now, Pitch = pitch };
            return pitch;
        }

        private void BeginStop(Voice voice)
        {
            if (voice == null || !voice.Active || voice.Stopping)
            {
                return;
            }

            if (_settings.StopFadeSeconds <= 0f)
            {
                Release(voice);
                return;
            }

            voice.Stopping = true;
            voice.StopStartedAt = Time.unscaledTime;
        }

        private static void Release(Voice voice)
        {
            voice.Source.Stop();
            voice.Source.clip = null;
            voice.Active = false;
            voice.Stopping = false;
            voice.Paused = false;
            voice.Follow = null;
            voice.HasFollow = false;
        }

        // ── 매 프레임 ──

        private void UpdateVoices(float now)
        {
            bool paused = TimeControl.IsPaused;
            foreach (Voice voice in _voices)
            {
                if (!voice.Active)
                {
                    continue;
                }

                AudioSource source = voice.Source;

                // 게임이 멈추면 게임 소리는 일시정지, UI는 그대로
                bool shouldPause = paused && voice.Category != SoundCategory.UI;
                if (shouldPause != voice.Paused)
                {
                    voice.Paused = shouldPause;
                    if (shouldPause)
                    {
                        voice.PausedAt = now;
                        source.Pause();
                    }
                    else
                    {
                        // 멈춰 있던 시간만큼 자동 정지·지연 시작 시각을 미룬다 (스킬 트리를 열었다 닫아도 반복 소리가 일찍 꺼지지 않게)
                        float pausedFor = now - voice.PausedAt;
                        if (voice.AutoStopAt >= 0f)
                        {
                            voice.AutoStopAt += pausedFor;
                        }

                        voice.PlayAt += pausedFor;
                        source.UnPause();
                    }
                }

                if (voice.HasFollow)
                {
                    if (voice.Follow == null || !voice.Follow.gameObject.activeInHierarchy)
                    {
                        BeginStop(voice);
                    }
                    else
                    {
                        source.transform.position = voice.Follow.position;
                    }
                }

                if (voice.AutoStopAt >= 0f && now >= voice.AutoStopAt && !voice.Paused)
                {
                    BeginStop(voice);
                }

                // 11/30: 서서히 켜지는 반복음 (PlayLoop의 fadeInSeconds)
                float fade = voice.FadeInSeconds > 0f ? Mathf.Clamp01((now - voice.StartedAt) / voice.FadeInSeconds) : 1f;
                if (voice.Stopping)
                {
                    float stopFade = voice.StopFadeSeconds > 0f ? voice.StopFadeSeconds : _settings.StopFadeSeconds;
                    fade *= 1f - (now - voice.StopStartedAt) / Mathf.Max(0.0001f, stopFade);
                    if (fade <= 0f)
                    {
                        Release(voice);
                        continue;
                    }
                }

                if (!voice.Paused && now >= voice.PlayAt && !source.isPlaying)
                {
                    Release(voice);
                    continue;
                }

                source.volume = ComputeVolume(voice, fade);
            }
        }

        private float ComputeVolume(Voice voice, float fade)
        {
            return voice.BaseVolume * _settings.GetCategoryVolume(voice.Category) * _duckGain[(int)voice.Category] * fade;
        }

        // ── 줄이기 효과 ──

        private void StartDuck(DuckPreset preset)
        {
            if (_settings == null || preset == DuckPreset.None)
            {
                return;
            }

            SoundSettings.DuckSettings duckSettings = _settings.GetDuck(preset);
            if (duckSettings == null)
            {
                return;
            }

            float now = Time.unscaledTime;

            // 같은 효과가 걸려 있으면 지금 깊이에서 이어서 유지 시간을 새로 센다 (출렁이지 않게)
            float startedAt = now;
            for (int i = _ducks.Count - 1; i >= 0; i--)
            {
                DuckInstance existing = _ducks[i];
                if (existing.Settings.Preset != preset)
                {
                    continue;
                }

                float envelope = Envelope(existing, now);
                startedAt = now - duckSettings.AttackSeconds * envelope;
                _ducks.RemoveAt(i);
            }

            _ducks.Add(new DuckInstance { Settings = duckSettings, StartedAt = startedAt });
        }

        private void UpdateDucks(float now)
        {
            for (int c = 0; c < CategoryCount; c++)
            {
                _duckGain[c] = 1f;
            }

            for (int i = _ducks.Count - 1; i >= 0; i--)
            {
                DuckInstance duck = _ducks[i];
                float envelope = Envelope(duck, now);
                if (envelope <= 0f && now - duck.StartedAt > duck.Settings.AttackSeconds)
                {
                    _ducks.RemoveAt(i);
                    continue;
                }

                foreach (SoundCategory target in duck.Settings.Targets)
                {
                    float decibels = target == SoundCategory.BGM && duck.Settings.BgmDecibels != 0f
                        ? duck.Settings.BgmDecibels
                        : duck.Settings.Decibels;
                    float gain = Mathf.Lerp(1f, DecibelsToGain(decibels), envelope);
                    int index = (int)target;
                    _duckGain[index] = Mathf.Min(_duckGain[index], gain);
                }
            }
        }

        // 0 = 효과 없음, 1 = 최대로 줄인 상태
        private static float Envelope(DuckInstance duck, float now)
        {
            SoundSettings.DuckSettings s = duck.Settings;
            float t = now - duck.StartedAt;
            if (t < s.AttackSeconds)
            {
                return s.AttackSeconds > 0f ? t / s.AttackSeconds : 1f;
            }

            float holdEnd;
            if (s.HoldSeconds < 0f)
            {
                if (!duck.Released)
                {
                    return 1f;
                }

                holdEnd = duck.ReleasedAt;
            }
            else
            {
                holdEnd = duck.StartedAt + s.AttackSeconds + s.HoldSeconds;
            }

            if (now < holdEnd)
            {
                return 1f;
            }

            return s.ReleaseSeconds > 0f ? Mathf.Clamp01(1f - (now - holdEnd) / s.ReleaseSeconds) : 0f;
        }

        private static float DecibelsToGain(float decibels)
        {
            return Mathf.Pow(10f, decibels / 20f);
        }

        // ── 배경음악 ──

        private void SwitchMusic(string id, float fadeSeconds, float boostDecibels, bool resume)
        {
            _musicBoostTarget = DecibelsToGain(boostDecibels);
            if (id == _musicId)
            {
                return;
            }

            _musicId = id;
            SoundCue cue = _library != null ? _library.Find(id, null) : null;
            AudioSource next = _musicCurrent == _musicA ? _musicB : _musicA;
            _musicPreviousVolume = _musicCurrent.volume;
            if (_musicCurrent.clip != null && _musicCurrent.isPlaying)
            {
                MusicResumeTimes[_musicCurrent.clip] = _musicCurrent.time;
            }

            next.Stop();
            if (cue != null && cue.HasClip)
            {
                next.clip = PickClip(cue);
                next.pitch = 1f;
                next.volume = 0f;
                if (resume && MusicResumeTimes.TryGetValue(next.clip, out float resumeTime) && resumeTime < next.clip.length)
                {
                    next.time = resumeTime;
                }

                next.Play();
            }
            else
            {
                next.clip = null;
            }

            _musicCurrent = next;
            _musicFadeStart = Time.unscaledTime;
            _musicFadeSeconds = fadeSeconds;
        }

        private void UpdateMusic(float now)
        {
            if (_settings == null)
            {
                return;
            }

            // 전투 곡이 없을 때 키우는 양도 전환 시간에 걸쳐 바꾼다 (갑자기 커지지 않게)
            _musicBoost = Mathf.MoveTowards(_musicBoost, _musicBoostTarget,
                Time.unscaledDeltaTime / Mathf.Max(0.01f, _settings.CombatCrossfadeSeconds));
            float weight = _musicFadeSeconds > 0f ? Mathf.Clamp01((now - _musicFadeStart) / _musicFadeSeconds) : 1f;
            float gain = _settings.GetCategoryVolume(SoundCategory.BGM) * _duckGain[(int)SoundCategory.BGM];
            if (TimeControl.IsPaused)
            {
                gain *= DecibelsToGain(_settings.PausedBgmDecibels);
            }

            SoundCue cue = _library != null ? _library.Find(_musicId, null) : null;
            float cueVolume = cue != null ? cue.Volume : 1f;
            AudioSource previous = _musicCurrent == _musicA ? _musicB : _musicA;

            // 11/29 (송재현): 같은 세기 교차(sin·cos)로 바꾸는 도중 소리가 푹 꺼지지 않게 한다
            float fadeIn = Mathf.Sin(weight * Mathf.PI * 0.5f);
            float fadeOut = Mathf.Cos(weight * Mathf.PI * 0.5f);
            _musicCurrent.volume = cueVolume * gain * _musicBoost * fadeIn;
            if (previous.isPlaying)
            {
                previous.volume = _musicPreviousVolume * fadeOut;
                if (weight >= 1f)
                {
                    previous.Stop();
                }
            }
        }

        // ── 듣는 위치 ──

        private void SetUpListener()
        {
            if (!_takeOverListener)
            {
                return;
            }

            // shortcut: 시작할 때 한 번만 찾는다. 카메라가 나중에 생기면 조작 캐릭터가 바뀔 때 다시 찾는다
            foreach (AudioListener other in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
            {
                if (_listener != null && other.transform == _listener)
                {
                    continue;
                }

                if (other.enabled)
                {
                    if (_orientation == null)
                    {
                        _orientation = other.transform;
                    }

                    other.enabled = false;
                }
            }

            if (_listener == null)
            {
                var listenerObject = new GameObject("Listener");
                listenerObject.transform.SetParent(transform, false);
                listenerObject.AddComponent<AudioListener>();
                _listener = listenerObject.transform;
            }
        }

        private void FollowControlled()
        {
            if (_listener == null)
            {
                return;
            }

            GameObject controlled = PartyControl.Controlled;
            if (controlled != null)
            {
                _listener.position = controlled.transform.position;
            }
            else if (_orientation != null)
            {
                _listener.position = _orientation.position;
            }

            // 화면 좌우와 소리 좌우를 맞춘다 (카메라의 수평 방향)
            if (_orientation != null)
            {
                var forward = Vector3.ProjectOnPlane(_orientation.forward, Vector3.up);
                if (forward.sqrMagnitude > 0.0001f)
                {
                    _listener.rotation = Quaternion.LookRotation(forward, Vector3.up);
                }
            }
        }

        private void OnControlledChanged(GameObject previous, GameObject next)
        {
            SetUpListener();
        }

        // 플레이어가 쓰러지면 게임 쪽 반복 소리(스킬·붙잡힘·심지 등)를 정리한다. 원샷은 사망 효과로 줄인 채 끝까지 둔다
        private void OnPlayerDied()
        {
            foreach (Voice voice in _voices)
            {
                if (voice.Active && voice.Source.loop && voice.Category != SoundCategory.UI)
                {
                    BeginStop(voice);
                }
            }
        }

        private void OnPlayerRespawned()
        {
            ReleaseDuck(DuckPreset.Death);
        }
    }
}
