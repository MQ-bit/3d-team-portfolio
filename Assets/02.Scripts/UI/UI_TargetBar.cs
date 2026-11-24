using BoneBreaker;
using BoneBreaker.Enemy;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 화면 위 가운데 체력 바: 내가 조종하는 영웅이 맞힌 적의 이름과 체력을 보여 준다.
/// 맞힐 때마다 그 적으로 바뀌고, 마지막으로 맞힌 뒤 잠시 지나면(또는 쓰러지고 나면) 서서히 사라진다.
/// 씬에 붙이지 않고 AfterSceneLoad에 스스로 만든다. 맞힘은 CombatEvents.AnyHitLanded로 듣는다 (동료가 맞힌 적은 보이지 않는다).
/// </summary>
public class UI_TargetBar : MonoBehaviour
{
    // ---- 연출 파라미터 (게임플레이 수치 아님)
    private const int SortingOrder = 30;
    private const float HoldSeconds = 4f;        // 마지막으로 맞힌 뒤 보여 주는 시간
    private const float DeadHoldSeconds = 0.8f;  // 쓰러진 뒤 보여 주는 시간
    private const float FadeSeconds = 0.4f;
    private const float FollowSpeed = 3f;        // 채움이 목표 비율을 따라가는 속도 (초당 비율)
    private const float NormalWidth = 300f;      // 일반 몬스터(Minion): 좁은 바
    private const float SpecialWidth = 620f;     // 특수 몬스터(Minion 외: Brute·Rogue·Bomber·Wizard): 긴 바
    private const float BarHeight = 24f;
    private static readonly Color BackColor = new(0.08f, 0.02f, 0.03f, 0.92f);
    private static readonly Color FillColor = new(0.78f, 0.10f, 0.10f, 1f);
    private static readonly Color RimColor = new(0.86f, 0.68f, 0.36f, 1f);
    private static readonly Color TextColor = new(0.96f, 0.90f, 0.78f, 1f);

    private CanvasGroup _group;
    private RectTransform _root;
    private RectTransform _bar;
    private Image _fill;
    private Text _name;
    private Text _value;
    private IHealth _target;
    private Component _targetBody;
    private float _hideAt;
    private float _alpha;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (FindFirstObjectByType<UI_TargetBar>() != null)
        {
            return;
        }

        var go = new GameObject(nameof(UI_TargetBar));
        DontDestroyOnLoad(go);
        go.AddComponent<UI_TargetBar>();
    }

    private void Awake()
    {
        Build();
        _group.alpha = 0f;
    }

    private void OnEnable()
    {
        CombatEvents.AnyHitLanded += OnHitLanded;
    }

    private void OnDisable()
    {
        CombatEvents.AnyHitLanded -= OnHitLanded;
    }

    private void OnHitLanded(HitReport report)
    {
        if (!Party.HasPlayer || report.Info.Attacker != Party.Player.Object || report.Target is not IHealth health
            || report.Target is not Component body)
        {
            return;
        }

        EnemyController enemy = body.GetComponentInParent<EnemyController>();
        if (enemy == null)
        {
            return;
        }

        if (!ReferenceEquals(_target, health))
        {
            _target = health;
            _targetBody = body;
            _name.text = enemy.Type.ToString();
            float width = enemy.Type == EnemyType.Minion ? NormalWidth : SpecialWidth;
            _root.sizeDelta = new Vector2(width, BarHeight + 30f);
            _bar.sizeDelta = new Vector2(width, BarHeight);
            _fill.fillAmount = Mathf.Clamp01(health.Ratio);
        }

        _hideAt = Time.unscaledTime + HoldSeconds;
    }

    private void LateUpdate()
    {
        float now = Time.unscaledTime;
        // 맞힌 적이 사라졌으면(풀로 돌아감 등) 바로 거둔다
        if (_targetBody == null)
        {
            _target = null;
        }

        if (_target != null)
        {
            float max = _target.Max;
            float ratio = max > 0f ? Mathf.Clamp01(_target.Current / max) : 0f;
            _fill.fillAmount = Mathf.MoveTowards(_fill.fillAmount, ratio, FollowSpeed * Time.unscaledDeltaTime);
            _value.text = $"{Mathf.CeilToInt(_target.Current)} / {Mathf.CeilToInt(max)}";
            if (_target.Current <= 0f)
            {
                _hideAt = Mathf.Min(_hideAt, now + DeadHoldSeconds);
            }
        }

        float goal = _target != null && now < _hideAt ? 1f : 0f;
        _alpha = Mathf.MoveTowards(_alpha, goal, Time.unscaledDeltaTime / FadeSeconds);
        _group.alpha = _alpha;
    }

    // ---------------------------------------------------------------- 만들기

    private void Build()
    {
        UIKit.CreateCanvas("TargetBarCanvas", transform, SortingOrder, out _group);
        _group.interactable = false;
        _group.blocksRaycasts = false;
        Transform canvas = _group.transform;

        RectTransform root = _root = UI_StarShine.CreateRect("TargetBar", canvas);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 1f);
        root.pivot = new Vector2(0.5f, 1f);
        root.anchoredPosition = new Vector2(0f, -24f);
        root.sizeDelta = new Vector2(SpecialWidth, BarHeight + 30f);

        _name = CreateText("Name", root, 20, TextAnchor.LowerCenter);
        _name.rectTransform.anchorMin = new Vector2(0f, 0f);
        _name.rectTransform.anchorMax = new Vector2(1f, 1f);
        _name.rectTransform.offsetMin = new Vector2(0f, BarHeight + 2f);
        _name.rectTransform.offsetMax = Vector2.zero;

        RectTransform bar = _bar = UI_StarShine.CreateRect("Bar", root);
        bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(0.5f, 0f);
        bar.anchoredPosition = Vector2.zero;
        bar.sizeDelta = new Vector2(SpecialWidth, BarHeight);

        Sprite white = UI_StarShine.DrawSprite(4, (u, v) => Color.white);
        Image back = UI_StarShine.CreateImage("Back", bar, white);
        back.color = BackColor;
        Stretch(back.rectTransform);
        Outline rim = back.gameObject.AddComponent<Outline>();
        rim.effectColor = RimColor;
        rim.effectDistance = new Vector2(2f, 2f);

        _fill = UI_StarShine.CreateImage("Fill", bar, white);
        _fill.color = FillColor;
        _fill.type = Image.Type.Filled;
        _fill.fillMethod = Image.FillMethod.Horizontal;
        Stretch(_fill.rectTransform);

        _value = CreateText("Value", bar, 16, TextAnchor.MiddleCenter);
        Stretch(_value.rectTransform);
    }

    private static Text CreateText(string objectName, Transform parent, int size, TextAnchor anchor)
    {
        RectTransform rect = UI_StarShine.CreateRect(objectName, parent);
        Text text = rect.gameObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = size;
        text.fontStyle = FontStyle.Bold;
        text.alignment = anchor;
        text.color = TextColor;
        text.raycastTarget = false;
        rect.gameObject.AddComponent<Outline>().effectColor = new Color(0.03f, 0.02f, 0.04f, 0.95f);
        return text;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
