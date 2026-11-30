using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 플레이어가 설정 화면에서 바꾸는 값. PlayerPrefs에 저장하고, 게임을 켜면 한 번 읽는다. 게임플레이 수치가 아니라 기기 설정이다.
    /// 11/29 (송재현): 전체 소리 하나를 배경음악·효과음 둘로 나눴다. SoundSettings.GetCategoryVolume이 BGM 분류에는 MusicVolume을,
    /// 나머지 분류(경고·캐릭터·동료·적·기믹·UI)에는 SfxVolume을 곱한다. 화면 모드(전체 화면/창 모드)는 뺐다.
    /// 소리 크기는 매 프레임 읽혀서 값을 정적 필드에 들고 있다 (PlayerPrefs를 매번 읽지 않게).
    /// </summary>
    public static class GameSettings
    {
        private const string MusicVolumeKey = "Settings.MusicVolume";
        private const string SfxVolumeKey = "Settings.SfxVolume";

        private static float _musicVolume = 1f;
        private static float _sfxVolume = 1f;

        /// <summary>배경음악 크기 (0~1).</summary>
        public static float MusicVolume
        {
            get => _musicVolume;
            set
            {
                _musicVolume = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(MusicVolumeKey, _musicVolume);
            }
        }

        /// <summary>효과음 크기 (0~1). 배경음악을 뺀 모든 소리.</summary>
        public static float SfxVolume
        {
            get => _sfxVolume;
            set
            {
                _sfxVolume = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(SfxVolumeKey, _sfxVolume);
            }
        }

        /// <summary>설정 화면을 닫을 때 디스크에 쓴다.</summary>
        public static void Save()
        {
            PlayerPrefs.Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplySaved()
        {
            _musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicVolumeKey, 1f));
            _sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(SfxVolumeKey, 1f));
            AudioListener.volume = 1f;   // 예전 '전체 소리'가 줄여 둔 값을 되돌린다
        }
    }
}
