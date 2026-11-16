using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD 피격 표시: 플레이어가 맞으면(PlayerHitFeedback.Hit) 화면 가장자리가 붉어졌다가 사라진다.
/// 가운데가 투명하고 가장자리로 갈수록 진해지는 텍스처를 시작할 때 한 번 만들어 화면 전체에 깐다.
/// 연달아 맞으면 다시 채운다. 실제 시간으로 사라진다 (슬로모션 중에도 같은 길이).
/// </summary>
[RequireComponent(typeof(RawImage))]
public class UI_HitVignette : MonoBehaviour
{
    private const int TextureSize = 64;

    [SerializeField] private Color _color = new Color(0.75f, 0.05f, 0.05f, 1f);
    [Tooltip("일반 피격 때 가장자리의 가장 진한 불투명도")]
    [SerializeField, Range(0f, 1f)] private float _lightAlpha = 0.5f;
    [Tooltip("특수 몬스터 스킬에 맞았을 때의 불투명도")]
    [SerializeField, Range(0f, 1f)] private float _heavyAlpha = 0.8f;
    [Tooltip("사라지는 데 걸리는 시간 (실제 시간 초)")]
    [SerializeField] private float _fadeSeconds = 0.4f;
    [Tooltip("화면 중심에서 이 비율까지는 투명하다 (0 = 중심, 1 = 화면 모서리)")]
    [SerializeField, Range(0f, 0.95f)] private float _clearRadius = 0.55f;

    private RawImage _image;
    private Texture2D _texture;
    private float _alpha;

    private void Awake()
    {
        _image = GetComponent<RawImage>();
        _image.raycastTarget = false;
        _texture = CreateTexture(_clearRadius);
        _image.texture = _texture;
        SetAlpha(0f);
    }

    private void OnEnable()
    {
        PlayerHitFeedback.Hit += OnHit;
    }

    private void OnDisable()
    {
        PlayerHitFeedback.Hit -= OnHit;
        SetAlpha(0f);
    }

    private void OnDestroy()
    {
        if (_texture != null)
        {
            Destroy(_texture);
        }
    }

    private void Update()
    {
        if (_alpha <= 0f)
        {
            return;
        }

        float step = _fadeSeconds > 0f ? Time.unscaledDeltaTime / _fadeSeconds : 1f;
        SetAlpha(Mathf.Max(0f, _alpha - step * Mathf.Max(_lightAlpha, _heavyAlpha)));
    }

    private void OnHit(bool heavy)
    {
        SetAlpha(Mathf.Max(_alpha, heavy ? _heavyAlpha : _lightAlpha));
    }

    private void SetAlpha(float alpha)
    {
        _alpha = alpha;
        Color color = _color;
        color.a = alpha;
        _image.color = color;
        _image.enabled = alpha > 0f;
    }

    // 흰색에 알파만 있는 텍스처: 중심에서 clearRadius까지 0, 화면 모서리에서 1
    private static Texture2D CreateTexture(float clearRadius)
    {
        var texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave,
        };

        var pixels = new Color32[TextureSize * TextureSize];
        float half = (TextureSize - 1) * 0.5f;
        float cornerDistance = Mathf.Sqrt(2f);
        for (int y = 0; y < TextureSize; y++)
        {
            for (int x = 0; x < TextureSize; x++)
            {
                float distance = new Vector2((x - half) / half, (y - half) / half).magnitude / cornerDistance;
                float edge = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(clearRadius, 1f, distance));
                pixels[y * TextureSize + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(edge * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }
}
