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
    private const string BoneFrameName = "TitleMenuFrame";   // 04.Art/UI/Title/Resources
    private const float BoneFrameMultiplier = 4.5f;          // 9-slice 96 → 약 21px 두께 (얇게, 모서리 뼈는 보이게)
    private static readonly Vector2 MinimapSize = new Vector2(300f, 210f);   // 프리팹 250×175의 1.2배. EscapeHoldout.TrackerPosition이 이 아래에 붙는다
    private const string BoneBarName = "TitleMenuDivider";   // 아래 테두리 가로 뼈 (04.Art/UI/Title/Resources)
    private const float BoneBarWidth = 1.08f;                // 미니맵 폭 대비 (양 끝 관절이 테두리 밖으로 살짝 나오게)
    private const float BoneBarHeight = 26f;
    private const float BoneBarLift = 7f;                    // 아래 테두리 돌 띠 가운데 줄에 얹히게

    [Tooltip("틀 두께 배율. 클수록 얇다 (틀 그림 테두리 80 ÷ 배율 = 두께 px)")]
    [SerializeField] private float _frameMultiplier = 5.5f;
    [Tooltip("틀 그림에 곱하는 색. 밝은 청동을 HUD의 어두운 금속 톤에 맞춘다")]
    [SerializeField] private Color _frameTint = new Color(1f, 0.88f, 0.70f);

    private static Sprite _vignette;

    private void Awake()
    {
        // 미니맵 칸을 키운다 (HUD 프리팹은 250×175 그대로 두고 실행할 때). 지도·아이콘은 MinimapView가 칸 크기를 매번 읽어 따라온다
        ((RectTransform)transform).sizeDelta = MinimapSize;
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
        // 뼈 프레임(시작 화면 메뉴 판과 같은 로우폴리 돌 테두리 + 모서리 뼈, 9-slice 96)이 있으면 그것을 쓴다
        Sprite bone = Resources.Load<Sprite>(BoneFrameName);
        Transform frame = transform.Find("Frame");
        if (bone != null && frame != null && frame.TryGetComponent(out Image boneImage))
        {
            boneImage.sprite = bone;
            boneImage.type = Image.Type.Sliced;
            boneImage.fillCenter = false;
            boneImage.pixelsPerUnitMultiplier = BoneFrameMultiplier;
            boneImage.color = Color.white;
            boneImage.material = null;   // 기존 테두리의 흑백 재질(HUD_FrameGrayscale)을 빼야 모서리 뼈가 상아색으로 보인다
            frame.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.6f);

            // 레벨업 뼈 카드의 이름 띠처럼 아래 테두리를 가로지르는 상아색 뼈 한 줄 (테두리 위에 얹는다)
            Sprite boneBar = Resources.Load<Sprite>(BoneBarName);
            if (boneBar != null)
            {
                Image bar = UIKit.CreateImage("BoneBar", transform, boneBar, Color.white);
                bar.raycastTarget = false;
                bar.preserveAspect = true;
                RectTransform barRect = bar.rectTransform;
                barRect.anchorMin = barRect.anchorMax = new Vector2(0.5f, 0f);
                barRect.pivot = new Vector2(0.5f, 0.5f);
                barRect.anchoredPosition = new Vector2(0f, BoneBarLift);
                barRect.sizeDelta = new Vector2(((RectTransform)transform).rect.width * BoneBarWidth, BoneBarHeight);
                bar.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.6f);
            }

            return;
        }

        Sprite metal = Resources.Load<Sprite>("UIBookFrame");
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
