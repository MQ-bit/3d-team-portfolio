using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 화면 펀치: 강타·처치·저스트 회피 순간에 색수차·붉은 비네트·약한 렌즈 왜곡을 잠깐 세게 걸었다가 빠르게 뺀다 (features/GameFeelTest).
/// 실행 중에 전역 Volume 하나와 프로필을 만들어 쓰므로 씬·프로필 에셋을 건드리지 않는다. 세기는 Volume weight로 조절한다.
/// 실제 시간으로 줄어든다 (슬로모션·히트스톱 중에도 같은 길이). 카메라의 Post Processing이 꺼져 있으면 보이지 않는다.
/// </summary>
[DisallowMultipleComponent]
public class ScreenPunch : MonoBehaviour
{
    // 연출 파라미터: weight 1일 때의 값
    [SerializeField, Range(0f, 1f)] private float _chromaticAberration = 1f;
    [SerializeField, Range(0f, 1f)] private float _vignette = 0.42f;
    [SerializeField] private Color _vignetteColor = new Color(0.35f, 0.02f, 0.02f);
    [SerializeField, Range(-1f, 0f)] private float _lensDistortion = -0.18f;
    [Tooltip("다른 전역 Volume보다 위에 오도록")]
    [SerializeField] private float _priority = 100f;

    private Volume _volume;
    private VolumeProfile _profile;
    private float _strength;
    private float _remaining;   // 1에서 0으로 줄어드는 남은 비율
    private float _fadeSeconds = 0.25f;

    private void Awake()
    {
        var child = new GameObject("ScreenPunchVolume");
        child.transform.SetParent(transform, false);
        _volume = child.AddComponent<Volume>();
        _volume.isGlobal = true;
        _volume.priority = _priority;
        _volume.weight = 0f;

        _profile = ScriptableObject.CreateInstance<VolumeProfile>();
        _profile.name = "ScreenPunch (runtime)";
        _profile.Add<ChromaticAberration>(true).intensity.Override(_chromaticAberration);
        Vignette vignette = _profile.Add<Vignette>(true);
        vignette.intensity.Override(_vignette);
        vignette.color.Override(_vignetteColor);
        vignette.smoothness.Override(0.5f);
        _profile.Add<LensDistortion>(true).intensity.Override(_lensDistortion);
        _volume.sharedProfile = _profile;
    }

    private void OnDisable()
    {
        _strength = 0f;
        _remaining = 0f;
        if (_volume != null)
            _volume.weight = 0f;
    }

    private void OnDestroy()
    {
        if (_profile != null)
            Destroy(_profile);
    }

    /// <summary>strength(0~1)로 펀치를 건다. 지금 남아 있는 것보다 약하면 무시한다.</summary>
    public void Play(float strength, float fadeSeconds)
    {
        strength = Mathf.Clamp01(strength);
        if (strength <= _volume.weight)
            return;

        _strength = strength;
        _remaining = 1f;
        _fadeSeconds = Mathf.Max(0.01f, fadeSeconds);
        _volume.weight = strength;
    }

    private void Update()
    {
        if (_remaining <= 0f)
            return;

        _remaining = Mathf.Max(0f, _remaining - Time.unscaledDeltaTime / _fadeSeconds);
        // 처음에 세게, 끝으로 갈수록 빠르게 빠진다
        _volume.weight = _strength * _remaining * _remaining;
    }
}
