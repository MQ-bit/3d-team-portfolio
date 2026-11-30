using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 탈출 엔딩 뒤 후일담 자막 (11/27 송재현). 엔딩 컷신이 끝나면(CutscenePlayer.Finished) 검은 화면에
/// 「그 뒤 해골들은…」 줄을 하나씩 띄운다. 다 보여 준 뒤 잠시 두거나 키를 누르면 Finished를 올린다 (결과 화면이 이어 받는다).
/// - 11/28: 마우스 버튼(패드 A)을 누르고 있으면 줄이 2배속으로 뜨고, 다 보인 뒤에 키를 누르면 넘어간다.
///   Esc를 누르면 건너뛰기 확인 창(UI_SkipConfirm)을 띄우고 그동안 멈춘다. [확인]이면 바로 닫는다.
///   엔딩 중 누르던 입력이 바로 넘기지 않게 처음 잠깐은 입력을 받지 않는다.
/// - 처치 줄({0} = 이번 판 처치 수)은 기록이 있을 때만 넣는다.
/// 수치는 모두 연출 값이다.
/// </summary>
public sealed class EndingEpilogue : MonoBehaviour
{
    private const int SortingOrder = 900;          // 컷신 화면·말풍선 위, 씬 전환 페이드(1000) 아래
    private const float FadeInSeconds = 0.4f;
    private const float LineFadeSeconds = 0.8f;
    private const float FirstLineDelay = 0.7f;
    private const float LineInterval = 2.3f;
    private const float HoldSeconds = 3f;
    private const float InputGraceSeconds = 0.6f;
    private const float FadeOutSeconds = 0.5f;
    private const float LineSpacing = 70f;

    [SerializeField] private CutscenePlayer _player;
    [Tooltip("후일담 줄 (위에서부터 차례로)")]
    [SerializeField, TextArea] private string[] _lines;
    [Tooltip("{0} 자리에 이번 판 처치 수를 넣는 줄. 처치 기록이 없으면 넣지 않는다")]
    [SerializeField, TextArea] private string _killsLine;
    [Tooltip("처치 줄을 몇 번째 자리에 넣을지 (0부터)")]
    [SerializeField] private int _killsLineIndex = 1;

    private readonly List<Text> _texts = new();
    private CanvasGroup _group;
    private Text _hint;
    private float _startedAt = -1f;
    private float _age;
    private float _closingAt = -1f;
    private bool _finished;

    /// <summary>후일담을 다 보고 넘어갈 때 한 번.</summary>
    public event Action Finished;

    private void OnEnable()
    {
        if (_player != null)
        {
            _player.Finished += Begin;
        }
    }

    private void OnDisable()
    {
        if (_player != null)
        {
            _player.Finished -= Begin;
        }
    }

    private void Begin()
    {
        List<string> lines = BuildLines();
        if (lines.Count == 0)
        {
            Close();
            return;
        }

        Canvas canvas = UIKit.CreateCanvas("EpilogueCanvas", transform, SortingOrder, out _group);
        _group.blocksRaycasts = true;
        _group.alpha = 0f;
        Image back = UIKit.CreateImage("Back", canvas.transform, null, Color.black);
        UIKit.Stretch(back.rectTransform);

        UIThemeData theme = UIKit.Theme;
        float top = (lines.Count - 1) * LineSpacing * 0.5f;
        for (int i = 0; i < lines.Count; i++)
        {
            Text text = UIKit.CreateText("Line" + i, canvas.transform, lines[i], theme.BodySize, theme.Text);
            UIKit.Place(text.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, top - i * LineSpacing + 30f), new Vector2(1600f, LineSpacing));
            text.color = WithAlpha(theme.Text, 0f);
            _texts.Add(text);
        }

        _hint = UIKit.CreateText("Hint", canvas.transform, "아무 키나 눌러 계속", theme.SmallSize, theme.SubText);
        UIKit.Place(_hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(800f, 40f));
        _hint.color = WithAlpha(theme.SubText, 0f);
        _startedAt = Time.unscaledTime;
        _age = 0f;
    }

    private List<string> BuildLines()
    {
        var lines = new List<string>();
        foreach (string line in _lines ?? Array.Empty<string>())
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                lines.Add(line);
            }
        }

        int kills = RunResult.Summary.Kills;
        if (!string.IsNullOrWhiteSpace(_killsLine) && kills > 0)
        {
            lines.Insert(Mathf.Clamp(_killsLineIndex, 0, lines.Count), string.Format(_killsLine, kills));
        }

        return lines;
    }

    private void Update()
    {
        if (_startedAt < 0f || _finished)
        {
            return;
        }

        // Esc → 확인 창. [확인]이면 바로 닫기 시작한다. 창이 떠 있는 동안은 멈춘다
        if (_closingAt < 0f && UI_SkipConfirm.Poll())
        {
            _closingAt = Time.unscaledTime;
        }

        bool blocked = UI_SkipConfirm.IsOpen || UI_SkipConfirm.JustClosed;
        if (UI_SkipConfirm.IsOpen)
        {
            return;
        }

        // 누르고 있으면 2배속 (엔딩 컷신과 같은 입력)
        bool fast = CutscenePlayer.AnyHeld() && !blocked;
        _age += Time.unscaledDeltaTime * (fast ? 2f : 1f);
        float age = _age;
        float lastLineAt = FirstLineDelay + (_texts.Count - 1) * LineInterval;
        bool allShown = age >= lastLineAt + LineFadeSeconds;
        UI_SpeedBadge.Report(fast && !allShown && _closingAt < 0f);   // 줄이 뜨는 동안만 배속 중 표시 (11/28 송재현)

        if (_closingAt >= 0f)
        {
            float k = (Time.unscaledTime - _closingAt) / FadeOutSeconds;
            _group.alpha = 1f - Mathf.Clamp01(k);
            if (k >= 1f)
            {
                Close();
            }

            return;
        }

        _group.alpha = Mathf.Clamp01(age / FadeInSeconds);
        UIThemeData theme = UIKit.Theme;
        for (int i = 0; i < _texts.Count; i++)
        {
            float lineAge = age - (FirstLineDelay + i * LineInterval);
            float alpha = Mathf.Clamp01(lineAge / LineFadeSeconds);
            _texts[i].color = WithAlpha(theme.Text, Mathf.Max(_texts[i].color.a, alpha));
        }

        if (allShown)
        {
            _hint.color = WithAlpha(theme.SubText, Mathf.MoveTowards(_hint.color.a, 0.8f, Time.unscaledDeltaTime * 2f));
        }

        // 다 보인 뒤에만 넘긴다: 키를 누르거나, 잠시 두면 저절로
        // Esc는 확인 창을 여는 키라 넘기기로 치지 않는다
        Keyboard keyboard = Keyboard.current;
        bool escape = keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
        bool pressed = Time.unscaledTime - _startedAt >= InputGraceSeconds && !blocked && !escape && CutscenePlayer.AnyPressed();
        if (allShown && (pressed || age >= lastLineAt + LineFadeSeconds + HoldSeconds))
        {
            _closingAt = Time.unscaledTime;
        }
    }

    private void Close()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        if (_group != null)
        {
            _group.gameObject.SetActive(false);
        }

        Finished?.Invoke();
    }

    private static Color WithAlpha(Color color, float alpha)
    {
        color.a = alpha;
        return color;
    }
}
