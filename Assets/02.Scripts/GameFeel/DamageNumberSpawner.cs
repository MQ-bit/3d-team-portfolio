using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 데미지 숫자. HitFeedbackHub.Hit을 받아 맞은 적 머리 위에 숫자를 띄우고, DamageNumberSeconds(GameFeelData) 동안 위로 뜨며 사라지게 한다.
/// 자기 화면 캔버스(Screen Space Overlay)와 Text 풀을 직접 만들어 쓰므로 씬·HUD에 따로 놓을 것이 없다 (HUD와 같은 legacy Text + Outline).
/// 스타일: 평타 흰색, 강공격·스킬 크게 노랑, 지속 틱 작게, 처치한 타격은 가장 크게. 0 피해는 띄우지 않는다.
/// 연계 타격(2명 이상이 함께 때린 타격, DamageResult.ComboCount ≥ 2)은 진한 외곽선을 두르고,
/// 같은 적에게 연계가 이어질 때마다 한 단계씩 글자가 커지고 색이 진해진다. 최대 단계 다음에는 다시 작은 단계부터 커진다.
/// </summary>
public class DamageNumberSpawner : MonoBehaviour
{
    private const float DefaultSeconds = 0.8f;
    // 기준 해상도 높이. 화면이 이보다 크거나 작으면 글자 크기를 비례해서 맞춘다
    private const float ReferenceHeight = 1080f;
    private const float PopSeconds = 0.12f;
    private const float PopScale = 1.5f;
    private const float FadeStart = 0.6f;
    private const float ComboPopScale = 1.9f;
    // 연계 단계 기록이 이만큼 쌓이면 끊긴 기록을 정리한다
    private const int ComboChainCleanupCount = 64;
    private static readonly Color DefaultOutlineColor = new(0f, 0f, 0f, 0.85f);
    private static readonly Vector2 DefaultOutlineDistance = new(2f, -2f);

    [Serializable]
    private struct Style
    {
        public Color Color;
        public int FontSize;
    }

    [Tooltip("DamageNumberSeconds를 읽는다. 비어 있으면 0.8초")]
    [SerializeField] private GameConfig _config;
    [SerializeField, Min(1)] private int _poolSize = 40;
    [Tooltip("숫자가 떠오르는 높이(m)")]
    [SerializeField] private float _riseHeight = 1.2f;
    [Tooltip("같은 적에게 연달아 나올 때 겹치지 않게 옆으로 흩뜨리는 폭(m)")]
    [SerializeField] private float _jitter = 0.35f;
    [SerializeField] private Style _basic = new() { Color = Color.white, FontSize = 34 };
    [SerializeField] private Style _strong = new() { Color = new Color(1f, 0.83f, 0.3f), FontSize = 44 };
    [SerializeField] private Style _tick = new() { Color = new Color(1f, 1f, 1f, 0.85f), FontSize = 26 };
    [SerializeField] private Style _kill = new() { Color = new Color(1f, 0.42f, 0.24f), FontSize = 52 };

    [Header("연계 강조")]
    [Tooltip("연계 첫 단계: 가장 작고 밝은 글자")]
    [SerializeField] private Style _comboFirst = new() { Color = new Color(1f, 0.86f, 0.35f), FontSize = 40 };
    [Tooltip("연계 마지막 단계: 가장 크고 진한 글자. 다음 연계는 다시 첫 단계부터")]
    [SerializeField] private Style _comboLast = new() { Color = new Color(0.9f, 0.08f, 0.04f), FontSize = 74 };
    [Tooltip("첫 단계부터 마지막 단계까지의 단계 수")]
    [SerializeField, Min(2)] private int _comboSteps = 5;
    [Tooltip("같은 적에게 이 시간(초) 안에 연계가 다시 들어오면 다음 단계로 간다. 넘으면 첫 단계부터")]
    [SerializeField] private float _comboChainSeconds = 1.5f;
    [Tooltip("연계 숫자 외곽선 색. 단계가 오를수록 외곽선이 두꺼워진다")]
    [SerializeField] private Color _comboOutlineColor = new(0.3f, 0f, 0f, 1f);
    [SerializeField] private float _comboOutlineMin = 2.5f;
    [SerializeField] private float _comboOutlineMax = 4.5f;
    [Tooltip("연계로 처치했을 때 더하는 글자 크기")]
    [SerializeField] private int _comboKillBonusSize = 8;

    private struct ComboChain
    {
        public int Step;
        public float LastTime;
    }

    private sealed class Entry
    {
        public Text Text;
        public Outline Outline;
        public RectTransform Rect;
        public float PopScale;
        public Vector3 Anchor;
        public Color Color;
        public float Elapsed;
    }

    private readonly Queue<Entry> _free = new();
    private readonly List<Entry> _active = new();
    // 적마다 이어지고 있는 연계 단계
    private readonly Dictionary<Component, ComboChain> _comboChains = new();
    private readonly List<Component> _staleChains = new();
    private Camera _camera;
    private float _seconds;

    private void Awake()
    {
        _seconds = _config != null && _config.GameFeel != null ? _config.GameFeel.DamageNumberSeconds : DefaultSeconds;
        BuildPool();
    }

    private void OnEnable()
    {
        HitFeedbackHub.Hit += OnHit;
    }

    private void OnDisable()
    {
        HitFeedbackHub.Hit -= OnHit;
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            Release(i);
        }
    }

    private void LateUpdate()
    {
        if (_camera == null)
        {
            _camera = Camera.main;
        }

        float scale = Screen.height / ReferenceHeight;
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            Entry entry = _active[i];
            entry.Elapsed += Time.deltaTime;
            float t = entry.Elapsed / _seconds;
            if (t >= 1f || _camera == null)
            {
                Release(i);
                continue;
            }

            // 빠르게 솟았다가 느려지며 위로 뜬다
            float rise = 1f - (1f - t) * (1f - t);
            Vector3 screen = _camera.WorldToScreenPoint(entry.Anchor + Vector3.up * (_riseHeight * rise));
            entry.Text.enabled = screen.z > 0f;
            entry.Rect.position = screen;

            float pop = Mathf.Lerp(entry.PopScale, 1f, Mathf.Clamp01(entry.Elapsed / PopSeconds));
            entry.Rect.localScale = Vector3.one * (pop * scale);

            Color color = entry.Color;
            color.a *= 1f - Mathf.Clamp01((t - FadeStart) / (1f - FadeStart));
            entry.Text.color = color;
        }
    }

    private void OnHit(HitReport report)
    {
        float amount = report.Result.FinalAmount;
        if (amount <= 0f || report.Target is not Component target)
        {
            return;
        }

        Style style = report.Result.IsKilled ? _kill
            : report.Info.Kind == DamageKind.SkillTick ? _tick
            : report.Info.Kind == DamageKind.Basic ? _basic
            : _strong;

        Entry entry = _free.Count > 0 ? _free.Dequeue() : TakeOldest();
        entry.Text.text = Mathf.Max(1, Mathf.RoundToInt(amount)).ToString();
        if (report.Result.ComboCount >= 2)
        {
            ApplyComboStyle(entry, NextComboStep(target), report.Result.IsKilled);
        }
        else
        {
            entry.Text.fontSize = style.FontSize;
            entry.Color = style.Color;
            entry.PopScale = PopScale;
            entry.Outline.effectColor = DefaultOutlineColor;
            entry.Outline.effectDistance = DefaultOutlineDistance;
        }

        entry.Text.color = entry.Color;
        entry.Anchor = GetHeadPoint(target) + new Vector3(UnityEngine.Random.Range(-_jitter, _jitter), 0f,
                                                          UnityEngine.Random.Range(-_jitter, _jitter));
        entry.Elapsed = 0f;
        entry.Text.gameObject.SetActive(true);
        entry.Rect.SetAsLastSibling();
        _active.Add(entry);
    }

    // 단계(0 = 첫 단계)가 오를수록 크고 진한 글자, 두꺼운 외곽선
    private void ApplyComboStyle(Entry entry, int step, bool killed)
    {
        float t = (float)step / (_comboSteps - 1);
        int size = Mathf.RoundToInt(Mathf.Lerp(_comboFirst.FontSize, _comboLast.FontSize, t));
        entry.Text.fontSize = killed ? size + _comboKillBonusSize : size;
        entry.Color = Color.Lerp(_comboFirst.Color, _comboLast.Color, t);
        entry.PopScale = ComboPopScale;
        entry.Outline.effectColor = _comboOutlineColor;
        float outline = Mathf.Lerp(_comboOutlineMin, _comboOutlineMax, t);
        entry.Outline.effectDistance = new Vector2(outline, -outline);
    }

    // 이 적의 다음 연계 단계. 끊겼으면(시간 초과) 첫 단계, 마지막 단계 다음은 다시 첫 단계
    private int NextComboStep(Component target)
    {
        float now = Time.time;
        int step = 0;
        if (_comboChains.TryGetValue(target, out ComboChain chain) && now - chain.LastTime <= _comboChainSeconds)
        {
            step = (chain.Step + 1) % _comboSteps;
        }

        if (_comboChains.Count >= ComboChainCleanupCount)
        {
            RemoveStaleChains(now);
        }

        _comboChains[target] = new ComboChain { Step = step, LastTime = now };
        return step;
    }

    private void RemoveStaleChains(float now)
    {
        _staleChains.Clear();
        foreach (KeyValuePair<Component, ComboChain> pair in _comboChains)
        {
            // 풀로 돌아가거나 파괴된 적, 끊긴 연계
            if (pair.Key == null || now - pair.Value.LastTime > _comboChainSeconds)
            {
                _staleChains.Add(pair.Key);
            }
        }

        foreach (Component key in _staleChains)
        {
            _comboChains.Remove(key);
        }
    }

    // 몸 콜라이더 꼭대기. 콜라이더가 없으면 발밑에서 2m 위
    private static Vector3 GetHeadPoint(Component target)
    {
        Collider body = target.GetComponentInChildren<Collider>();
        if (body == null)
        {
            return target.transform.position + Vector3.up * 2f;
        }

        Bounds bounds = body.bounds;
        return new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
    }

    // 풀이 모자라면 가장 오래된 숫자를 다시 쓴다
    private Entry TakeOldest()
    {
        Entry oldest = _active[0];
        _active.RemoveAt(0);
        return oldest;
    }

    private void Release(int index)
    {
        Entry entry = _active[index];
        _active.RemoveAt(index);
        entry.Text.gameObject.SetActive(false);
        _free.Enqueue(entry);
    }

    private void BuildPool()
    {
        var canvasObject = new GameObject("DamageNumberCanvas", typeof(RectTransform), typeof(Canvas));
        canvasObject.transform.SetParent(transform, false);
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // HUD 아래에 그려 숫자가 HUD를 가리지 않게 한다
        canvas.sortingOrder = -1;

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        for (int i = 0; i < _poolSize; i++)
        {
            var textObject = new GameObject("DamageNumber", typeof(RectTransform), typeof(Text), typeof(Outline));
            textObject.transform.SetParent(canvasObject.transform, false);
            Text text = textObject.GetComponent<Text>();
            text.font = font;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            Outline outline = textObject.GetComponent<Outline>();
            outline.effectColor = DefaultOutlineColor;
            outline.effectDistance = DefaultOutlineDistance;

            var rect = (RectTransform)textObject.transform;
            rect.sizeDelta = new Vector2(240f, 90f);
            textObject.SetActive(false);
            _free.Enqueue(new Entry { Text = text, Outline = outline, Rect = rect, PopScale = PopScale });
        }
    }
}
