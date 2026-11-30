using System;
using UnityEngine;
using UnityEngine.Audio;

namespace BoneBreaker
{
    /// <summary>
    /// 사운드 매니저 전체 설정 (「사운드 매니저 설계」의 전체 설정값). 숫자는 전부 가안이다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Sound/Sound Settings", fileName = "SoundSettings")]
    public sealed class SoundSettings : ScriptableObject
    {
        [Serializable]
        public sealed class DuckSettings
        {
            public DuckPreset Preset;

            [Tooltip("줄이는 분류")]
            public SoundCategory[] Targets = new SoundCategory[0];

            [Tooltip("줄이는 양 (dB, 음수)")]
            public float Decibels = -6f;

            [Tooltip("BGM만 다른 양으로 줄일 때 (0이면 위 값)")]
            public float BgmDecibels;

            public float AttackSeconds = 0.05f;

            [Tooltip("음수면 풀어 줄 때까지 유지 (사망)")]
            public float HoldSeconds = 0.5f;

            public float ReleaseSeconds = 0.3f;
        }

        [Header("재생 자리")]
        [Tooltip("동시에 나는 소리 최대 개수 (끄는 중인 소리는 빼고 센다)")]
        [SerializeField, Min(4)] private int _maxVoices = 24;

        [Tooltip("밀려나거나 반복을 끌 때 줄여서 끄는 시간 (초)")]
        [SerializeField, Min(0f)] private float _stopFadeSeconds = 0.05f;

        [Header("분류 볼륨 (SoundCategory 순서: 경고, 캐릭터, 동료, 적, 기믹, UI, BGM)")]
        [SerializeField] private float[] _categoryVolumes = { 1f, 1f, 0.5f, 0.7f, 0.8f, 0.8f, 0.4f };

        [Header("3D")]
        [Tooltip("이 거리까지는 최대 크기, 그 뒤 들리는 거리까지 직선으로 줄어든다 (m)")]
        [SerializeField, Min(0f)] private float _fullVolumeDistance = 3f;

        [Tooltip("좌우 입체감. 위에서 내려다보는 카메라라 1보다 조금 낮게")]
        [SerializeField, Range(0f, 1f)] private float _spatialBlend = 0.8f;

        [Header("적 종류별 음높이 (Minion, Brute, Rogue, Bomber)")]
        [SerializeField] private float[] _enemyPitch = { 1f, 0.85f, 1.1f, 1.05f };

        [Header("연계 타격음 (연계 2명, 3명)")]
        [SerializeField] private float[] _comboVolumes = { 0.85f, 1f };
        [SerializeField] private float[] _comboPitches = { 1.08f, 1.16f };

        [Header("배경음악")]
        [SerializeField, Min(0f)] private float _combatCrossfadeSeconds = 1.5f;
        [SerializeField, Min(0f)] private float _holdoutCrossfadeSeconds = 1f;

        [Tooltip("전투 곡이 비어 있을 때 전투 중 탐색 곡을 키우는 양 (dB)")]
        [SerializeField] private float _combatBoostDecibels = 3f;

        [Tooltip("적이 파티를 노리지 않은 채 이 시간이 지나면 전투 끝 (초)")]
        [SerializeField, Min(0f)] private float _combatExitDelay = 3f;

        [Tooltip("게임이 멈춘 동안 BGM을 줄이는 양 (dB)")]
        [SerializeField] private float _pausedBgmDecibels = -6f;

        [Header("반복 소리 안전장치")]
        [Tooltip("스킬 시전 끝 알림이 안 올 때, 스킬 지속 시간 뒤 이만큼 더 기다렸다 끈다 (초)")]
        [SerializeField, Min(0f)] private float _loopGraceSeconds = 0.3f;

        [Tooltip("지속 시간을 알 수 없는 스킬의 반복 소리 최대 길이 (초)")]
        [SerializeField, Min(0.5f)] private float _loopFallbackSeconds = 3f;

        [Header("줄이기 효과")]
        [SerializeField] private DuckSettings[] _ducks = new DuckSettings[0];

        [Header("연출 배속")]
        [Tooltip("오프닝·엔딩 2배속 중 소리를 보낼 믹서 그룹 (05.Audio/FastForward). 소리를 2배 빠르게 내면서 Pitch Shifter(0.5)로 높이를 원래대로 되돌린다. 11/28 송재현")]
        [SerializeField] private AudioMixerGroup _fastForwardGroup;

        /// <summary>2배속 중 소리 높이를 되돌리는 믹서 그룹. 없으면 null (그때는 높이도 함께 오른다).</summary>
        public AudioMixerGroup FastForwardGroup => _fastForwardGroup;

        public int MaxVoices => _maxVoices;
        public float StopFadeSeconds => _stopFadeSeconds;
        public float FullVolumeDistance => _fullVolumeDistance;
        public float SpatialBlend => _spatialBlend;
        public float CombatCrossfadeSeconds => _combatCrossfadeSeconds;
        public float HoldoutCrossfadeSeconds => _holdoutCrossfadeSeconds;
        public float CombatBoostDecibels => _combatBoostDecibels;
        public float CombatExitDelay => _combatExitDelay;
        public float PausedBgmDecibels => _pausedBgmDecibels;
        public float LoopGraceSeconds => _loopGraceSeconds;
        public float LoopFallbackSeconds => _loopFallbackSeconds;

        /// <summary>분류 볼륨 × 플레이어 설정 (11/29 송재현: 배경음악은 GameSettings.MusicVolume, 나머지는 SfxVolume).</summary>
        public float GetCategoryVolume(SoundCategory category)
        {
            int index = (int)category;
            float volume = _categoryVolumes != null && index < _categoryVolumes.Length ? _categoryVolumes[index] : 1f;
            return volume * (category == SoundCategory.BGM ? GameSettings.MusicVolume : GameSettings.SfxVolume);
        }

        public float GetEnemyPitch(EnemyType type)
        {
            int index = (int)type;
            return _enemyPitch != null && index < _enemyPitch.Length ? _enemyPitch[index] : 1f;
        }

        /// <summary>step = 1(2명), 2(3명).</summary>
        public void GetCombo(int step, out float volume, out float pitch)
        {
            int index = step - 1;
            volume = _comboVolumes != null && index >= 0 && index < _comboVolumes.Length ? _comboVolumes[index] : 1f;
            pitch = _comboPitches != null && index >= 0 && index < _comboPitches.Length ? _comboPitches[index] : 1f;
        }

        public DuckSettings GetDuck(DuckPreset preset)
        {
            if (_ducks == null)
            {
                return null;
            }

            foreach (DuckSettings duck in _ducks)
            {
                if (duck != null && duck.Preset == preset)
                {
                    return duck;
                }
            }

            return null;
        }

#if UNITY_EDITOR
        public void EditorSetDucks(DuckSettings[] ducks)
        {
            _ducks = ducks;
        }
#endif
    }
}
