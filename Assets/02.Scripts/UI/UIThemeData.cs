using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 화면 공통 스타일 (11/23). 타이틀·직업 선택·결과·엔딩·설정처럼 코드로 만드는 화면이 같은 테두리·패널·글자색·전환 시간을 쓰게 한다.
    /// 기준은 직업 선택 화면의 돌 테두리 카드다. 값은 모두 연출 값이다.
    /// 에셋: 06.ScriptableObjects/UI/UITheme. 코드에서는 UITheme.Current로 읽는다 (없으면 같은 기본값).
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/UI Theme", fileName = "UITheme")]
    public class UIThemeData : ScriptableObject
    {
        [Header("그림")]
        [Tooltip("돌 테두리 (HUD_Frame_Box)")]
        public Sprite Frame;
        [Tooltip("테두리 안 어두운 판 (HUD_Panel_Dark)")]
        public Sprite Panel;
        [Tooltip("가는 고리 (HUD_RingThin). 연계 표시의 남은 시간 고리")]
        public Sprite Ring;
        [Tooltip("둥근 판 (HUD_Circle). 연계 표시 배경")]
        public Sprite Circle;

        [Header("글꼴")]
        [Tooltip("코드로 만드는 화면(타이틀·직업 선택·결과·컷신 안내·설정)의 글꼴. 비우면 Unity 기본 글꼴(LegacyRuntime)")]
        public Font Font;

        [Header("색")]
        public Color Text = new Color(0.93f, 0.9f, 0.82f);
        public Color SubText = new Color(0.68f, 0.65f, 0.6f);
        [Tooltip("강조 글자·마우스를 올린 테두리")]
        public Color Accent = new Color(1f, 0.82f, 0.45f);
        public Color FrameNormal = new Color(0.62f, 0.6f, 0.58f);
        [Tooltip("결과 화면 등 뒤를 가리는 막")]
        public Color Dim = new Color(0.03f, 0.03f, 0.05f, 0.8f);
        [Tooltip("3D 화면 위아래를 덮어 글자를 읽기 쉽게 하는 띠 (직업 선택 등)")]
        public Color Shade = new Color(0f, 0f, 0f, 0.55f);
        [Tooltip("제목 글자 테두리")]
        public Color TitleOutline = new Color(0f, 0f, 0f, 0.7f);
        [Tooltip("배경 그림이 없을 때 화면 바탕")]
        public Color Background = new Color(0.08f, 0.07f, 0.1f, 1f);
        [Tooltip("연계 표시: 지금 때리면 2명 연계")]
        public Color Combo2 = new Color(1f, 0.82f, 0.35f);
        [Tooltip("연계 표시: 지금 때리면 3명 연계")]
        public Color Combo3 = new Color(1f, 0.45f, 0.2f);
        [Tooltip("경험치 구슬 색")]
        public Color Exp = new Color(0.45f, 0.95f, 1f);

        [Header("글자 크기 (기준 해상도 1920×1080)")]
        public int TitleSize = 64;
        public int HeadingSize = 46;
        public int BodySize = 30;
        public int ButtonSize = 34;
        [Tooltip("안내·조작 힌트 같은 작은 글자")]
        public int SmallSize = 24;

        [Header("버튼")]
        public Vector2 ButtonSize2 = new Vector2(300f, 84f);
        [Tooltip("마우스를 올리면 커지는 배율")]
        public float HoverScale = 1.05f;

        [Header("전환")]
        [Tooltip("씬을 넘길 때 검게 가렸다가 걷히는 시간 (초, 실제 시간)")]
        public float FadeSeconds = 0.35f;
        [Tooltip("결과 화면이 나타나는 시간 (초, 실제 시간)")]
        public float PanelFadeSeconds = 0.5f;
        [Tooltip("레벨업 카드가 뜬 뒤 클릭을 받지 않는 시간 (초, 실제 시간). 공격하며 좌클릭을 연타하다 카드가 확인 없이 골라지는 것을 막는다")]
        public float LevelUpPickLockSeconds = 1f;

        [Header("인게임 HUD 톤 (결과 화면)")]
        [Tooltip("돌 테두리 (HUD_Frame_Stone). 미니맵 테두리와 같은 회색 돌")]
        public Sprite StoneFrame;
        [Tooltip("판 안쪽 돌결 (HUD_StonePanel). 스킬바 바탕과 같은 돌")]
        public Sprite StoneFill;
        [Tooltip("칸 테두리 (HUD_SlotFrame). 스킬 칸과 같은 테두리")]
        public Sprite SlotFrame;
        [Tooltip("돌 그림에 곱하는 색 (HUD와 같은 밝기)")]
        public Color StoneTint = new Color(0.76f, 0.76f, 0.76f);
        [Tooltip("칸 안쪽 어두운 바탕")]
        public Color SlotFill = new Color(0.05f, 0.04f, 0.04f, 0.92f);
        [Tooltip("게임 오버 제목·마우스를 올린 칸 테두리 (체력 구슬의 붉은색)")]
        public Color HudRed = new Color(0.86f, 0.2f, 0.14f);
    }
}
