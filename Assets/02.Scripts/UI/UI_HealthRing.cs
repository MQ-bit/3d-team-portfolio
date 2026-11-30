using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 체력 구슬을 두른 링의 붉은 띠: 구슬 액체 높이에 맞춰, 체력 비율만큼 올라온 수평선 아래의 링 구간이 차 있다.
/// 아래(6시)를 중심으로 좌우 대칭이고, 체력이 줄면 위쪽(12시)부터 빈 틈이 양쪽으로 벌어진다. 줄어든 만큼 옅은 층이 잠깐 남았다가 따라 줄고,
/// 채움 양 끝에서 빛 마커가 숨 쉬고, 맞으면 번쩍이며, 체력이 낮으면 박동한다.
/// BoneCounter가 만드는 오버레이 캔버스 위에 Build로 붙는다. 채움과 잔상은 구슬(UI_PlayerHealth)이 그리는 값을 그대로 읽어
/// 구슬과 시차 없이 움직이고, 체력은 낮은 체력 박동 판정에만 쓴다(조종 캐릭터를 주기적으로 다시 읽는다).
/// 방사형 채움은 한쪽으로만 차므로, 같은 띠를 시계/반시계 두 장으로 겹쳐 각각 절반씩 채운다.
/// </summary>
[DefaultExecutionOrder(100)]   // 구슬(UI_PlayerHealth)이 채움·잔상을 갱신한 뒤에 읽는다
public class UI_HealthRing : MonoBehaviour
{
    private const float RefreshInterval = 0.25f;

    // ---- 연출 파라미터 (게임플레이 수치 아님)
    private const float OrbHalfHeightRatio = 0.8967f;   // 구슬 반높이(82) / 링 띠 반지름(91.45), HUD_Canvas의 PlayerHealth 164
    private const float ResourceEndTransition = 0.04f;
    private const float HitFlashSeconds = 0.25f;    // UI_PlayerHealth의 테두리 번쩍임과 같은 길이
    private const float LowRatioThreshold = 0.3f;
    private const float LowPulseSpeed = 5f;
    private const float BandRadiusRatio = 0.9145f;  // 띠 가운데 반지름 / 링 반지름 (BoneCounter.RingInlayPixel의 0.864~0.965)
    private const float BandHalfWidthRatio = 0.0505f;
    private const float HealGlowSeconds = 0.7f;
    private const float IdleBreathSpeed = 1.6f;      // 풀피에서도 채움이 아주 조금 숨 쉰다
    private const float MarkerEdgeFade = 0.012f;    // 거의 비었거나 가득 찼을 땐 마커를 숨긴다
    private const float FlowSpeed = 14f;             // 띠 안 기포가 아래(6시)에서 위로 올라가는 속도 (도/초)
    private const float FlowRiseBoost = 4f;          // 값이 늘어나는 동안 흐름이 이만큼 빨라진다
    private const float FlowAlpha = 0.42f;
    private const float FlowRiseAlpha = 0.4f;        // 늘어나는 동안 더 밝아지는 양
    private const int FlowBubbleCount = 34;
    // 철권 레이지처럼 값이 낮을 때 링 둘레에 일렁이는 불꽃 오라 (연출 값)
    private const float RageScale = 1.32f;           // 오라 그림 크기 (링 대비)
    private const float RageBandOuter = 0.965f / RageScale;   // 오라 그림 안에서 링 띠 바깥 반지름
    private static readonly Color HealthRageColor = new(1f, 0.32f, 0.1f);       // 바깥 불: 붉은 주황
    private static readonly Color HealthRageCoreColor = new(1f, 0.78f, 0.25f);      // 안쪽 불: 노란 주황
    private const float RageCoreHeight = 0.55f;      // 안쪽 불길 높이 (바깥 불 대비)
    private const float RageSwaySpeed = 2.2f;        // 불길이 좌우로 흔들리는 빠르기
    private const float RageSwayDegrees = 3.5f;

    private static readonly Color TrackColor = new(0.443f, 0.427f, 0.427f);   // 빈 칸: 스킬 판 홈과 같은 짙은 부조 돌색 (HUD_SkillPlate 113,109,109)
    private static readonly Vector2 MarkerSize = new(9f, 5f);
    private const float RingMute = 0.22f;   // 자원 띠 채도를 낮추는 정도
    private const float RingDim = 0.92f;
    private static readonly Color GhostColor = new(1f, 0.40f, 0.26f, 0.8f);
    private static readonly Color FillColor = new(0.70f, 0.17f, 0.15f);   // 구슬 액체의 붉은색에서 채도를 낮춰 회색 돌판 옆에서 덜 튀게
    private static readonly Color FlashColor = new(1f, 0.52f, 0.42f);
    private static readonly Color MarkerColor = new(1f, 0.42f, 0.30f);
    private static readonly Color DangerGlowColor = new(0.95f, 0.08f, 0.06f);
    private static readonly Color HealGlowColor = new(1f, 0.84f, 0.45f);
    private static Sprite _glintSprite;
    private static Sprite _haloSprite;
    private static Sprite _flowSprite;
    private static Sprite _rageSprite;
    private static Sprite _rageCoreSprite;
    private static Vector3[] _bubbles;
    private static readonly Color CriticalFillColor = new(1f, 0.26f, 0.31f);
    private static readonly Color CriticalMarkerColor = new(1f, 0.72f, 0.73f);

    // 한 겹 = 시계 방향 절반 + 반시계 방향 절반
    private Image[] _fill;
    private Image[] _ghost;
    private Image[] _marker;
    private Image _halo;
    private Image[] _flow;               // 채움 안에서만 보이는 기포·흐름 층 (채움 반쪽마다 하나, 마스크로 잘린다)
    private Image[] _rage;               // 링 둘레 불꽃 오라 두 겹 (서로 반대로 돌며 일렁인다)
    private float _flowAngle;
    private Vector2 _center;
    private float _radius;
    private Image _track;
    private Image _orbFill;
    private Image _orbGhost;
    private bool _resourceMode;          // true면 체력 대신 오른쪽 자원 구슬(UI_ResourceOrb)을 따른다
    private UI_ResourceOrb _resource;
    private Color _tint;
    private Color _fillColor = FillColor;
    private Color _flashColor = FlashColor;
    private Color _markerColor = MarkerColor;
    private Color _dangerColor = DangerGlowColor;
    private IHealth _health;
    private GameObject _current;
    private float _nextRefreshTime;
    private float _lastFill = -1f;
    private float _flashUntil;
    private float _healUntil;

    /// <param name="resource">false면 체력 구슬(UI_PlayerHealth)을, true면 자원 구슬(UI_ResourceOrb)을 따른다.</param>
    public static void Build(Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Sprite band, bool resource)
    {
        if (_haloSprite == null)
        {
            _haloSprite = UI_StarShine.DrawSprite(256, HaloPixel);
            _glintSprite = UI_StarShine.DrawSprite(64, GlintPixel);
        }

        if (_flowSprite == null)
        {
            _flowSprite = UI_StarShine.DrawSprite(256, FlowPixel);
        }

        if (_rageSprite == null)
        {
            _rageSprite = UI_StarShine.DrawSprite(256, (x, y) => RagePixel(x, y, 1f, 0f));
            _rageCoreSprite = UI_StarShine.DrawSprite(256, (x, y) => RagePixel(x, y, RageCoreHeight, 4.7f));
        }

        // 불꽃 오라는 링보다 먼저 만들어 링 뒤에서 바깥으로 타오르게 한다
        var rage = new Image[2];
        for (int i = 0; i < 2; i++)
        {
            rage[i] = UIKit.CreateImage(i == 0 ? "RingRage" : "RingRageCore", parent, i == 0 ? _rageSprite : _rageCoreSprite, Color.clear);
            rage[i].raycastTarget = false;
            UIKit.Place(rage[i].rectTransform, anchor, position, size * RageScale);
        }

        // 링 바깥으로 번지는 후광: 체력이 낮거나 맞았을 때 붉게, 회복하면 금빛으로
        Image track = UIKit.CreateImage("RingTrack", parent, band, TrackColor);
        UIKit.Place(track.rectTransform, anchor, position, size);
        Image[] ghost = CreateHalves("RingGhost", parent, band, GhostColor, anchor, position, size);
        Image[] fill = CreateHalves("RingFill", parent, band, FillColor, anchor, position, size);
        // 채움 반쪽을 마스크로 써서 기포 층이 차 있는 구간에서만 보이게 한다 (채움 이미지가 Filled라 마스크도 같이 줄고 는다)
        var flow = new Image[2];
        for (int i = 0; i < 2; i++)
        {
            fill[i].gameObject.AddComponent<Mask>().showMaskGraphic = true;
            flow[i] = UIKit.CreateImage("RingFlow", fill[i].transform, _flowSprite, Color.clear);
            flow[i].raycastTarget = false;
            RectTransform rect = flow[i].rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        Image halo = UIKit.CreateImage("RingHalo", parent, _haloSprite, Color.clear);
        UIKit.Place(halo.rectTransform, anchor, position, size);

        var marker = new Image[2];
        for (int i = 0; i < 2; i++)
        {
            marker[i] = UIKit.CreateImage("RingMarker", parent, _glintSprite, MarkerColor);
            UIKit.Place(marker[i].rectTransform, anchor, position, MarkerSize);
        }

        UI_HealthRing ring = track.gameObject.AddComponent<UI_HealthRing>();
        ring._resourceMode = resource;
        ring._track = track;
        ring._fill = fill;
        ring._ghost = ghost;
        ring._marker = marker;
        ring._halo = halo;
        ring._flow = flow;
        ring._rage = rage;
        ring._center = position;
        ring._radius = size.x * 0.5f * BandRadiusRatio;
    }

    private static Image[] CreateHalves(string objectName, Transform parent, Sprite band, Color color,
        Vector2 anchor, Vector2 position, Vector2 size)
    {
        var halves = new Image[2];
        for (int i = 0; i < 2; i++)
        {
            Image image = UIKit.CreateImage(objectName, parent, band, color);
            UIKit.Place(image.rectTransform, anchor, position, size);
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Radial360;
            image.fillOrigin = (int)Image.Origin360.Bottom;
            image.fillClockwise = i == 0;
            image.fillAmount = 1f;
            halves[i] = image;
        }

        return halves;
    }

    // 가로로 긴 광택: 가운데 얇은 밝은 선과 둘레로 퍼지는 빛
    private static Color GlintPixel(float x, float y)
    {
        float core = Mathf.Clamp01(1f - Mathf.Abs(y) * 4.5f) * Mathf.Clamp01(1f - x * x);
        float haze = Mathf.Clamp01(1f - Mathf.Sqrt(x * x * 0.55f + y * y * 1.6f));
        return new Color(1f, 1f, 1f, Mathf.Clamp01(core + haze * haze * 0.5f));
    }

    // 띠 안의 액체 결: 띠를 따라 흐르는 옅은 물결과 크기가 제각각인 기포. 띠 밖은 투명하다 (회전해도 모양이 같은 둥근 그림)
    private static Color FlowPixel(float x, float y)
    {
        const float inner = 0.864f;
        const float outer = 0.965f;
        float r = Mathf.Sqrt(x * x + y * y);
        if (r < inner || r > outer)
        {
            return Color.clear;
        }

        if (_bubbles == null)
        {
            // 고정 시드: 그림이 매번 같다. (각도, 띠 안 깊이 0~1, 반지름)
            var random = new System.Random(7);
            _bubbles = new Vector3[FlowBubbleCount];
            for (int i = 0; i < _bubbles.Length; i++)
            {
                _bubbles[i] = new Vector3((float)random.NextDouble() * Mathf.PI * 2f, 0.2f + (float)random.NextDouble() * 0.6f,
                    0.007f + (float)random.NextDouble() * 0.011f);
            }
        }

        float depth = (r - inner) / (outer - inner);
        float edge = Mathf.Clamp01(Mathf.Min(depth, 1f - depth) * 6f);
        float theta = Mathf.Atan2(y, x);
        float ripple = 0.5f + 0.5f * Mathf.Sin(theta * 22f + depth * 9f);
        float alpha = ripple * ripple * 0.18f * edge;
        foreach (Vector3 bubble in _bubbles)
        {
            float br = inner + bubble.y * (outer - inner);
            float dx = x - Mathf.Cos(bubble.x) * br;
            float dy = y - Mathf.Sin(bubble.x) * br;
            float d = Mathf.Sqrt(dx * dx + dy * dy) / bubble.z;
            if (d < 1f)
            {
                // 테두리가 밝고 안이 옅은 기포
                alpha = Mathf.Max(alpha, Mathf.Lerp(0.35f, 1f, d * d) * (1f - Mathf.SmoothStep(0.8f, 1f, d)));
            }
        }

        return new Color(1f, 1f, 1f, alpha);
    }

    // 링 띠 중앙에서 밝아지고 띠 가장자리에서 사라진다.
    private static Color HaloPixel(float x, float y)
    {
        float distance = Mathf.Abs(Mathf.Sqrt(x * x + y * y) - BandRadiusRatio);
        float alpha = 1f - Mathf.SmoothStep(0f, 1f, distance / BandHalfWidthRatio);
        return new Color(1f, 1f, 1f, alpha);
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextRefreshTime)
        {
            return;
        }

        _nextRefreshTime = Time.unscaledTime + RefreshInterval;
        if (_resourceMode)
        {
            if (_resource == null || _orbFill == null || _orbGhost == null)
            {
                FindResourceOrb();
            }

            return;
        }

        if (_orbFill == null)
        {
            FindOrb();
        }

        var movement = PlayerMovement.FindControlled();
        GameObject controlled = movement != null ? movement.gameObject : null;
        if (controlled != _current)
        {
            _current = controlled;
            _health = controlled != null ? controlled.GetComponent<IHealth>() : null;
            if (_health != null)
            {
                _lastFill = -1f;   // 캐릭터가 바뀌면 연출 없이 새 체력으로 맞춘다
            }
        }
    }

    // 구슬이 그리는 채움과 잔상(UI_PlayerHealth)을 그대로 읽어서, 링이 구슬과 시차 없이 같은 값을 쓰게 한다
    private void FindOrb()
    {
        UI_PlayerHealth orb = FindFirstObjectByType<UI_PlayerHealth>();
        Transform area = orb != null ? orb.transform.Find("FillArea") : null;
        if (area == null)
        {
            return;
        }

        Transform fill = area.Find("Fill");
        Transform ghost = area.Find("Ghost");
        _orbFill = fill != null ? fill.GetComponent<Image>() : null;
        _orbGhost = ghost != null ? ghost.GetComponent<Image>() : null;
    }

    private void FindResourceOrb()
    {
        _resource = FindFirstObjectByType<UI_ResourceOrb>();
        _orbFill = _resource != null ? _resource.Fill : null;
        _orbGhost = _resource != null ? _resource.Ghost : null;
    }

    // 채움 색의 채도를 낮춰 회색 돌판과 어울리게 한다 (게이지라 색은 남긴다). 낮은 체력 경고색은 그대로 둔다
    private static Color Mute(Color c)
    {
        float gray = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
        return Color.Lerp(c, new Color(gray, gray, gray, c.a), RingMute) * RingDim;
    }

    // 자원 모드: 직업이 바뀌면 링의 색도 그 직업의 자원 색으로 바꾼다
    private void ApplyTint(Color tint)
    {
        if (tint == _tint)
        {
            return;
        }

        _tint = tint;
        _fillColor = Mute(tint);
        _flashColor = Color.Lerp(tint, Color.white, 0.45f);
        _markerColor = Color.Lerp(tint, Color.white, 0.3f);
        _dangerColor = tint;
        var ghost = Color.Lerp(tint, Color.white, 0.5f);
        ghost.a = 0.8f;
        _ghost[0].color = _ghost[1].color = ghost;
        _track.color = new Color(tint.r * 0.14f, tint.g * 0.14f, tint.b * 0.14f);
    }

    private void LateUpdate()
    {
        if (_resourceMode)
        {
            if (_resource == null || _orbFill == null)
            {
                return;
            }

            ApplyTint(_resource.RingColor);
        }
        else if (_health == null || (_health is Object unityObject && unityObject == null))
        {
            return;
        }

        float now = Time.unscaledTime;
        float ratio = _resourceMode ? _resource.Ratio : Ratio(_health);
        bool isLow = ratio > 0f && ratio < LowRatioThreshold;
        float fill = _orbFill != null ? _orbFill.fillAmount : ratio;
        float ghost = _orbGhost != null ? _orbGhost.fillAmount : fill;
        float effectFill = _resourceMode ? ratio : fill;
        if (_lastFill >= 0f && effectFill < _lastFill - 0.002f)
        {
            _flashUntil = now + HitFlashSeconds;
        }

        if (_lastFill >= 0f && effectFill > _lastFill + 0.002f)
        {
            _healUntil = now + HealGlowSeconds;
        }

        _lastFill = effectFill;
        Apply(_fill, fill);
        Apply(_ghost, ghost);

        float flash = Mathf.Clamp01((_flashUntil - now) / HitFlashSeconds);
        float low = isLow ? 0.5f + 0.5f * Mathf.Sin(now * LowPulseSpeed) : 0f;
        float breath = 0.5f + 0.5f * Mathf.Sin(now * IdleBreathSpeed);
        Color baseFillColor = _fillColor;
        Color baseMarkerColor = _markerColor;
        if (isLow)
        {
            baseFillColor = _resourceMode ? Color.Lerp(_fillColor, Color.white, 0.28f) : CriticalFillColor;
            baseMarkerColor = _resourceMode ? Color.Lerp(_markerColor, Color.white, 0.45f) : CriticalMarkerColor;
        }

        var fillColor = Color.Lerp(baseFillColor, _flashColor, Mathf.Max(flash, low * 0.6f, breath * 0.12f));
        _fill[0].color = _fill[1].color = fillColor;
        UpdateMarkers(fill, now, flash, low, baseMarkerColor);

        float heal = Mathf.Clamp01((_healUntil - now) / HealGlowSeconds);
        UpdateFlow(baseFillColor, heal);

        // 레이지: 30% 아래면 낮을수록 진하게 타오르고, 맞는 순간에도 잠깐 확 일어난다
        float rage = isLow ? Mathf.Lerp(0.55f, 1f, 1f - ratio / LowRatioThreshold) : 0f;
        Color rageColor = _resourceMode ? Color.Lerp(_fillColor, Color.white, 0.2f) : HealthRageColor;
        Color rageCore = _resourceMode ? Color.Lerp(_fillColor, Color.white, 0.6f) : HealthRageCoreColor;
        UpdateRage(now, Mathf.Max(rage, flash * 0.6f), rageColor, rageCore);
        Color recoveryGlow = _resourceMode ? _flashColor : HealGlowColor;
        Color halo = heal > 0f ? recoveryGlow : _dangerColor;
        float lowHalo = _resourceMode ? 0f : low * 0.5f;
        halo.a = heal > 0f ? heal * 0.4f : Mathf.Max(flash * 0.6f, lowHalo);
        _halo.color = halo;
    }

    // 구슬 액체 높이와 정확히 같게: 구슬 액체 수평선(구슬 중심 기준 높이 (2f-1) × 구슬 반높이)과 같은 높이 아래의 링 구간이 차 있다.
    // 아래(6시)에서 한쪽으로 acos(-높이)만큼 벌어진 호다. 구슬(반높이 82)이 링 띠(반지름 약 91)보다 작아서
    // 체력이 조금이라도 있으면 링 아래 26도쯤은 이미 차 있고, 위쪽 52도는 가득 찬 순간(f=1)에만 마저 찬다.
    private float HalfAngle(float ratio)
    {
        float f = Mathf.Clamp01(ratio);
        if (f <= 0f)
        {
            return 0f;
        }

        if (f >= 1f)
        {
            return Mathf.PI;
        }

        float angle = Mathf.Acos(-(2f * f - 1f) * OrbHalfHeightRatio);
        if (_resourceMode)
        {
            angle *= Mathf.Clamp01(f / ResourceEndTransition);
            angle = Mathf.Lerp(Mathf.PI, angle, Mathf.Clamp01((1f - f) / ResourceEndTransition));
        }

        return angle;
    }

    private void Apply(Image[] halves, float ratio)
    {
        halves[0].fillAmount = halves[1].fillAmount = HalfAngle(ratio) / (2f * Mathf.PI);
    }

    // 바깥 붉은 불과 안쪽 노란 불 두 겹. 돌리지 않고 제자리에서 흔들리며(좌우 살짝 기울기·위로 늘었다 줄기) 깜빡여 타오르는 느낌을 낸다
    private void UpdateRage(float now, float level, Color outer, Color core)
    {
        for (int i = 0; i < _rage.Length; i++)
        {
            float flicker = 0.8f + 0.2f * Mathf.Sin(now * (11f + i * 6f) + i * 2.1f) * Mathf.Sin(now * (6.3f + i * 3.1f));
            Color color = i == 0 ? outer : core;
            color.a = level * flicker * (i == 0 ? 0.9f : 0.85f);
            _rage[i].color = color;
            RectTransform rect = _rage[i].rectTransform;
            rect.localRotation = Quaternion.Euler(0f, 0f, RageSwayDegrees * Mathf.Sin(now * RageSwaySpeed * (i == 0 ? 1f : 1.7f) + i * 1.3f));
            float lick = Mathf.Sin(now * (8f + i * 5f) + i);
            rect.localScale = new Vector3(1f + 0.015f * lick, 1f + 0.035f * lick, 1f);
        }
    }

    // 카툰 불꽃: 링 띠 바깥 테두리에서 혀처럼 솟는 불길. 위쪽 불길이 길고, 옆 불길은 위로 휜다. 끝은 또렷하게 끊는다.
    // heightScale로 안쪽 불(짧게)을 만들고, seed로 불길 배치를 바꿔 두 겹이 겹치지 않게 한다
    private static Color RagePixel(float x, float y, float heightScale, float seed)
    {
        float r = Mathf.Sqrt(x * x + y * y);
        if (r < 0.0001f)
        {
            return Color.clear;
        }

        float up = y / r;   // 위쪽 1, 아래쪽 -1
        float lift = Mathf.Max(r - RageBandOuter, 0f);
        float theta = Mathf.Atan2(y, x) - Mathf.Sign(x) * lift * 3.2f;   // 바깥으로 갈수록 위로 휘게
        float tongue = Mathf.PerlinNoise(theta * 2.6f + seed + 10f, seed * 0.7f) * 0.6f
            + (0.5f + 0.5f * Mathf.Sin(theta * 11f + seed)) * 0.4f;
        tongue = Mathf.Pow(Mathf.Clamp01(tongue), 1.2f);
        float height = (0.05f + tongue * Mathf.Lerp(0.11f, 0.25f, Mathf.Clamp01(up * 0.5f + 0.5f))) * heightScale;
        float alpha;
        if (r >= RageBandOuter)
        {
            alpha = 1f - Mathf.SmoothStep(0.82f, 1f, lift / height);
        }
        else
        {
            // 띠 위의 열기: 바깥 테두리에서 안쪽으로 빠르게 옅어진다
            alpha = Mathf.Clamp01(1f - (RageBandOuter - r) / 0.07f) * 0.5f;
        }

        return new Color(1f, 1f, 1f, alpha);
    }

    // 띠 안 기포가 아래(6시)에서 양쪽으로 올라간다: 왼쪽 반은 시계 방향, 오른쪽 반은 반시계 방향으로 돈다.
    // 값이 늘어나는 동안(회복·자원 충전) 흐름이 빨라지고 밝아져 차오르는 느낌을 준다
    private void UpdateFlow(Color baseFillColor, float rise)
    {
        _flowAngle = (_flowAngle + Time.unscaledDeltaTime * FlowSpeed * (1f + rise * FlowRiseBoost)) % 360f;
        var color = Color.Lerp(baseFillColor, Color.white, 0.6f);
        color.a = FlowAlpha + rise * FlowRiseAlpha;
        for (int i = 0; i < 2; i++)
        {
            _flow[i].color = color;
            _flow[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? -_flowAngle : _flowAngle);
        }
    }

    // 채움의 양 끝: 액체 수평선이 링과 만나는 두 자리
    private void UpdateMarkers(float fill, float now, float flash, float low, Color baseMarkerColor)
    {
        float visible = Mathf.Clamp01(Mathf.Min(fill - 0.002f, 0.998f - fill) / MarkerEdgeFade);
        float breath = 0.7f + 0.3f * Mathf.Sin(now * (low > 0f ? LowPulseSpeed * 1.6f : 3f));
        float angle = HalfAngle(fill);
        var color = Color.Lerp(baseMarkerColor, _flashColor, flash * 0.6f);
        color.a = visible * Mathf.Clamp01(breath + flash);
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1f : 1f;
            _marker[i].rectTransform.anchoredPosition =
                _center + new Vector2(side * Mathf.Sin(angle), -Mathf.Cos(angle)) * _radius;
            _marker[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, 90f + side * angle * Mathf.Rad2Deg);
            _marker[i].color = color;
        }
    }

    private static float Ratio(IHealth health)
    {
        return health.Max > 0f ? Mathf.Clamp01(health.Current / health.Max) : 0f;
    }
}
