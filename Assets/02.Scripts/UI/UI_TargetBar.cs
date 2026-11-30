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
    // 피해 잔상: 빨강은 맞는 순간 바로 줄고, 깎인 부분은 하얀 기 도는 연한 빨강으로 잠깐 남았다가 옅어지며 따라 줄어든다.
    // 맞은 순간 잔상이 하얗게 번쩍했다가 피색으로 가라앉는다
    private const float ChipHoldSeconds = 0.45f;
    private const float ChipDrainSpeed = 0.6f;   // 잔상이 줄어드는 속도 (초당 비율)
    private const float ChipFlashSeconds = 0.18f;
    private static readonly Color ChipColor = new(0.86f, 0.8f, 0.8f, 0.9f);   // 색은 잔상 액체 그림(ChipLiquidColor)이 낸다. 번쩍임(흰색)보다 한 단 어둡게
    private const float ChipFadedAlpha = 0.45f;  // 줄어드는 동안 잔상이 이만큼까지 옅어진다
    private static readonly Color ChipFlashColor = Color.white;
    // 처치: 막대가 조각나 흩어진다
    // 뼈 막대 (Resources/HUD_BoneBar, 1024×192): 대 가운데 투명 창(x 160~863, y 48~143)으로 뒤의 체력 채움이 보인다.
    // 창 높이(96px)가 막대 높이(BarHeight)가 되게 줄인다: 배율 = 96 ÷ BarHeight. 9-slice 좌우 184px는 뼈마디라 늘리지 않는다
    private const float BoneWindowHeightPx = 96f;
    private const float BoneWindowLeftPx = 144f;   // 창의 둥근 끝까지 (160은 곧은 구간 시작). 채움이 둥근 끝까지 차야 왼쪽 끝이 비어 보이지 않는다 (모서리는 뼈가 덮는다)
    private const float BoneWindowTopPx = 48f;
    // 금: 체력이 이 비율 아래로 내려갈 때마다 한 단계씩 (Resources/HUD_BoneBarCrack1~3, 앞 단계 금을 모두 품는다)
    private static readonly float[] CrackThresholds = { 0.75f, 0.5f, 0.25f };
    private const float CrackShakeSeconds = 0.25f;
    private const float CrackShakePx = 5f;
    private const int CrackDustCount = 6;
    // 처치: 금이 다 간 뼈가 짧게 떨린 뒤 가운데에서 툭 부러진다. 두 동강이 살짝 벌어지며 바깥 끝이 처지고 서서히 사라진다
    private const float DeathShakeSeconds = 0.18f;
    private const float DeathShakePx = 8f;
    private const float SnapSeconds = 0.35f;        // 부러져 처지는 시간
    private const float SnapAngle = 6f;             // 두 동강이 처지는 각도 (도). "살짝" 부러지게 작게
    private const float SnapGapPx = 10f;            // 두 동강이 벌어지는 거리 (한쪽)
    private const float SnapDropPx = 8f;
    private const float DeathFadeSeconds = 0.45f;   // 부러진 뒤 사라지는 시간
    private const float ShardSeconds = 0.75f;
    private const float ShardGravity = 1100f;
    private static readonly Color ShardStone = new(0.93f, 0.86f, 0.70f);   // 뼈 조각 (뼈 막대가 부러진다)
    private static readonly Color ShardBlood = new(0.55f, 0.07f, 0.06f);
    private const float SpecialWidth = 480f;     // 특수 몬스터(Minion 외: Brute·Rogue·Bomber·Wizard): 긴 바
    private const float BarHeight = 32f;          // 뼈 막대 창 높이 (뼈·금이 읽히게 두툼하게)
    private const float LiquidReferenceSize = 200f;
    private static readonly int LiquidPatternScale = Shader.PropertyToID("_LiquidPatternScale");
    private static readonly Color BackColor = new(0.10f, 0.10f, 0.10f, 0.92f);
    private static readonly Color RimColor = new(0.45f, 0.45f, 0.45f, 1f);
    // 레벨업 카드 틀(UILevelUpCard)을 쓸 때 틀에 곱하는 색: 붉은 기를 살짝 띤 청동
    private static readonly Color SpecialRimColor = Color.white;
    private const float CardFrameMultiplier = 9f;    // 돌 액자(9-slice 96) 두께 배율: 96 ÷ 9 ≈ 11px (안쪽 어두운 바탕 포함)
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
    private Image _chip;
    private CanvasGroup _barGroup;
    private RectTransform _shardRoot;
    private float _chipHoldUntil;
    private float _chipFlashAt = -1f;
    private float _lastRatio = 1f;
    private bool _shattered;
    private Image _crack;
    private RectTransform[] _halves;   // 처치 때 만든 두 동강 (왼쪽·오른쪽)
    private Sprite[] _crackSprites;
    private int _crackStage;
    private float _crackAt = -10f;
    private float _shatterAt;
    private readonly System.Collections.Generic.List<(RectTransform Rect, Vector2 Velocity, float Spin)> _shards = new();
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
            _chip.fillAmount = _fill.fillAmount;
            _lastRatio = _fill.fillAmount;
            ClearShards();
            SetCrackStage(CrackStageFor(_fill.fillAmount), effects: false);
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
            if (_shattered && ratio > 0f)
            {
                ClearShards();   // 같은 대상이 되살아나면(시험 더미 등) 막대를 다시 세운다
            }

            if (ratio < _lastRatio - 0.0001f)
            {
                _chipHoldUntil = now + ChipHoldSeconds;   // 새로 맞을 때마다 잔상을 잠깐 붙잡아 둔다
                _chipFlashAt = now;
            }

            _lastRatio = ratio;
            int stage = CrackStageFor(ratio);
            if (stage != _crackStage)
            {
                SetCrackStage(stage, effects: stage > _crackStage);   // 회복해서 단계가 내려가면 조용히 바꾼다
            }
            _fill.fillAmount = ratio;   // 빨강은 바로 (줄어드는 움직임은 잔상이 맡는다)
            var chipColor = Color.Lerp(ChipFlashColor, ChipColor, Mathf.Clamp01((now - _chipFlashAt) / ChipFlashSeconds));
            if (now >= _chipHoldUntil)
            {
                // 따라 줄어드는 동안은 남은 잔상 길이에 맞춰 옅어진다 (잔상이 스러지는 느낌)
                float left = Mathf.Clamp01((_chip.fillAmount - _fill.fillAmount) * 4f);
                chipColor.a *= Mathf.Lerp(ChipFadedAlpha, 1f, left);
            }

            _chip.color = chipColor;
            float chip = now < _chipHoldUntil ? _chip.fillAmount : Mathf.MoveTowards(_chip.fillAmount, _fill.fillAmount, ChipDrainSpeed * Time.unscaledDeltaTime);
            _chip.fillAmount = Mathf.Max(chip, _fill.fillAmount);   // 회복하면 잔상도 같이 올라간다
            if (_target.Current <= 0f)
            {
                _hideAt = Mathf.Min(_hideAt, now + DeadHoldSeconds);
                if (!_shattered)
                {
                    Shatter();
                }
            }
        }

        AnimateShards(now);
        if (_shattered && _halves != null)
        {
            // 처치: 짧게 떨고 → 가운데에서 부러져 두 동강이 벌어지며 바깥 끝이 처지고 → 흐려진다
            float deathAge = now - _shatterAt;
            float shake = deathAge < DeathShakeSeconds ? Mathf.Sin(deathAge * 80f) * DeathShakePx * (1f - deathAge / DeathShakeSeconds) : 0f;
            float snap = Mathf.Clamp01((deathAge - DeathShakeSeconds) / SnapSeconds);
            snap = 1f - (1f - snap) * (1f - snap) * (1f - snap);   // 툭 꺾이고 천천히 멈춘다
            float fade = 1f - Mathf.Clamp01((deathAge - DeathShakeSeconds - SnapSeconds * 0.5f) / DeathFadeSeconds);
            for (int i = 0; i < _halves.Length; i++)
            {
                RectTransform half = _halves[i];
                if (half == null)
                {
                    continue;
                }

                float side = i == 0 ? -1f : 1f;
                half.anchoredPosition = new Vector2(shake + side * SnapGapPx * snap, BarHeight * 0.5f - SnapDropPx * snap);
                half.localRotation = Quaternion.Euler(0f, 0f, -side * SnapAngle * snap);   // 바깥 끝이 아래로
                foreach (CanvasGroup group in half.GetComponentsInChildren<CanvasGroup>())
                {
                    group.alpha = fade;
                }
            }
        }
        else
        {
            float shakeAge = now - _crackAt;
            _bar.anchoredPosition = shakeAge < CrackShakeSeconds
                ? new Vector2(Mathf.Sin(shakeAge * 70f) * CrackShakePx * (1f - shakeAge / CrackShakeSeconds), 0f)
                : Vector2.zero;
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
        Sprite card = Resources.Load<Sprite>("HUD_PlateFrame");   // 하단 HUD와 같은 돌 액자
        Sprite boneBar = Resources.Load<Sprite>("HUD_BoneBar");
        bool cardFrame = card != null;
        if (boneBar != null)
        {
            // 뼈 막대는 채움 위에 덮는다 (아래에서 만든다). 여기서는 자리만 비운다
            cardFrame = true;
        }
        else if (cardFrame)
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

        _barGroup = bar.gameObject.AddComponent<CanvasGroup>();
        // 빨강 채움과 같은 액체 질감(위 밝고 아래 짙은 명암 + 같은 무늬 재질)을 하얀 기 도는 연한 빨강으로.
        // Filled는 그림이 있어야 fillAmount가 먹는다 (그림이 없으면 칸 전체를 그려 잔상이 줄지 않는다)
        _chip = UIKit.CreateImage("Chip", bar, UI_StarShine.DrawSprite(32, (x, y) => ChipLiquidColor(y)), ChipColor);
        _chip.type = Image.Type.Filled;
        _chip.fillMethod = Image.FillMethod.Horizontal;
        Stretch(_chip.rectTransform);

        Sprite liquid = UI_StarShine.DrawSprite(32, (x, y) => BarLiquidColor(y));
        _fill = UI_StarShine.CreateImage("Fill", bar, liquid);
        Material sharedLiquid = Resources.Load<Material>("HUD_OrbLiquidDetail");
        if (sharedLiquid != null)
        {
            _liquidMaterial = new Material(sharedLiquid);
            _fill.material = _liquidMaterial;
            SetLiquidPatternScale(SpecialWidth);
            _chip.material = _liquidMaterial;   // 잔상도 빨강과 같은 무늬가 흐르게
        }
        _fill.type = Image.Type.Filled;
        _fill.fillMethod = Image.FillMethod.Horizontal;
        Stretch(_fill.rectTransform);

        if (boneBar != null)
        {
            // 뼈 막대: 투명 창이 막대(채움) 자리와 겹치게 바깥으로 넓혀 덮는다. 뼈마디는 9-slice로 늘리지 않는다
            float scale = BarHeight / BoneWindowHeightPx;
            float side = BoneWindowLeftPx * scale;
            float above = BoneWindowTopPx * scale;
            _rim = UIKit.CreateImage("BoneBar", bar, boneBar, SpecialRimColor);
            _rim.type = Image.Type.Sliced;
            _rim.pixelsPerUnitMultiplier = 1f / scale;
            Stretch(_rim.rectTransform);
            _rim.rectTransform.offsetMin = new Vector2(-side, -above);
            _rim.rectTransform.offsetMax = new Vector2(side, above);

            _crackSprites = new[] { Resources.Load<Sprite>("HUD_BoneBarCrack1"), Resources.Load<Sprite>("HUD_BoneBarCrack2"), Resources.Load<Sprite>("HUD_BoneBarCrack3") };
            _crack = UIKit.CreateImage("Crack", bar, null, Color.white);
            _crack.type = Image.Type.Sliced;
            _crack.pixelsPerUnitMultiplier = 1f / scale;
            Stretch(_crack.rectTransform);
            _crack.rectTransform.offsetMin = _rim.rectTransform.offsetMin;
            _crack.rectTransform.offsetMax = _rim.rectTransform.offsetMax;
            _crack.enabled = false;
        }

        _shardRoot = UI_StarShine.CreateRect("Shards", root);
        _shardRoot.anchorMin = _shardRoot.anchorMax = _shardRoot.pivot = new Vector2(0.5f, 0f);
        _shardRoot.anchoredPosition = new Vector2(0f, BarHeight * 0.5f);
        _shardRoot.sizeDelta = Vector2.zero;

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

    private static int CrackStageFor(float ratio)
    {
        int stage = 0;
        foreach (float threshold in CrackThresholds)
        {
            if (ratio < threshold)
            {
                stage++;
            }
        }

        return stage;
    }

    // 금 단계를 바꾼다. 새로 금이 갈 때는 막대가 짧게 떨리고 뼛가루가 튄다
    private void SetCrackStage(int stage, bool effects)
    {
        _crackStage = stage;
        if (_crack == null)
        {
            return;
        }

        Sprite sprite = stage > 0 && _crackSprites != null && stage <= _crackSprites.Length ? _crackSprites[stage - 1] : null;
        _crack.sprite = sprite;
        _crack.enabled = sprite != null;
        if (effects && !_shattered)
        {
            _crackAt = Time.unscaledTime;
            _shatterAt = Time.unscaledTime;
            SpawnShards(CrackDustCount, new Vector2(4f, 9f), new Vector2(60f, 180f), dustOnly: true);
        }
    }

    // 쓰러지는 순간: 금을 다 그리고, 막대를 복사해 왼쪽·오른쪽 절반만 보이게 자른 두 동강을 만든다 (LateUpdate가 떨고 부러뜨린다)
    private void Shatter()
    {
        _shattered = true;
        _shatterAt = Time.unscaledTime;
        SetCrackStage(CrackThresholds.Length, effects: false);
        ClearHalves();
        Rect bone = _rim != null ? _rim.rectTransform.rect : _bar.rect;
        _halves = new RectTransform[2];
        for (int i = 0; i < 2; i++)
        {
            bool left = i == 0;
            // 자르는 칸: 막대 가운데를 축으로 한쪽 절반 (돌릴 때 가운데가 경첩이 된다)
            // 돌려도 잘리는 칸이 같이 돌도록 스텐실 마스크(Mask)를 쓴다 (RectMask2D는 회전을 따라가지 않는다)
            RectTransform clip = new GameObject(left ? "HalfLeft" : "HalfRight", typeof(RectTransform), typeof(Image), typeof(Mask)).GetComponent<RectTransform>();
            clip.SetParent(_root, false);
            clip.GetComponent<Mask>().showMaskGraphic = false;
            clip.anchorMin = clip.anchorMax = new Vector2(0.5f, 0f);
            clip.pivot = new Vector2(left ? 1f : 0f, 0.5f);
            clip.sizeDelta = new Vector2(bone.width * 0.5f + 2f, bone.height + 8f);
            clip.anchoredPosition = new Vector2(0f, BarHeight * 0.5f);
            GameObject copy = Instantiate(_bar.gameObject, clip, false);
            var copyRect = (RectTransform)copy.transform;
            copyRect.anchorMin = copyRect.anchorMax = new Vector2(left ? 1f : 0f, 0.5f);
            copyRect.pivot = new Vector2(0.5f, 0.5f);
            copyRect.anchoredPosition = Vector2.zero;
            copyRect.sizeDelta = _bar.sizeDelta;
            _halves[i] = clip;
        }

        _barGroup.alpha = 0f;   // 원래 막대는 숨기고 두 동강만 보인다
    }

    private void ClearHalves()
    {
        if (_halves == null)
        {
            return;
        }

        foreach (RectTransform half in _halves)
        {
            if (half != null)
            {
                Destroy(half.gameObject);
            }
        }

        _halves = null;
    }

    // 막대 폭에 고르게 조각을 뿌린다. dustOnly면 작은 뼛가루만 (금이 갈 때)
    private void SpawnShards(int count, Vector2 sizeRange, Vector2 riseRange, bool dustOnly)
    {
        float width = _bar.sizeDelta.x + CardFramePadding * 2f;
        for (int i = 0; i < count; i++)
        {
            float along = (i + Random.value) / count - 0.5f;
            Color color = !dustOnly && i % 3 == 0 ? ShardBlood : Color.Lerp(ShardStone, Color.white, Random.value * 0.25f);
            Image shard = UIKit.CreateImage("Shard", _shardRoot, null, color);
            RectTransform rect = shard.rectTransform;
            rect.sizeDelta = new Vector2(Random.Range(sizeRange.x, sizeRange.y), Random.Range(sizeRange.x * 0.7f, sizeRange.y * 0.7f));
            rect.anchoredPosition = new Vector2(along * width, Random.Range(-8f, 8f));
            rect.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-30f, 30f));
            var velocity = new Vector2(along * Random.Range(dustOnly ? 80f : 250f, dustOnly ? 200f : 520f), Random.Range(riseRange.x, riseRange.y));
            _shards.Add((rect, velocity, Random.Range(-540f, 540f)));
        }
    }

    private void AnimateShards(float now)
    {
        if (_shards.Count == 0)
        {
            return;
        }

        float dt = Time.unscaledDeltaTime;
        float fade = 1f - Mathf.Clamp01((now - _shatterAt) / ShardSeconds);
        for (int i = 0; i < _shards.Count; i++)
        {
            (RectTransform rect, Vector2 velocity, float spin) = _shards[i];
            velocity.y -= ShardGravity * dt;
            rect.anchoredPosition += velocity * dt;
            rect.localRotation *= Quaternion.Euler(0f, 0f, spin * dt);
            rect.GetComponent<Image>().canvasRenderer.SetAlpha(fade);
            _shards[i] = (rect, velocity, spin);
        }

        if (fade <= 0f)
        {
            ClearShards(keepState: true);
        }
    }

    // 조각을 지운다. 새 대상을 잡을 때(keepState 아님)는 막대를 다시 보이게 한다
    private void ClearShards(bool keepState = false)
    {
        foreach ((RectTransform rect, _, _) in _shards)
        {
            if (rect != null)
            {
                Destroy(rect.gameObject);
            }
        }

        _shards.Clear();
        if (!keepState)
        {
            ClearHalves();
            _shattered = false;
            _barGroup.alpha = 1f;
        }
    }

    private void SetLiquidPatternScale(float width)
    {
        if (_liquidMaterial != null)
        {
            _liquidMaterial.SetVector(LiquidPatternScale,
                new Vector4(width / LiquidReferenceSize, BarHeight / LiquidReferenceSize, 0f, 0f));
        }
    }

    // 잔상 액체: 빨강 채움과 같은 세로 명암을 하얀 기 도는 연한 빨강으로
    private static Color ChipLiquidColor(float y)
    {
        var top = new Color(1f, 0.80f, 0.77f);
        var center = new Color(0.93f, 0.55f, 0.52f);
        var bottom = new Color(0.62f, 0.27f, 0.27f);
        return y >= 0f ? Color.Lerp(center, top, y) : Color.Lerp(center, bottom, -y);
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
        text.font = UIKit.Font;
        text.fontSize = size;
        text.fontStyle = UIKit.Style(FontStyle.Bold);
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
