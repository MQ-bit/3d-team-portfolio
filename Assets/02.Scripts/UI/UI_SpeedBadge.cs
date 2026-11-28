using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 배속 중 표시 (11/28 송재현). 오프닝(직업 선택 이야기)·오프닝 컷신·엔딩·후일담에서 마우스를 눌러 2배속으로 흐르는 동안
/// 화면 가운데에 "▶▶" 글자를 띄운다 (배경 없이 글자 + 외곽선). 배속 중인 연출이 매 프레임 Report(true)를 부르고, 한 프레임이라도 끊기면 사라진다
/// (여러 연출이 같은 프레임에 불러도 하나라도 배속 중이면 뜬다).
/// 11/28: 배속 중에는 소리도 2배 빠르게 낸다 (씬의 AudioSource 재생 속도를 2배로, 배속이 끝나면 되돌린다).
/// 재생 속도를 올리면 높이도 한 옥타브 오르므로, 그동안 소리를 SoundSettings.FastForwardGroup(Pitch Shifter 0.5) 믹서로 보내 높이를 원래대로 맞춘다. 처음 부를 때 그 씬에 맨 위 캔버스를 하나 만든다. 값은 모두 연출 값이다.
/// </summary>
public sealed class UI_SpeedBadge : MonoBehaviour
{
    private const string Label = "▶▶";
    private const int SortingOrder = 1000;
    private const float FadeSpeed = 8f;
    private static readonly Vector2 Size = new(360f, 150f);
    private static readonly Color OutlineColor = new(0f, 0f, 0f, 0.85f);

    private static UI_SpeedBadge _instance;
    private static int _fastFrame = -10;
    private const float AudioSpeed = 2f;
    private CanvasGroup _group;
    // 배속 중 빠르게 낸 소리: 원래 높이와 이쪽이 넣은 높이 (풀에서 새 소리를 내면 높이가 바뀌어 다시 원래 높이로 잡는다)
    private readonly Dictionary<AudioSource, (float basePitch, float setPitch)> _sped = new Dictionary<AudioSource, (float, float)>();
    private readonly Dictionary<AudioSource, UnityEngine.Audio.AudioMixerGroup> _routed = new Dictionary<AudioSource, UnityEngine.Audio.AudioMixerGroup>();
    private AudioSource[] _sources = System.Array.Empty<AudioSource>();
    private bool _audioFast;

    /// <summary>지금 배속 중인지 알린다. 배속 중인 동안 매 프레임 부른다.</summary>
    public static void Report(bool fast)
    {
        if (!fast)
        {
            return;
        }

        _fastFrame = Time.frameCount;
        if (_instance == null)
        {
            Create();
        }
    }

    private static void Create()
    {
        var go = new GameObject("SpeedBadge", typeof(RectTransform));
        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;
        CanvasScaler scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        Text text = UIKit.CreateText("Badge", go.transform, Label, (UIKit.Theme.BodySize + 4) * 2, UIKit.Theme.Text, FontStyle.Bold);
        text.raycastTarget = false;
        text.alignment = TextAnchor.MiddleCenter;
        RectTransform badge = text.rectTransform;
        badge.anchorMin = badge.anchorMax = badge.pivot = new Vector2(0.5f, 0.5f);
        badge.anchoredPosition = Vector2.zero;
        badge.sizeDelta = Size;
        Outline outline = text.gameObject.AddComponent<Outline>();   // 밝은 장면에서도 읽히게
        outline.effectColor = OutlineColor;
        outline.effectDistance = new Vector2(3f, -3f);

        _instance = go.AddComponent<UI_SpeedBadge>();
        _instance._group = badge.gameObject.AddComponent<CanvasGroup>();
        _instance._group.alpha = 0f;
        _instance._group.blocksRaycasts = false;
    }

    private void Update()
    {
        // 지난 프레임까지 누가 알렸으면 켠다 (부르는 쪽과 이 Update의 순서와 상관없이)
        bool fast = Time.frameCount - _fastFrame <= 1;
        float target = fast ? 1f : 0f;
        _group.alpha = Mathf.MoveTowards(_group.alpha, target, Time.unscaledDeltaTime * FadeSpeed);
        UpdateAudio(fast);
    }

    private void UpdateAudio(bool fast)
    {
        if (fast && !_audioFast)
        {
            // 배속을 시작할 때 한 번만 찾는다 (사운드 매니저는 소리 묶음을 미리 만들어 둔다)
            _sources = FindObjectsByType<AudioSource>(FindObjectsSortMode.None);
        }

        _audioFast = fast;
        if (fast)
        {
            UnityEngine.Audio.AudioMixerGroup keepPitch = SoundManager.Settings != null ? SoundManager.Settings.FastForwardGroup : null;
            foreach (AudioSource source in _sources)
            {
                if (source == null)
                {
                    continue;
                }

                // 높이 되돌리는 믹서로 보낸다 (원래 보내던 곳은 기억해 두었다가 돌려준다)
                if (keepPitch != null && source.outputAudioMixerGroup != keepPitch)
                {
                    _routed[source] = source.outputAudioMixerGroup;
                    source.outputAudioMixerGroup = keepPitch;
                }

                if (!_sped.TryGetValue(source, out (float basePitch, float setPitch) entry) || !Mathf.Approximately(source.pitch, entry.setPitch))
                {
                    entry = (source.pitch, source.pitch * AudioSpeed);   // 처음이거나 새 소리를 냈다
                    source.pitch = entry.setPitch;
                    _sped[source] = entry;
                }
            }

            return;
        }

        RestoreAudio();
    }

    private void RestoreAudio()
    {
        foreach (KeyValuePair<AudioSource, UnityEngine.Audio.AudioMixerGroup> pair in _routed)
        {
            if (pair.Key != null)
            {
                pair.Key.outputAudioMixerGroup = pair.Value;
            }
        }

        _routed.Clear();
        if (_sped.Count == 0)
        {
            return;
        }

        foreach (KeyValuePair<AudioSource, (float basePitch, float setPitch)> pair in _sped)
        {
            if (pair.Key != null && Mathf.Approximately(pair.Key.pitch, pair.Value.setPitch))
            {
                pair.Key.pitch = pair.Value.basePitch;
            }
        }

        _sped.Clear();
    }

    private void OnDestroy()
    {
        RestoreAudio();   // 씬을 넘길 때 남아 있는 음악 소리 높이를 되돌린다
        if (_instance == this)
        {
            _instance = null;
        }
    }
}
