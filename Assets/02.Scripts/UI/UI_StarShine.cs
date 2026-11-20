using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// "지금 누르면 좋다" 표시: 영역 뒤에 노란 빛이 숨쉬듯 번지고, 둘레에 별빛이 반짝인다.
/// 동료 지시 힌트(UI_CommandHint)와 특성 구매 가능 표시(UI_TraitBar)가 같이 쓴다.
/// 빛은 owner의 맨 앞 형제, 별은 맨 뒤 형제로 만든다. 별·빛 스프라이트는 코드로 그린다 (따로 넣을 에셋 없음).
/// 켜고 끄는 조건은 쓰는 쪽이 정하고, 매 프레임 Tick(켜짐 여부)를 부른다.
/// </summary>
public sealed class UI_StarShine
{
    // ---- 연출 파라미터
    private const float FadeSeconds = 0.15f;
    private const int StarCount = 6;
    private const float GlowScale = 1.7f;
    private const float GlowPulseSpeed = 4f;
    public static readonly Color DefaultGlowColor = new(1f, 0.82f, 0.25f, 0.8f);
    private static readonly Color StarYellow = new(1f, 0.85f, 0.1f);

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

    private readonly RectTransform _area;
    private readonly Color _glowColor;
    private readonly RectTransform _glow;
    private readonly Image _glowImage;
    private readonly RectTransform _starRoot;
    private readonly Star[] _stars = new Star[StarCount];
    private float _intensity;

    /// <summary>area: 빛과 별을 두를 영역. owner 아래에 빛과 별을 만든다.</summary>
    public UI_StarShine(Transform owner, RectTransform area, Color glowColor)
    {
        _area = area;
        _glowColor = glowColor;
        EnsureSprites();

        _glowImage = CreateImage("ShineGlow", owner, _glowSprite);
        _glow = _glowImage.rectTransform;
        _glow.SetAsFirstSibling();

        _starRoot = CreateRect("ShineStars", owner);
        _starRoot.SetAsLastSibling();
        float half = area != null ? area.rect.width * 0.5f : 40f;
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

        SetVisible(false);
    }

    /// <summary>0~1. 켜짐·꺼짐 사이를 지나는 중이면 그 사이 값.</summary>
    public float Intensity => _intensity;

    /// <summary>매 프레임 부른다 (실제 시간 기준이라 게임이 멈춰도 움직인다).</summary>
    public void Tick(bool on)
    {
        _intensity = Mathf.MoveTowards(_intensity, on ? 1f : 0f, Time.unscaledDeltaTime / FadeSeconds);
        bool visible = _intensity > 0f;
        SetVisible(visible);
        if (visible)
        {
            Animate(Time.unscaledTime);
        }
    }

    /// <summary>바로 끈다 (페이드 없음).</summary>
    public void Hide()
    {
        _intensity = 0f;
        SetVisible(false);
    }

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
        Color glow = _glowColor;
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

    // ---------------------------------------------------------------- 공용 UI 도우미

    /// <summary>레이아웃 그룹에 끼어들지 않는 가운데 기준 RectTransform.</summary>
    public static RectTransform CreateRect(string objectName, Transform parent)
    {
        var go = new GameObject(objectName, typeof(RectTransform), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        go.GetComponent<LayoutElement>().ignoreLayout = true;
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        return rect;
    }

    /// <summary>클릭을 받지 않는 이미지.</summary>
    public static Image CreateImage(string objectName, Transform parent, Sprite sprite)
    {
        RectTransform rect = CreateRect(objectName, parent);
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    /// <summary>u, v (-1~1)마다 색을 정해 정사각형 스프라이트를 그린다. border를 주면 9-slice로 늘릴 수 있다.</summary>
    public static Sprite DrawSprite(int size, System.Func<float, float, Color> pixel, float border = 0f)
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
        var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                                   SpriteMeshType.FullRect, Vector4.one * border);
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    // ---------------------------------------------------------------- 스프라이트 (흰 심지 + 노란 번짐의 네 갈래 별, 둥근 빛)

    /// <summary>네 갈래 별 스프라이트 (공용).</summary>
    public static Sprite StarSprite
    {
        get
        {
            EnsureSprites();
            return _starSprite;
        }
    }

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
