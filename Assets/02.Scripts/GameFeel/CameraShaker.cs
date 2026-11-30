using System;
using BoneBreaker;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 카메라 쉐이크. CameraShake.Play 요청을 받아 메인 카메라를 화면 평면(오른쪽·위)으로만 흔든다 (회전·줌 없음).
/// 길이는 CameraShakeSeconds(GameFeelData), 세기·주파수는 종류별 프리셋(연출 수치)이다.
/// 흔들림은 "한 방"(요청 방향으로 밀렸다 돌아옴)과 잔떨림(노이즈)의 합이고, 시간이 지나며 0으로 줄어든다.
/// 겹치면 더하지 않고 더 센 쪽 하나만 남긴다. 실제 시간으로 흐르고(슬로모션 중에도 같은 길이) 게임이 멈추면 흔들지 않는다.
/// 카메라 위치는 그리는 동안에만 옮겼다가 되돌린다: 카메라 추적 스크립트(CameraMove, QuarterViewCamera)와
/// 조준 레이가 흔들린 위치를 읽지 않는다.
/// </summary>
public class CameraShaker : MonoBehaviour
{
    private const float DefaultSeconds = 0.2f;
    // 두 축의 노이즈가 같은 값을 읽지 않게 띄우는 간격
    private const float NoiseAxisOffset = 37.3f;

    [Serializable]
    private struct Preset
    {
        public ShakeKind Kind;
        [Tooltip("가장 크게 흔들릴 때의 이동 거리 (월드 m)")]
        public float Amplitude;
        [Tooltip("초당 떨림 횟수. 낮으면 묵직하고 높으면 날카롭다")]
        public float Frequency;
        [Tooltip("세기 중 요청 방향으로 밀리는 '한 방'의 비율 (0 = 떨림만, 1 = 한 방만)")]
        [Range(0f, 1f)] public float KickRatio;
        [Tooltip("같은 종류를 다시 재생하기까지의 최소 간격 (실제 시간 초)")]
        public float MinInterval;
    }

    [Tooltip("CameraShakeSeconds를 읽는다. 비어 있으면 0.2초")]
    [SerializeField] private GameConfig _config;
    [SerializeField] private Preset[] _presets;

    [Header("동료가 일으킨 흔들림")]
    [SerializeField] private float _companionScale = 0.5f;
    [Tooltip("조작 캐릭터에서 이 거리까지는 줄이지 않는다")]
    [SerializeField] private float _fullDistance = 6f;
    [Tooltip("조작 캐릭터에서 이 거리 이상이면 흔들지 않는다")]
    [SerializeField] private float _zeroDistance = 14f;

    private float[] _lastPlayTimes;
    private float _seconds;

    // 지금 재생 중인 흔들림 (하나만)
    private float _amplitude;
    private float _frequency;
    private float _kickRatio;
    private Vector2 _kickDirection;
    private float _startTime;
    private float _noiseSeed;

    private Camera _shiftedCamera;
    private Vector3 _restorePosition;

    private void Awake()
    {
        _seconds = _config != null && _config.GameFeel != null ? _config.GameFeel.CameraShakeSeconds : DefaultSeconds;
        _lastPlayTimes = new float[Enum.GetValues(typeof(ShakeKind)).Length];
        for (int i = 0; i < _lastPlayTimes.Length; i++)
        {
            _lastPlayTimes[i] = float.NegativeInfinity;
        }
    }

    private void OnEnable()
    {
        CameraShake.Register(this);
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
    }

    private void OnDisable()
    {
        CameraShake.Unregister(this);
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
        Restore();
        _amplitude = 0f;
    }

    public void Play(ShakeKind kind, GameObject source, Vector3 position, Vector3 direction)
    {
        if (!TryGetPreset(kind, out Preset preset) || _seconds <= 0f)
        {
            return;
        }

        float now = Time.unscaledTime;
        if (now - _lastPlayTimes[(int)kind] < preset.MinInterval)
        {
            return;
        }

        float amplitude = preset.Amplitude * SourceScale(source, position);
        // 지금 남아 있는 흔들림보다 약하면 무시한다 (더하지 않고 센 쪽만 남긴다)
        if (amplitude <= 0f || amplitude <= _amplitude * Envelope(now))
        {
            return;
        }

        _lastPlayTimes[(int)kind] = now;
        _amplitude = amplitude;
        _frequency = preset.Frequency;
        _startTime = now;
        _noiseSeed = UnityEngine.Random.value * 100f;
        _kickDirection = ToScreenPlane(direction);
        // 방향이 없으면 전부 잔떨림으로 쓴다
        _kickRatio = _kickDirection.sqrMagnitude > 0f ? preset.KickRatio : 0f;
    }

    private bool TryGetPreset(ShakeKind kind, out Preset preset)
    {
        if (_presets != null)
        {
            foreach (Preset candidate in _presets)
            {
                if (candidate.Kind == kind)
                {
                    preset = candidate;
                    return true;
                }
            }
        }

        preset = default;
        return false;
    }

    // 조작 중인 캐릭터가 일으킨 흔들림은 그대로, 동료가 일으킨 것은 약하게 + 조작 캐릭터에서 멀수록 더 약하게
    private float SourceScale(GameObject source, Vector3 position)
    {
        GameObject controlled = PartyControl.Controlled;
        if (source == null || controlled == null || source == controlled)
        {
            return 1f;
        }

        float distance = Vector3.Distance(controlled.transform.position, position);
        return _companionScale * Mathf.InverseLerp(_zeroDistance, _fullDistance, distance);
    }

    // 월드 방향을 메인 카메라의 화면 평면(오른쪽, 위) 방향으로 바꾼다
    private static Vector2 ToScreenPlane(Vector3 direction)
    {
        Camera main = Camera.main;
        if (main == null || direction.sqrMagnitude < 0.0001f)
        {
            return Vector2.zero;
        }

        Transform view = main.transform;
        var onScreen = new Vector2(Vector3.Dot(direction, view.right), Vector3.Dot(direction, view.up));
        return onScreen.sqrMagnitude > 0.0001f ? onScreen.normalized : Vector2.zero;
    }

    // 1에서 시작해 길이가 끝날 때 0이 되는 세기 비율
    private float Envelope(float now)
    {
        float remaining = 1f - Mathf.Clamp01((now - _startTime) / _seconds);
        return remaining * remaining;
    }

    private Vector2 CurrentOffset()
    {
        if (_amplitude <= 0f || TimeControl.IsPaused)
        {
            return Vector2.zero;
        }

        float now = Time.unscaledTime;
        float strength = _amplitude * Envelope(now);
        if (strength <= 0f)
        {
            _amplitude = 0f;
            return Vector2.zero;
        }

        float phase = (now - _startTime) * _frequency;
        // 한 방: 첫 프레임에 요청 방향으로 가장 멀리 밀리고, 왔다 갔다 하며 줄어든다
        Vector2 kick = _kickDirection * Mathf.Cos(phase * Mathf.PI * 2f);
        var noise = new Vector2(Mathf.PerlinNoise(_noiseSeed, phase) * 2f - 1f,
                                Mathf.PerlinNoise(_noiseSeed + NoiseAxisOffset, phase) * 2f - 1f);
        return strength * (kick * _kickRatio + noise * (1f - _kickRatio));
    }

    private void OnBeginCameraRendering(ScriptableRenderContext context, Camera rendering)
    {
        // 지난 렌더링에서 되돌리지 못한 위치가 있으면 먼저 되돌린다
        Restore();
        if (rendering != Camera.main)
        {
            return;
        }

        Vector2 offset = CurrentOffset();
        if (offset == Vector2.zero)
        {
            return;
        }

        Transform view = rendering.transform;
        _shiftedCamera = rendering;
        _restorePosition = view.position;
        view.position = _restorePosition + view.right * offset.x + view.up * offset.y;
    }

    private void OnEndCameraRendering(ScriptableRenderContext context, Camera rendering)
    {
        if (rendering == _shiftedCamera)
        {
            Restore();
        }
    }

    private void Restore()
    {
        if (_shiftedCamera != null)
        {
            _shiftedCamera.transform.position = _restorePosition;
        }

        _shiftedCamera = null;
    }
}
