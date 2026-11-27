using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 미니맵 꾸밈 (HUD MiniMap 칸에 붙인다). 지도 가장자리를 어둡게 눌러 틀로 이어 주고, 틀을 장식 모서리가 있는 금속 틀로 바꾼다.
/// 지도·아이콘 로직은 MinimapView가 맡고 이 스크립트는 그림만 얹는다.
/// </summary>
public class UI_MinimapStyle : MonoBehaviour
{
    private static readonly Color Shade = new Color(0.03f, 0.024f, 0.02f, 1f);

    [Tooltip("틀 두께 배율. 클수록 얇다 (틀 그림 테두리 80 ÷ 배율 = 두께 px)")]
    [SerializeField] private float _frameMultiplier = 5.5f;
    [Tooltip("틀 그림에 곱하는 색. 밝은 청동을 HUD의 어두운 금속 톤에 맞춘다")]
    [SerializeField] private Color _frameTint = new Color(1f, 0.88f, 0.70f);

    private static Sprite _vignette;

    private void Awake()
    {
        Transform mask = transform.Find("Mask");
        if (mask != null)
        {
            // 가장자리 그림자: 지도(Mask 안)와 같이 잘리게 Mask 아래 맨 위에 둔다
            _vignette ??= UI_StarShine.DrawSprite(128, (x, y) =>
            {
                float edge = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y));
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 1f, edge));
                return new Color(Shade.r, Shade.g, Shade.b, a * 0.95f);
            });
            Image vignette = UIKit.CreateImage("Vignette", mask, _vignette, Color.white);
            vignette.raycastTarget = false;
            RectTransform rect = vignette.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        // 책과 같은 밝은 금속 틀(UIBookFrame, 9-slice 80)에 장식 모서리가 있다. 그림이 없으면 기존 틀을 그대로 둔다
        Sprite metal = Resources.Load<Sprite>("UIBookFrame");
        Transform frame = transform.Find("Frame");
        if (metal != null && frame != null && frame.TryGetComponent(out Image frameImage))
        {
            frameImage.sprite = metal;
            frameImage.type = Image.Type.Sliced;
            frameImage.fillCenter = false;
            frameImage.pixelsPerUnitMultiplier = _frameMultiplier;
            frameImage.color = _frameTint;
            frame.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.6f);
        }
    }
}
