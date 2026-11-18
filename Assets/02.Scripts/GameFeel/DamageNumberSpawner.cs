using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 데미지 숫자. HitFeedbackHub.Hit을 받아 맞은 적 머리 위에 숫자를 띄우고, DamageNumberSeconds(GameFeelData) 동안 위로 뜨며 사라지게 한다.
/// 자기 화면 캔버스(Screen Space Overlay)와 Text 풀을 직접 만들어 쓰므로 씬·HUD에 따로 놓을 것이 없다 (HUD와 같은 legacy Text + Outline).
/// 스타일: 평타 흰색, 강공격·스킬 크게 노랑, 지속 틱 작게, 처치한 타격은 가장 크게. 0 피해는 띄우지 않는다.
/// 플레이어·동료의 타격은 연계 강조 3단계로 띄운다. 적마다 최근 _comboMemorySeconds 동안 때린 파티원을 기억하고,
/// 맞을 때마다 지금 때린 사람을 뺀 나머지 기억된 인원으로 단계를 정한다 (0명 1단계, 1명 2단계, 2명 3단계).
/// 1단계는 흰 글자(혼자 때림), 2단계 노랑, 3단계 빨강이고, 단계가 높을수록 글자가 커지고 외곽선이 두꺼워진다. 적이 때린 타격은 기존 스타일 그대로다.
/// 적이 아주 많이 나오므로 타격마다 할당하지 않는다: 기억은 적마다 값 형식 한 칸(파티 최대 3명)이고,
/// 끊긴 기록은 기억 시간마다 한 번만 정리하며, 머리 위치 콜라이더와 숫자 문자열도 캐시한다.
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
    // 파티 최대 인원 = 강조 단계 수
    private const int ComboSteps = 3;
    // 숫자 문자열을 캐시하는 범위 (이 이상은 매번 만든다)
    private const int CachedNumberCount = 10000;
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
    [Tooltip("1단계 (지금 때린 사람 혼자): 흰 글자, 기본 외곽선")]
    [SerializeField] private Style _comboFirst = new() { Color = Color.white, FontSize = 40 };
    [Tooltip("2단계 (다른 파티원 1명이 최근에 함께 때림) 글자 색. 크기는 1·3단계 사이")]
    [SerializeField] private Color _comboMiddleColor = new(1f, 0.86f, 0.35f);
    [Tooltip("3단계 (다른 파티원 2명이 최근에 함께 때림): 가장 크고 진한 글자")]
    [SerializeField] private Style _comboLast = new() { Color = new Color(0.9f, 0.08f, 0.04f), FontSize = 74 };
    [Tooltip("적마다 때린 파티원을 기억하는 시간 (초). 이 안에 다른 파티원이 때렸으면 단계가 오른다")]
    [SerializeField, Min(0.1f)] private float _comboMemorySeconds = 1.5f;
    [Tooltip("연계 숫자 외곽선 색. 단계가 오를수록 외곽선이 두꺼워진다")]
    [SerializeField] private Color _comboOutlineColor = new(0.3f, 0f, 0f, 1f);
    [SerializeField] private float _comboOutlineMin = 2.5f;
    [SerializeField] private float _comboOutlineMax = 4.5f;
    [Tooltip("연계로 처치했을 때 더하는 글자 크기")]
    [SerializeField] private int _comboKillBonusSize = 8;

    // 적 하나의 기억: 최근에 때린 파티원 3칸(파티 최대 3명)과 머리 위치 콜라이더. 값 형식이라 할당이 없다
    private struct TargetMemory
    {
        public GameObject Attacker0;
        public GameObject Attacker1;
        public GameObject Attacker2;
        public float Time0;
        public float Time1;
        public float Time2;
        public float LastTime;
        public Collider Body;
        public bool BodyCached;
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
    // 적마다 최근에 때린 파티원
    private readonly Dictionary<Component, TargetMemory> _memories = new();
    private readonly List<Component> _staleMemories = new();
    private static string[] _numberTexts;
    private float _nextCleanup;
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

        float now = Time.time;
        if (now >= _nextCleanup)
        {
            RemoveStaleMemories(now);
            _nextCleanup = now + _comboMemorySeconds;
        }

        _memories.TryGetValue(target, out TargetMemory memory);
        bool partyHit = report.Info.AttackerTeam == Team.Player && report.Info.Attacker != null;
        int step = partyHit ? Remember(ref memory, report.Info.Attacker, now) : 0;
        Vector3 head = GetHeadPoint(target, ref memory);
        memory.LastTime = now;
        _memories[target] = memory;

        Entry entry = _free.Count > 0 ? _free.Dequeue() : TakeOldest();
        entry.Text.text = NumberText(Mathf.Max(1, Mathf.RoundToInt(amount)));
        if (partyHit)
        {
            ApplyComboStyle(entry, step, report.Result.IsKilled);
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
        entry.Anchor = head + new Vector3(UnityEngine.Random.Range(-_jitter, _jitter), 0f,
                                                          UnityEngine.Random.Range(-_jitter, _jitter));
        entry.Elapsed = 0f;
        entry.Text.gameObject.SetActive(true);
        entry.Rect.SetAsLastSibling();
        _active.Add(entry);
    }

    // 단계(0 = 1단계)가 오를수록 크고 진한 글자, 두꺼운 외곽선
    private void ApplyComboStyle(Entry entry, int step, bool killed)
    {
        float t = (float)step / (ComboSteps - 1);
        int size = Mathf.RoundToInt(Mathf.Lerp(_comboFirst.FontSize, _comboLast.FontSize, t));
        entry.Text.fontSize = killed ? size + _comboKillBonusSize : size;
        entry.Color = step == 0 ? _comboFirst.Color : step == 1 ? _comboMiddleColor : _comboLast.Color;
        if (step == 0)
        {
            // 혼자 때린 타격은 일반 숫자처럼 흰 글자에 기본 외곽선
            entry.PopScale = PopScale;
            entry.Outline.effectColor = DefaultOutlineColor;
            entry.Outline.effectDistance = DefaultOutlineDistance;
            return;
        }

        entry.PopScale = ComboPopScale;
        entry.Outline.effectColor = _comboOutlineColor;
        float outline = Mathf.Lerp(_comboOutlineMin, _comboOutlineMax, t);
        entry.Outline.effectDistance = new Vector2(outline, -outline);
    }

    // attacker의 타격을 기억하고, 기억 시간 안에 이 적을 때린 다른 파티원 수로 단계(0~2)를 돌려준다
    private int Remember(ref TargetMemory memory, GameObject attacker, float now)
    {
        int others = 0;
        if (IsOther(memory.Attacker0, memory.Time0, attacker, now))
        {
            others++;
        }

        if (IsOther(memory.Attacker1, memory.Time1, attacker, now))
        {
            others++;
        }

        if (IsOther(memory.Attacker2, memory.Time2, attacker, now))
        {
            others++;
        }

        // 같은 사람 칸이 있으면 시간만 갱신하고, 없으면 비었거나 가장 오래된 칸을 쓴다
        if (memory.Attacker0 == attacker)
        {
            memory.Time0 = now;
        }
        else if (memory.Attacker1 == attacker)
        {
            memory.Time1 = now;
        }
        else if (memory.Attacker2 == attacker)
        {
            memory.Time2 = now;
        }
        else
        {
            float age0 = memory.Attacker0 == null ? float.NegativeInfinity : memory.Time0;
            float age1 = memory.Attacker1 == null ? float.NegativeInfinity : memory.Time1;
            float age2 = memory.Attacker2 == null ? float.NegativeInfinity : memory.Time2;
            if (age0 <= age1 && age0 <= age2)
            {
                memory.Attacker0 = attacker;
                memory.Time0 = now;
            }
            else if (age1 <= age2)
            {
                memory.Attacker1 = attacker;
                memory.Time1 = now;
            }
            else
            {
                memory.Attacker2 = attacker;
                memory.Time2 = now;
            }
        }

        return Mathf.Min(others, ComboSteps - 1);
    }

    private bool IsOther(GameObject remembered, float time, GameObject attacker, float now)
    {
        return remembered != null && remembered != attacker && now - time <= _comboMemorySeconds;
    }

    // 끊긴 기록(기억 시간이 지남)과 풀로 돌아가거나 파괴된 적을 지운다. OnHit이 기억 시간마다 한 번만 부른다
    private void RemoveStaleMemories(float now)
    {
        _staleMemories.Clear();
        foreach (KeyValuePair<Component, TargetMemory> pair in _memories)
        {
            if (pair.Key == null || now - pair.Value.LastTime > _comboMemorySeconds)
            {
                _staleMemories.Add(pair.Key);
            }
        }

        foreach (Component key in _staleMemories)
        {
            _memories.Remove(key);
        }
    }

    // 자주 나오는 숫자는 문자열을 한 번만 만든다
    private static string NumberText(int value)
    {
        if (value >= CachedNumberCount)
        {
            return value.ToString();
        }

        _numberTexts ??= new string[CachedNumberCount];
        return _numberTexts[value] ??= value.ToString();
    }

    // 몸 콜라이더 꼭대기. 콜라이더가 없으면 발밑에서 2m 위. 콜라이더는 적의 기억 칸에 캐시한다
    private static Vector3 GetHeadPoint(Component target, ref TargetMemory memory)
    {
        if (!memory.BodyCached)
        {
            memory.Body = target.GetComponentInChildren<Collider>();
            memory.BodyCached = true;
        }

        Collider body = memory.Body;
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
