using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 동료 스킬 지시 타이밍 힌트. 파티 칸의 동료에게 지금 지시하면 좋을 때 초상화 뒤에 빛이 번지고 둘레에 별빛이 반짝인다.
/// 조건: 동료 스킬(ClassStatsData.CompanionSkillSlot)의 쿨타임이 끝났고, 스킬 범위 안에 적이 GameFeelData.CommandHintEnemyCount 이상 모였다.
/// 조건이 사라지거나, 지시를 받아 동료가 자리를 잡기 시작하면(CompanionSkillUser.IsSettingUp) 멈춘다.
/// UI_Party가 칸마다 붙이고 Bind로 그 칸의 동료를 넘긴다. 별·빛 스프라이트는 코드로 그린다 (따로 넣을 에셋 없음).
/// </summary>
public class UI_CommandHint : MonoBehaviour
{
    // 범위 반경을 SkillData에서 찾을 때 보는 이름. CompanionSkillUser.AreaKeys와 같게 둔다 (재설계로 스킬마다 이름이 다르다)
    private static readonly string[] AreaKeys = { Stat.Radius, "SplitRadius", "PullRadius", "MaxRadius" };

    // ---- 연출 파라미터
    private const float CheckInterval = 0.25f;
    private const float FadeSeconds = 0.15f;
    private const int StarCount = 6;
    private const float GlowScale = 1.7f;
    private const float GlowPulseSpeed = 4f;
    private static readonly Color GlowColor = new(1f, 0.82f, 0.25f, 0.8f);

    private struct Star
    {
        public RectTransform Rect;
        public Image Image;
        public float Period;
        public float Phase;
        public float Size;
        public float LastT;
    }

    private static Sprite _starSprite;
    private static Sprite _glowSprite;

    private GameConfig _config;
    private RectTransform _area;
    private RectTransform _glow;
    private Image _glowImage;
    private RectTransform _starRoot;
    private readonly Star[] _stars = new Star[StarCount];

    private GameObject _companion;
    private ClassStatsData _stats;
    private ISkillCaster _caster;
    private ICommandable _commandable;
    private CompanionSkillUser _skillUser;

    private bool _shine;
    private float _intensity;
    private float _nextCheckTime;

    /// <summary>area: 빛과 별을 두를 영역(체력 링이나 초상화).</summary>
    public void Init(GameConfig config, RectTransform area)
    {
        _config = config;
        _area = area;
        BuildVisuals();
        SetVisible(false);
    }

    /// <summary>이 칸에 보여 주는 동료. 없으면 null.</summary>
    public void Bind(GameObject companion, ClassType classType)
    {
        if (_companion == companion)
        {
            return;
        }

        _companion = companion;
        _stats = companion != null && _config != null ? _config.GetClass(classType) : null;
        _caster = null;
        _commandable = null;
        _skillUser = null;
        if (companion != null)
        {
            companion.TryGetComponent(out _caster);
            companion.TryGetComponent(out _commandable);
            companion.TryGetComponent(out _skillUser);
        }

        _shine = false;
        _nextCheckTime = 0f;
    }

    private void OnDisable()
    {
        _shine = false;
        _intensity = 0f;
        SetVisible(false);
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        if (now >= _nextCheckTime)
        {
            _nextCheckTime = now + CheckInterval;
            _shine = ShouldShine();
        }

        float target = _shine ? 1f : 0f;
        _intensity = Mathf.MoveTowards(_intensity, target, Time.unscaledDeltaTime / FadeSeconds);
        bool visible = _intensity > 0f;
        SetVisible(visible);
        if (visible)
        {
            Animate(now);
        }
    }

    // ---------------------------------------------------------------- 조건

    private bool ShouldShine()
    {
        if (_companion == null || _stats == null || _caster == null || _config == null || _config.GameFeel == null)
        {
            return false;
        }

        if (_commandable != null && !_commandable.IsAvailable)
        {
            return false;
        }

        // 지시를 받아 자리를 잡는 중이면 이미 지시한 것이다
        if (_skillUser != null && _skillUser.IsSettingUp)
        {
            return false;
        }

        SkillSlot slot = _stats.CompanionSkillSlot;
        if (!_caster.CanCast(slot))
        {
            return false;
        }

        SkillData skill = _stats.GetSkill(slot);
        return CountBestCrowd(skill) >= _config.GameFeel.CommandHintEnemyCount;
    }

    // 동료 사거리 안의 적을 중심 후보로, 스킬 반경 안에 적이 가장 많이 모인 수. 사거리가 없는 스킬(광폭화)은 자기 둘레만 센다.
    // shortcut: 직사각형·직선 범위도 원으로 어림한다 (CompanionSkillUser.FindCrowd와 같은 방식). 적은 동시 25마리 안팎이다.
    private int CountBestCrowd(SkillData skill)
    {
        float range = skill != null ? skill.Get(Stat.Range, 1) : 0f;
        float radius = AreaRadius(skill);
        Vector3 from = _companion.transform.position;
        if (range <= 0f)
        {
            return CombatRegistry.CountNear(from, radius);
        }

        int best = 0;
        float rangeSqr = range * range;
        foreach (ICompanionThreat threat in CombatRegistry.Threats)
        {
            if (!CombatRegistry.IsAlive(threat))
            {
                continue;
            }

            Vector3 position = threat.PingTransform.position;
            if (CombatRegistry.FlatSqr(position - from) > rangeSqr)
            {
                continue;
            }

            best = Mathf.Max(best, CombatRegistry.CountNear(position, radius));
        }

        return best;
    }

    private float AreaRadius(SkillData skill)
    {
        if (skill != null)
        {
            foreach (string key in AreaKeys)
            {
                float value = skill.Get(key, 1);
                if (value > 0f)
                {
                    return value;
                }
            }
        }

        return _config.Companion != null ? _config.Companion.CrowdRadius : 0f;
    }

    // ---------------------------------------------------------------- 연출

    private void Animate(float now)
    {
        if (_area != null)
        {
            _glow.position = _area.position;
            _starRoot.position = _area.position;
            Vector2 size = _area.rect.size;
            _glow.sizeDelta = size * GlowScale;
            _starRoot.sizeDelta = size;
        }

        // 빛: 숨쉬듯 밝아졌다 어두워진다
        float pulse = 0.65f + 0.35f * Mathf.Sin(now * GlowPulseSpeed);
        Color glow = GlowColor;
        glow.a *= pulse * _intensity;
        _glowImage.color = glow;

        // 별: 각자 다른 주기로 커지며 밝아졌다가 사라지고, 사라질 때마다 둘레의 다른 자리에서 다시 반짝인다
        float half = _starRoot.rect.width * 0.5f;
        for (int i = 0; i < _stars.Length; i++)
        {
            ref Star star = ref _stars[i];
            float t = Mathf.Repeat(now / star.Period + star.Phase, 1f);
            if (t < star.LastT)
            {
                PlaceStar(ref star, half);
            }

            star.LastT = t;
            float bright = Mathf.Sin(t * Mathf.PI);
            bright *= bright;
            star.Rect.localScale = Vector3.one * (0.3f + 0.7f * bright);
            star.Rect.localRotation = Quaternion.Euler(0f, 0f, (t - 0.5f) * 30f);
            star.Image.color = new Color(1f, 1f, 1f, bright * _intensity);
        }
    }

    private static void PlaceStar(ref Star star, float half)
    {
        float angle = Random.Range(0f, Mathf.PI * 2f);
        float distance = half * Random.Range(0.75f, 1.15f);
        star.Rect.anchoredPosition = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
        star.Rect.sizeDelta = Vector2.one * (half * star.Size);
    }

    private void SetVisible(bool visible)
    {
        if (_glow != null && _glow.gameObject.activeSelf != visible)
        {
            _glow.gameObject.SetActive(visible);
        }

        if (_starRoot != null && _starRoot.gameObject.activeSelf != visible)
        {
            _starRoot.gameObject.SetActive(visible);
        }
    }

    private void BuildVisuals()
    {
        EnsureSprites();

        // 빛은 초상화 뒤(칸의 맨 앞 형제), 별은 초상화 위(맨 뒤 형제)에 둔다
        _glowImage = CreateImage("CommandHintGlow", transform, _glowSprite);
        _glow = _glowImage.rectTransform;
        _glow.SetAsFirstSibling();

        _starRoot = CreateRect("CommandHintStars", transform);
        _starRoot.SetAsLastSibling();
        float half = _area != null ? _area.rect.width * 0.5f : 40f;
        for (int i = 0; i < StarCount; i++)
        {
            Image image = CreateImage("Star", _starRoot, _starSprite);
            var star = new Star
            {
                Rect = image.rectTransform,
                Image = image,
                Period = Random.Range(0.7f, 1.2f),
                Phase = (float)i / StarCount,
                Size = i % 3 == 0 ? 0.55f : 0.35f,
            };
            PlaceStar(ref star, half);
            _stars[i] = star;
        }
    }

    private static RectTransform CreateRect(string objectName, Transform parent)
    {
        var go = new GameObject(objectName, typeof(RectTransform), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        // 칸에 레이아웃 그룹이 있어도 끼어들지 않게 한다
        go.GetComponent<LayoutElement>().ignoreLayout = true;
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        return rect;
    }

    private static Image CreateImage(string objectName, Transform parent, Sprite sprite)
    {
        RectTransform rect = CreateRect(objectName, parent);
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    // ---------------------------------------------------------------- 스프라이트 (흰 심지 + 노란 번짐의 네 갈래 별, 둥근 빛)

    private static void EnsureSprites()
    {
        if (_starSprite == null)
        {
            _starSprite = DrawSprite(64, StarPixel);
        }

        if (_glowSprite == null)
        {
            _glowSprite = DrawSprite(64, GlowPixel);
        }
    }

    private static Sprite DrawSprite(int size, System.Func<float, float, Color> pixel)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave,
        };
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                pixels[y * size + x] = pixel(u, v);
            }
        }

        texture.SetPixels(pixels);
        texture.Apply();
        var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    private static readonly Color StarYellow = new(1f, 0.85f, 0.1f);

    private static Color StarPixel(float u, float v)
    {
        // |u|^0.5 + |v|^0.5 <= 1 은 끝이 뾰족한 네 갈래 별 모양이다
        float star = Mathf.Sqrt(Mathf.Abs(u)) + Mathf.Sqrt(Mathf.Abs(v));
        float core = Mathf.Clamp01((0.85f - star) * 6f);
        float r = Mathf.Sqrt(u * u + v * v);
        float halo = Mathf.Clamp01(1f - star) * 0.9f + Mathf.Exp(-r * r * 9f) * 0.5f;
        float alpha = Mathf.Clamp01(Mathf.Max(core, halo));
        var color = Color.Lerp(StarYellow, Color.white, core);
        color.a = alpha;
        return color;
    }

    private static Color GlowPixel(float u, float v)
    {
        float r = Mathf.Clamp01(Mathf.Sqrt(u * u + v * v));
        float a = 1f - r;
        return new Color(1f, 1f, 1f, a * a);
    }
}
