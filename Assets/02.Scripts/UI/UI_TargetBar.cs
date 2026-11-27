using BoneBreaker;
using BoneBreaker.Enemy;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 화면 위 가운데 체력 바: 내가 조종하는 영웅이 맞힌 적의 이름과 체력을 보여 준다.
/// 특수 몬스터(브루트·로그·마법사)만 보여 준다 (11/26, 잡몹은 표시 안 함). 마지막으로 맞힌 뒤 잠시 지나면 서서히 사라진다.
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
    private const float SpecialWidth = 450f;     // 특수 몬스터(Minion 외: Brute·Rogue·Bomber·Wizard): 긴 바
    private const float BarHeight = 24f;
    private const float LiquidReferenceSize = 200f;
    private static readonly int LiquidPatternScale = Shader.PropertyToID("_LiquidPatternScale");
    private static readonly Color BackColor = new(0.10f, 0.10f, 0.10f, 0.92f);
    private static readonly Color RimColor = new(0.45f, 0.45f, 0.45f, 1f);
    // 레벨업 카드 틀(UILevelUpCard)을 쓸 때 틀에 곱하는 색: 붉은 기를 살짝 띤 청동
    private static readonly Color SpecialRimColor = new(1f, 0.86f, 0.80f, 1f);
    private const float CardFrameMultiplier = 12f;   // 카드 틀(9-slice 180) 두께 배율: 180 ÷ 12 = 15px
    private const float CardFramePadding = 13f;
    private static readonly Color TextColor = new(0.92f, 0.92f, 0.92f, 1f);
    private static readonly Color SpecialTextColor = new(0.97f, 0.82f, 0.76f, 1f);

    // 왼쪽 장식의 외곽. 안쪽으로 뻗는 두 갈래가 바의 위아래를 감싼다.
    private static readonly Vector2[] BracketOutline =
    {
        new(0.97f, 0.89f), new(-0.32f, 0.94f), new(-0.77f, 0.59f),
        new(-0.98f, 0f), new(-0.77f, -0.59f), new(-0.32f, -0.94f),
        new(0.97f, -0.89f), new(0.78f, -0.58f), new(0.54f, -0.40f),
        new(0.22f, 0f), new(0.54f, 0.40f), new(0.78f, 0.58f),
    };

    private CanvasGroup _group;
    private RectTransform _root;
    private RectTransform _bar;
    private Image _fill;
    private Material _liquidMaterial;
    private Image _rim;
    private Text _name;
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

    private void OnDestroy()
    {
        if (_liquidMaterial != null)
        {
            Destroy(_liquidMaterial);
        }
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

        // 11/26 송재현: 잡몹(미니언·폭탄병)은 체력 바를 띄우지 않는다. 특수 몬스터(브루트·로그·마법사)만
        if (enemy.Type == EnemyType.Minion || enemy.Type == EnemyType.Bomber)
        {
            return;
        }

        if (!ReferenceEquals(_target, health))
        {
            _target = health;
            _targetBody = body;
            _name.text = enemy.Type.ToString();
            _name.color = SpecialTextColor;
            float width = SpecialWidth;
            _root.sizeDelta = new Vector2(width, BarHeight + 30f);
            _bar.sizeDelta = new Vector2(width, BarHeight);
            SetLiquidPatternScale(width);
            _rim.color = SpecialRimColor;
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
        // 카드 틀이 바 바깥으로 CardFramePadding만큼 나오므로 이름은 그 위에 둔다
        _name.rectTransform.offsetMin = new Vector2(0f, BarHeight + CardFramePadding + 2f);
        // 남은 높이(15)가 글자(20)보다 낮으면 Text가 글자를 통째로 숨기므로 위로 넉넉히 연다
        _name.rectTransform.offsetMax = new Vector2(0f, 24f);

        RectTransform bar = _bar = UI_StarShine.CreateRect("Bar", root);
        bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(0.5f, 0f);
        bar.anchoredPosition = Vector2.zero;
        bar.sizeDelta = new Vector2(SpecialWidth, BarHeight);

        Sprite stone = UI_StarShine.DrawSprite(256, BarStonePixel);
        // 레벨업 카드와 같은 틀(가죽 바탕 + 금속 테두리·장식 모서리)로 감싼다. 그림이 없으면 예전 돌 틀
        Sprite card = Resources.Load<Sprite>("UILevelUpCard");
        bool cardFrame = card != null;
        if (cardFrame)
        {
            _rim = UIKit.CreateImage("CardFrame", bar, card, SpecialRimColor);
            _rim.type = Image.Type.Sliced;
            _rim.fillCenter = true;
            _rim.pixelsPerUnitMultiplier = CardFrameMultiplier;
            UIKit.Stretch(_rim.rectTransform, -CardFramePadding);
        }
        else
        {
            _rim = UIKit.CreateImage("StoneFrame", bar, stone, RimColor);
            UIKit.Stretch(_rim.rectTransform, -3f);
        }

        Image back = UIKit.CreateImage("Back", bar, stone, BackColor);
        Stretch(back.rectTransform);

        Sprite liquid = UI_StarShine.DrawSprite(32, (x, y) => BarLiquidColor(y));
        _fill = UI_StarShine.CreateImage("Fill", bar, liquid);
        Material sharedLiquid = Resources.Load<Material>("HUD_OrbLiquidDetail");
        if (sharedLiquid != null)
        {
            _liquidMaterial = new Material(sharedLiquid);
            _fill.material = _liquidMaterial;
            SetLiquidPatternScale(SpecialWidth);
        }
        _fill.type = Image.Type.Filled;
        _fill.fillMethod = Image.FillMethod.Horizontal;
        Stretch(_fill.rectTransform);

        // 카드 틀에는 장식 모서리가 있어 돌 브래킷은 예전 돌 틀일 때만 붙인다
        if (cardFrame)
        {
            return;
        }

        Sprite bracket = UI_StarShine.DrawSprite(96, BracketPixel);
        Image leftBracket = UI_StarShine.CreateImage("LeftBracket", bar, bracket);
        Image rightBracket = UI_StarShine.CreateImage("RightBracket", bar, bracket);
        var bracketSize = new Vector2(20f, 38f);
        UIKit.Place(leftBracket.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0f), bracketSize);
        UIKit.Place(rightBracket.rectTransform, new Vector2(1f, 0.5f), new Vector2(-1f, 0f), bracketSize);
        rightBracket.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
    }

    private void SetLiquidPatternScale(float width)
    {
        if (_liquidMaterial != null)
        {
            _liquidMaterial.SetVector(LiquidPatternScale,
                new Vector4(width / LiquidReferenceSize, BarHeight / LiquidReferenceSize, 0f, 0f));
        }
    }

    private static Color BarLiquidColor(float y)
    {
        // 플레이어 구슬 에셋의 위쪽, 중심, 아래쪽 빨강을 바의 세로 방향에 맞춘다.
        var top = new Color(0.88f, 0.12f, 0.11f);
        var center = new Color(0.74f, 0.075f, 0.067f);
        var bottom = new Color(0.38f, 0.024f, 0.035f);
        return y >= 0f ? Color.Lerp(center, top, y) : Color.Lerp(center, bottom, -y);
    }

    private static Color BarStonePixel(float x, float y)
    {
        float bevel = Mathf.Clamp01((Mathf.Abs(y) - 0.91f) * 11f);
        float grain = UIKit.StoneGrain(x * 4f, y * 0.5f);
        float face = Mathf.Lerp(0.45f, 0.83f, grain);
        float shade = Mathf.Lerp(face, y > 0f ? 0.98f : 0.31f, bevel);
        return new Color(shade, shade, shade);
    }

    private static Color BracketPixel(float x, float y)
    {
        var position = new Vector2(x, y);
        bool inside = false;
        float nearestEdge = float.MaxValue;

        Vector2 previous = BracketOutline[BracketOutline.Length - 1];
        foreach (Vector2 vertex in BracketOutline)
        {
            Vector2 edge = vertex - previous;
            Vector2 offset = position - previous;
            float along = Mathf.Clamp01(Vector2.Dot(offset, edge) / edge.sqrMagnitude);
            nearestEdge = Mathf.Min(nearestEdge, (offset - edge * along).sqrMagnitude);

            if ((previous.y > y) != (vertex.y > y) && x < previous.x + edge.x * (y - previous.y) / edge.y)
            {
                inside = !inside;
            }
            previous = vertex;
        }

        float distance = Mathf.Sqrt(nearestEdge);
        float opacity = Mathf.Clamp01(0.5f + (inside ? distance : -distance) * 40f);
        float bevel = 1f - Mathf.SmoothStep(0.022f, 0.17f, distance);
        float light = Mathf.InverseLerp(-1f, 1f, y);
        // 화면에서 보이는 크기(20x38)에 맞춘 돌 결: 큰 얼룩, 깎인 자국, 파인 점. 고운 알갱이는 뭉개져 안 보인다.
        float blotch = Mathf.PerlinNoise(7f + x * 2.6f, 2f + y * 2.6f);
        float chip = Mathf.PerlinNoise(4f + x * 8f, 11f + y * 8f);
        float pit = Mathf.PerlinNoise(19f + x * 19f, 5f + y * 19f);
        float grain = blotch * 0.46f + chip * 0.34f + pit * 0.20f;
        float pitDark = Mathf.Clamp01((0.34f - pit) * 7f);
        float face = Mathf.Lerp(0.22f, 0.44f, light) * Mathf.Lerp(0.40f, 1.75f, grain) * (1f - 0.45f * pitDark);
        float edgeLight = Mathf.Lerp(0.30f, 0.62f, light);
        float shade = Mathf.Lerp(face, edgeLight, bevel * Mathf.Lerp(0.60f, 1f, grain));
        return new Color(shade, shade * 0.985f, shade * 0.96f, opacity);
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
        rect.gameObject.AddComponent<Outline>().effectColor = new Color(0.03f, 0.03f, 0.03f, 0.95f);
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
