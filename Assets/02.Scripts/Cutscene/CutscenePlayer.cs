using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Playables;
using UnityEngine.UI;

/// <summary>
/// 컷신 씬(오프닝·엔딩) 공용 진행기. Timeline을 재생하고, 끝나면 다음 씬을 불러온다.
/// - 건너뛸 수 없다 (11/28 송재현). 대신 마우스 버튼·스페이스바(패드 A)를 누르고 있으면 2배속으로 재생하고, 그동안 오른쪽 위에 배속 중 표시(UI_SpeedBadge)를 띄운다.
///   (11/29: 시작할 때 배속·건너뛰기 방법을 알려 주던 안내 글은 끈다. ShowIntroHint)
/// - 11/28 (송재현): Esc를 누르면 "정말 스킵하시겠습니까?" 확인 창(UI_SkipConfirm)을 띄우고 그동안 멈춘다. [확인]이면 검게 가린 뒤 건너뛴다.
/// - 카메라 진동: 연출 코드가 Shake를 부르면 Timeline이 움직이는 카메라 리그의 자식(카메라)만 흔든다.
/// 연출 코드(OpeningCutscene 등)가 재생 전에 할 일(캐릭터 배치·바인딩)이 있으면 autoPlay를 끄고 Play를 직접 부른다.
/// 끝나면 Finished를 한 번 올린다 (엔딩 뒤 결과 화면 등). 다음 씬을 비워 두면 Finished만 올린다.
/// 수치는 모두 연출 값이다.
/// </summary>
public sealed class CutscenePlayer : MonoBehaviour
{
    private const float FastSpeed = 2f;
    private const string IntroHintText = "클릭하고 있으면 2배속 · Esc 건너뛰기";
    private const float SkipFadeSeconds = 0.35f;
    private const float IntroHintSeconds = 3f;
    // 11/29 (송재현): 시작할 때 뜨던 "클릭하고 있으면 2배속 · Esc 건너뛰기" 안내는 끈다 (2배속·Esc 건너뛰기 동작은 그대로)
    private const bool ShowIntroHint = false;
    private const float ShakeFrequency = 22f;
    private const float ShakeDamping = 2.6f;

    [SerializeField] private PlayableDirector _director;
    [Tooltip("켜 두면 시작하자마자 재생한다. 끄면 다른 연출 코드가 Play를 부른다")]
    [SerializeField] private bool _autoPlay = true;
    [Tooltip("진동을 줄 카메라 (Timeline이 움직이는 카메라 리그의 자식)")]
    [SerializeField] private Transform _shakeTarget;
    [Tooltip("화면을 덮는 검은 판. 건너뛸 때 이것으로 가린다")]
    [SerializeField] private CanvasGroup _fade;
    [Tooltip("배속 방법 안내 (시작하고 잠깐 뜬다)")]
    [SerializeField] private CanvasGroup _skipHint;
    [Tooltip("끝나면 불러올 씬. 비우면 불러오지 않는다")]
    [SerializeField] private string _nextScene;

    private float _shake;
    private float _shakeTime;
    private float _speed = 1f;
    private float _introHintUntil = float.NegativeInfinity;
    private float _skipFade = -1f;
    private Text _hintText;
    private bool _finished;

    public PlayableDirector Director => _director;

    /// <summary>지금 흔들림 세기 (횃불 흔들림 등 다른 연출이 따라 쓴다).</summary>
    public float ShakeAmount => _shake;

    /// <summary>지금 재생 배속 (누르고 있으면 2, 아니면 1). 후일담 자막 등 따로 시간을 세는 연출이 따라 쓴다.</summary>
    public float Speed => _speed;

    /// <summary>재생이 끝났을 때 한 번 (다음 씬을 불러오기 직전).</summary>
    public event Action Finished;

    private void Awake()
    {
        if (_skipHint != null)
        {
            _skipHint.alpha = 0f;
        }

        if (_director != null)
        {
            _director.playOnAwake = false;
        }
    }

    private void Start()
    {
        // 다른 화면들의 Awake가 테마를 넘긴 뒤에 맞춘다
        StyleSkipHint();
        if (_autoPlay)
        {
            Play();
        }
    }

    // 배속 안내를 화면 공통 스타일(UITheme)의 글꼴·작은 글자·글자색에 맞춘다
    private void StyleSkipHint()
    {
        if (_skipHint == null || !_skipHint.TryGetComponent(out Text text))
        {
            return;
        }

        BoneBreaker.UIThemeData theme = BoneBreaker.UIKit.Theme;
        _hintText = text;
        text.font = BoneBreaker.UIKit.Font;
        text.fontSize = theme.SmallSize + 2;
        text.color = theme.Text;
        if (!text.TryGetComponent(out Outline outline))
        {
            outline = text.gameObject.AddComponent<Outline>();
        }

        outline.effectColor = theme.TitleOutline;
    }

    private void OnEnable()
    {
        if (_director != null)
        {
            _director.stopped += OnDirectorStopped;
        }
    }

    private void OnDisable()
    {
        if (_director != null)
        {
            _director.stopped -= OnDirectorStopped;
        }
    }

    public void Play()
    {
        if (_director != null)
        {
            _director.RebuildGraph();
            _director.Play();
            _introHintUntil = Time.unscaledTime + IntroHintSeconds;
        }
    }

    /// <summary>카메라를 amount(m)만큼 흔든다. 지금 흔들림보다 약하면 무시한다 (쌓이지 않는다).</summary>
    public void Shake(float amount)
    {
        _shake = Mathf.Max(_shake, amount);
    }

    private void Update()
    {
        UpdateSpeed();
    }

    private void LateUpdate()
    {
        if (_shakeTarget == null)
        {
            return;
        }

        float dt = Time.unscaledDeltaTime;
        _shake *= Mathf.Exp(-dt * ShakeDamping);
        _shakeTime += dt;
        float x = Mathf.PerlinNoise(_shakeTime * ShakeFrequency, 0.3f) * 2f - 1f;
        float y = Mathf.PerlinNoise(0.7f, _shakeTime * ShakeFrequency) * 2f - 1f;
        _shakeTarget.localPosition = new Vector3(x, y, 0f) * _shake;
        _shakeTarget.localRotation = Quaternion.Euler(0f, 0f, x * _shake * 6f);
    }

    // 누르고 있는 동안만 2배속. 재생 그래프의 속도를 바꾼다 (UnscaledGameTime으로 돌아도 배속이 먹는다)
    private void UpdateSpeed()
    {
        if (_finished)
        {
            return;
        }

        // 건너뛰기: 검게 가린 뒤 끝낸다
        if (_skipFade >= 0f)
        {
            _skipFade += Time.unscaledDeltaTime / SkipFadeSeconds;
            if (_fade != null)
            {
                _fade.alpha = Mathf.Max(_fade.alpha, Mathf.Clamp01(_skipFade));
            }

            if (_skipFade >= 1f)
            {
                Finish();
            }

            return;
        }

        if (UI_SkipConfirm.Poll())
        {
            _skipFade = 0f;
            if (_director != null)
            {
                _director.Pause();
            }

            return;
        }

        UI_SpeedBadge.Report(_speed > 1f);
        // 확인 창이 떠 있는 동안은 멈춘다
        float speed = UI_SkipConfirm.IsOpen ? 0f : AnyHeld() && !UI_SkipConfirm.JustClosed ? FastSpeed : 1f;
        if (!Mathf.Approximately(speed, _speed) && _director != null && _director.playableGraph.IsValid()
            && _director.playableGraph.GetRootPlayableCount() > 0)
        {
            _director.playableGraph.GetRootPlayable(0).SetSpeed(speed);
            _speed = speed;
        }

        if (_skipHint != null && ShowIntroHint)
        {
            // 시작하고 잠깐 배속 방법을 알려 준다 (배속 중 표시는 UI_SpeedBadge가 띄운다)
            bool intro = Time.unscaledTime < _introHintUntil && _speed <= 1f;
            if (_hintText != null)
            {
                _hintText.text = IntroHintText;
            }

            float target = intro ? 1f : 0f;
            _skipHint.alpha = Mathf.MoveTowards(_skipHint.alpha, target, Time.unscaledDeltaTime * 6f);
        }
    }

    /// <summary>마우스 버튼·스페이스바·패드 확인 버튼을 누르고 있는지 (배속 입력). 11/30 (송재현): 스페이스바 추가</summary>
    public static bool AnyHeld()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.spaceKey.isPressed)
        {
            return true;
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && (mouse.leftButton.isPressed || mouse.rightButton.isPressed))
        {
            return true;
        }

        Gamepad gamepad = Gamepad.current;
        return gamepad != null && gamepad.buttonSouth.isPressed;
    }

    /// <summary>이번 프레임에 아무 키·마우스 버튼·패드 확인 버튼을 눌렀는지 (후일담 넘기기 입력).</summary>
    public static bool AnyPressed()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.anyKey.wasPressedThisFrame)
        {
            return true;
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame))
        {
            return true;
        }

        Gamepad gamepad = Gamepad.current;
        return gamepad != null && (gamepad.buttonSouth.wasPressedThisFrame || gamepad.startButton.wasPressedThisFrame);
    }

    private void OnDirectorStopped(PlayableDirector director)
    {
        Finish();
    }

    private void Finish()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        Finished?.Invoke();
        if (!string.IsNullOrEmpty(_nextScene))
        {
            BoneBreaker.SceneFader.Load(_nextScene);
        }
    }
}
