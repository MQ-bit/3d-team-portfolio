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

            Image frame = UIKit.CreateFramedPanel("Frame", root, Vector2.zero, PanelSize);
            RectTransform box = frame.rectTransform;

            Text title = UIKit.CreateTitle("Title", box, "설정", theme.HeadingSize + 6);
            UIKit.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 180f), new Vector2(PanelSize.x - 60f, 70f));
            Image divider = UIKit.CreateDivider(box, PanelSize.x * 0.6f, 0.4f);
            UIKit.Place(divider.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 135f), divider.rectTransform.sizeDelta);

            // 전체 소리
            CreateRowLabel(box, "전체 소리", 60f);
            _volume = CreateSlider(box, new Vector2(RowControlX - 40f, 60f));
            _volume.onValueChanged.AddListener(OnVolumeChanged);
            _volumeValue = UIKit.CreateText("VolumeValue", box, "100%", theme.BodySize - 4, theme.Text, FontStyle.Bold);
            UIKit.Place(_volumeValue.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(RowControlX + SliderWidth * 0.5f + 30f, 60f), new Vector2(110f, 44f));

            // 화면 모드: 누를 때마다 전체 화면 ↔ 창 모드
            CreateRowLabel(box, "화면 모드", -40f);
            Button screenMode = UIKit.CreateButton("ScreenMode", box, new Vector2(RowControlX, -40f), ToggleScreenMode);
            _screenModeLabel = screenMode.GetComponentInChildren<Text>();

            UIKit.CreateButton("닫기", box, new Vector2(0f, -170f), Close);

            _group.gameObject.SetActive(false);
        }

        private static void CreateRowLabel(RectTransform box, string label, float y)
        {
            UIThemeData theme = UIKit.Theme;
            Text text = UIKit.CreateText("Label_" + label, box, label, theme.BodySize, theme.Text);
            text.alignment = TextAnchor.MiddleLeft;
            UIKit.Place(text.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(RowLabelX, y), new Vector2(220f, 44f));
        }

        // HUD 톤 가로 막대: 스킬 칸 같은 어두운 홈 + 체력 구슬의 붉은 채움 + 둥근 손잡이
        private static Slider CreateSlider(RectTransform box, Vector2 position)
        {
            UIThemeData theme = UIKit.Theme;
            var go = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(box, false);
            var rect = (RectTransform)go.transform;
            UIKit.Place(rect, new Vector2(0.5f, 0.5f), position, new Vector2(SliderWidth, HandleSize));

            Image track = UIKit.CreateImage("Track", rect, null, theme.SlotFill);
            track.raycastTarget = true;   // 막대 아무 곳이나 눌러도 움직인다
            UIKit.Place(track.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(SliderWidth, SliderHeight));
            track.gameObject.AddComponent<Outline>().effectColor = new Color(theme.StoneTint.r, theme.StoneTint.g, theme.StoneTint.b, 0.45f);

            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(rect, false);
            var fillAreaRect = (RectTransform)fillArea.transform;
            // 채움 끝이 손잡이 가운데와 맞도록 손잡이가 움직이는 폭과 같게 둔다
            UIKit.Place(fillAreaRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(SliderWidth - HandleSize, SliderHeight));
            Image fill = UIKit.CreateImage("Fill", fillAreaRect, null, theme.HudRed);   // 체력 구슬의 붉은색
            UIKit.Stretch(fill.rectTransform);

            var handleArea = new GameObject("HandleArea", typeof(RectTransform));
            handleArea.transform.SetParent(rect, false);
            var handleAreaRect = (RectTransform)handleArea.transform;
            UIKit.Stretch(handleAreaRect);
            handleAreaRect.offsetMin = new Vector2(HandleSize * 0.5f, 0f);
            handleAreaRect.offsetMax = new Vector2(-HandleSize * 0.5f, 0f);
            Image handle = UIKit.CreateImage("Handle", handleAreaRect, theme.Circle, theme.Text);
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
