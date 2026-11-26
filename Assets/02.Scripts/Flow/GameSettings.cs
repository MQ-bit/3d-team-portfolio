using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 플레이어가 설정 화면에서 바꾸는 값 (전체 소리, 화면 모드). PlayerPrefs에 저장하고, 게임을 켜면 한 번 적용한다.
    /// 게임플레이 수치가 아니라 기기 설정이다.
    /// </summary>
    public static class GameSettings
    {
        private const string MasterVolumeKey = "Settings.MasterVolume";
        private const string FullscreenKey = "Settings.Fullscreen";

        /// <summary>전체 소리 (0~1). 모든 소리에 곱해진다 (AudioListener.volume).</summary>
        public static float MasterVolume
        {
            get => PlayerPrefs.GetFloat(MasterVolumeKey, 1f);
            set
            {
                float volume = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(MasterVolumeKey, volume);
                AudioListener.volume = volume;
            }
        }

        /// <summary>전체 화면이면 true, 창 모드면 false.</summary>
        public static bool Fullscreen
        {
            get => PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreen ? 1 : 0) == 1;
            set
            {
                PlayerPrefs.SetInt(FullscreenKey, value ? 1 : 0);
                Screen.fullScreen = value;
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
            AudioListener.volume = MasterVolume;
            if (PlayerPrefs.HasKey(FullscreenKey))
            {
                Screen.fullScreen = Fullscreen;
            }
        }
    }
}
