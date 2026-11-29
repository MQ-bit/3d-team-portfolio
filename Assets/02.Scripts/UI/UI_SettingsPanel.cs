using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 설정 화면 (타이틀에서 연다). 전체 소리 막대와 화면 모드(전체 화면 / 창 모드) 버튼을 화면 공통 스타일(UITheme)로 만든다.
    /// 값은 GameSettings가 저장·적용한다. 닫기 버튼이나 Esc로 닫는다. 배치·크기는 연출 값이다.
    /// </summary>
    public class UI_SettingsPanel : MonoBehaviour
    {
        // 연출 값 (기준 해상도 1920×1080)
        private const int SortingOrder = 110;   // 타이틀 위, 씬 전환 페이드 아래
        private static readonly Vector2 PanelSize = new Vector2(820f, 500f);
        private const float RowLabelX = -230f;
        private const float RowControlX = 110f;
        private const float SliderWidth = 360f;
        private const float SliderHeight = 18f;
        private const float HandleSize = 40f;
        // 게임 중 Esc 메뉴와 같은 크기의 버튼, HUD 홈·체력 띠 색의 막대 (판은 UIKit 공용 뼈 카드 판)
        private static readonly Vector2 ButtonSize = new Vector2(280f, 70f);
        private static readonly Color TrackColor = new Color(0.05f, 0.04f, 0.04f, 1f);   // 스킬 칸 안쪽과 같은 어두운 홈
        private static readonly Color FillColor = new Color(0.95f, 0.76f, 0.36f);        // 버튼 호버·[F] 게이지와 같은 금색 (체력 빨강은 입력 막대와 안 맞는다)
        private static readonly Color StoneColor = new Color(0.73f, 0.69f, 0.71f);      // 레벨업 카드 돌 톤

        private CanvasGroup _group;
        private Slider _volume;
        private Text _volumeValue;
        private Text _screenModeLabel;

        /// <summary>열려 있으면 true. 뒤 화면이 키 입력을 무시할 때 쓴다.</summary>
        public bool IsOpen => _group != null && _group.gameObject.activeSelf;

        /// <summary>자기 캔버스를 가진 설정 화면을 만든다. 다른 캔버스 안에 넣으면 화면을 덮지 못하니 parent는 캔버스 밖(또는 null)으로 준다.</summary>
        public static UI_SettingsPanel Create(Transform parent)
        {
            var go = new GameObject("SettingsPanel");
            go.transform.SetParent(parent, false);
            UI_SettingsPanel panel = go.AddComponent<UI_SettingsPanel>();
            panel.Build();
            return panel;
        }

        public void Open()
        {
            _volume.SetValueWithoutNotify(GameSettings.MasterVolume);
            RefreshVolumeText(GameSettings.MasterVolume);
            RefreshScreenMode();
            _group.gameObject.SetActive(true);
        }

        public void Close()
        {
            GameSettings.Save();
            _group.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (IsOpen && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                Close();
            }
        }

        private void OnVolumeChanged(float value)
        {
            GameSettings.MasterVolume = value;
            RefreshVolumeText(value);
        }

        private void ToggleScreenMode()
        {
            GameSettings.Fullscreen = !GameSettings.Fullscreen;
            RefreshScreenMode();
        }

        private void RefreshVolumeText(float value)
        {
            _volumeValue.text = Mathf.RoundToInt(value * 100f) + "%";
        }

        private void RefreshScreenMode()
        {
            _screenModeLabel.text = GameSettings.Fullscreen ? "전체 화면" : "창 모드";
        }

        // ---------------------------------------------------------------- 화면 만들기

        private void Build()
        {
            UIThemeData theme = UIKit.Theme;
            UIKit.CreateCanvas("SettingsCanvas", transform, SortingOrder, out _group);
            Transform root = _group.transform;

            Image dim = UIKit.CreateImage("Dim", root, null, theme.Dim);
            dim.raycastTarget = true;   // 뒤 화면 버튼을 누르지 않게 막는다
            UIKit.Stretch(dim.rectTransform);

            RectTransform box = UIKit.CreateFramedPanel("Frame", root, Vector2.zero, PanelSize).rectTransform;

            Text title = UIKit.CreateTitle("Title", box, "설정", theme.HeadingSize);
            UIKit.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 162f), new Vector2(PanelSize.x - 120f, 70f));

            // 전체 소리
            CreateRowLabel(box, "전체 소리", 60f);
            _volume = CreateSlider(box, new Vector2(RowControlX - 40f, 60f));
            _volume.onValueChanged.AddListener(OnVolumeChanged);
            _volumeValue = UIKit.CreateText("VolumeValue", box, "100%", theme.BodySize - 4, theme.Text, FontStyle.Bold);
            UIKit.Place(_volumeValue.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(RowControlX + SliderWidth * 0.5f + 30f, 60f), new Vector2(110f, 44f));

            // 화면 모드: 누를 때마다 전체 화면 ↔ 창 모드
            CreateRowLabel(box, "화면 모드", -40f);
            Button screenMode = UIKit.CreateButton("ScreenMode", box, new Vector2(RowControlX, -40f), ToggleScreenMode);
            ((RectTransform)screenMode.transform).sizeDelta = ButtonSize;
            _screenModeLabel = screenMode.GetComponentInChildren<Text>();

            Button close = UIKit.CreateButton("닫기", box, new Vector2(0f, -150f), Close);
            ((RectTransform)close.transform).sizeDelta = ButtonSize;

            _group.gameObject.SetActive(false);
        }

        private static void CreateRowLabel(RectTransform box, string label, float y)
        {
            UIThemeData theme = UIKit.Theme;
            Text text = UIKit.CreateText("Label_" + label, box, label, theme.BodySize, theme.Text);
            text.alignment = TextAnchor.MiddleLeft;
            UIKit.Place(text.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(RowLabelX, y), new Vector2(220f, 44f));
        }

        // HUD 톤 가로 막대: 스킬 칸 같은 어두운 홈(돌 테두리) + 체력 띠의 붉은 채움 + 돌 손잡이
        private static Slider CreateSlider(RectTransform box, Vector2 position)
        {
            UIThemeData theme = UIKit.Theme;
            var go = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(box, false);
            var rect = (RectTransform)go.transform;
            UIKit.Place(rect, new Vector2(0.5f, 0.5f), position, new Vector2(SliderWidth, HandleSize));

            Image track = UIKit.CreateImage("Track", rect, null, TrackColor);
            track.raycastTarget = true;   // 막대 아무 곳이나 눌러도 움직인다
            UIKit.Place(track.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(SliderWidth, SliderHeight));
            Outline trackRim = track.gameObject.AddComponent<Outline>();
            trackRim.effectColor = StoneColor;
            trackRim.effectDistance = new Vector2(2f, -2f);

            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(rect, false);
            var fillAreaRect = (RectTransform)fillArea.transform;
            // 채움과 손잡이가 같은 폭(막대 전체)을 써서 채움 끝이 늘 손잡이 가운데에 온다 (손잡이는 양 끝에서 반쯤 밖으로 나간다)
            UIKit.Place(fillAreaRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(SliderWidth, SliderHeight));
            Image fill = UIKit.CreateImage("Fill", fillAreaRect, null, FillColor);
            UIKit.Stretch(fill.rectTransform);

            var handleArea = new GameObject("HandleArea", typeof(RectTransform));
            handleArea.transform.SetParent(rect, false);
            var handleAreaRect = (RectTransform)handleArea.transform;
            UIKit.Stretch(handleAreaRect);
            Image handle = UIKit.CreateImage("Handle", handleAreaRect, theme.Circle, StoneColor);
            handle.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.6f);
            handle.raycastTarget = true;
            handle.rectTransform.sizeDelta = new Vector2(HandleSize, 0f);

            Slider slider = go.GetComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.transition = Selectable.Transition.None;
            return slider;
        }
    }
}
