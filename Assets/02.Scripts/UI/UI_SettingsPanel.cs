using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 설정 화면 (타이틀·일시정지에서 연다). 배경음악·효과음 소리 막대를 화면 공통 스타일(UITheme)로 만든다.
    /// 11/29 (송재현): 전체 소리 하나 → 배경음악·효과음 둘로 나누고, 화면 모드는 뺐다. 막대는 채움이 왼쪽 끝부터 손잡이까지 빈틈없이 차고,
    /// 10% 눈금이 새겨진 돌 홈 + 윗면이 밝은 붉은 채움 + 마름모 손잡이로 바꿨다.
    /// 값은 GameSettings가 저장·적용한다. 닫기 버튼이나 Esc로 닫는다. 배치·크기는 연출 값이다.
    /// </summary>
    public class UI_SettingsPanel : MonoBehaviour
    {
        // 연출 값 (기준 해상도 1920×1080)
        private const int SortingOrder = 110;   // 타이틀 위, 씬 전환 페이드 아래
        private const float DimAlpha = 0.93f;
        private static readonly Vector2 PanelSize = new Vector2(820f, 500f);
        private const float RowLabelX = -230f;
        private const float RowControlX = 110f;
        private const float SliderWidth = 360f;
        private const float SliderHeight = 16f;
        private const float HandleSize = 40f;   // 손잡이가 움직이는 칸 (막대 양 끝에서 이 절반만큼 안쪽까지)
        private const float KnobSize = 30f;     // 뼈 마디 손잡이 지름
        private const int TickCount = 4;        // 25·50·75%에만 옅은 눈금
        private const float TrackFrameMultiplier = 24f;   // 홈 둘레 돌 액자(HUD_PlateFrame 96 ÷ 24 = 4px)
        private static readonly Color TrackColor = new Color(0.07f, 0.06f, 0.055f, 1f);
        private static Sprite _knob;
        // 게임 중 Esc 메뉴와 같은 크기의 버튼 (판은 UIKit 공용 뼈 카드 판)
        private static readonly Vector2 ButtonSize = new Vector2(280f, 70f);
        private static readonly Color FillColor = new Color(0.95f, 0.76f, 0.36f);        // 버튼 호버·[F] 게이지와 같은 금색 (체력 빨강은 입력 막대와 안 맞는다)

        private CanvasGroup _group;
        private Slider _music;
        private Slider _sfx;
        private Text _musicValue;
        private Text _sfxValue;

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
            _music.SetValueWithoutNotify(GameSettings.MusicVolume);
            _sfx.SetValueWithoutNotify(GameSettings.SfxVolume);
            _musicValue.text = Percent(GameSettings.MusicVolume);
            _sfxValue.text = Percent(GameSettings.SfxVolume);
            _musicStep = Mathf.RoundToInt(GameSettings.MusicVolume * 20f);
            _sfxStep = Mathf.RoundToInt(GameSettings.SfxVolume * 20f);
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

        private void OnMusicChanged(float value)
        {
            GameSettings.MusicVolume = value;
            _musicValue.text = Percent(value);
            Tick(ref _musicStep, value);
        }

        private void OnSfxChanged(float value)
        {
            GameSettings.SfxVolume = value;
            _sfxValue.text = Percent(value);
            // 효과음 막대는 바뀐 크기로 눈금 소리가 나서 미리 듣기가 된다
            Tick(ref _sfxStep, value);
        }

        // 11/30: 막대가 5% 눈금을 넘을 때마다 딸깍. 일시정지 중에도 들리게 멈춤을 무시하는 UI 스피커로 낸다
        private int _musicStep = -1;
        private int _sfxStep = -1;

        private static void Tick(ref int lastStep, float value)
        {
            int step = Mathf.RoundToInt(value * 20f);
            if (step != lastStep && lastStep >= 0)
            {
                SoundManager.PlayPersistentUI(SoundId.UI_SliderTick);
            }

            lastStep = step;
        }

        private static string Percent(float value)
        {
            return Mathf.RoundToInt(value * 100f) + "%";
        }

        // ---------------------------------------------------------------- 화면 만들기

        private void Build()
        {
            UIThemeData theme = UIKit.Theme;
            UIKit.CreateCanvas("SettingsCanvas", transform, SortingOrder, out _group);
            Transform root = _group.transform;

            // 타이틀의 밝은 뼈 로고·해골 병사가 창 뒤에서 튀지 않게 공용 막(theme.Dim)보다 짙게 덮는다
            Image dim = UIKit.CreateImage("Dim", root, null, new Color(theme.Dim.r, theme.Dim.g, theme.Dim.b, DimAlpha));
            dim.raycastTarget = true;   // 뒤 화면 버튼을 누르지 않게 막는다
            UIKit.Stretch(dim.rectTransform);

            RectTransform box = UIKit.CreateFramedPanel("Frame", root, Vector2.zero, PanelSize).rectTransform;

            Text title = UIKit.CreateTitle("Title", box, "설정", theme.HeadingSize);
            UIKit.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 162f), new Vector2(PanelSize.x - 120f, 70f));

            // 배경음악·효과음 (11/29 송재현: 화면 모드는 뺐다)
            _music = CreateVolumeRow(box, "배경음악", 55f, OnMusicChanged, out _musicValue);
            _sfx = CreateVolumeRow(box, "효과음", -35f, OnSfxChanged, out _sfxValue);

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

        private static Slider CreateVolumeRow(RectTransform box, string label, float y, UnityEngine.Events.UnityAction<float> onChanged, out Text value)
        {
            UIThemeData theme = UIKit.Theme;
            CreateRowLabel(box, label, y);
            Slider slider = CreateSlider(box, new Vector2(RowControlX - 40f, y));
            slider.onValueChanged.AddListener(onChanged);
            value = UIKit.CreateText(label + "Value", box, "100%", theme.BodySize - 4, theme.Text, FontStyle.Bold);
            UIKit.Place(value.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(RowControlX + SliderWidth * 0.5f + 30f, y), new Vector2(110f, 44f));
            return slider;
        }

        // 돌에 판 홈(10% 눈금) + 윗면이 밝은 금색 채움 + 마름모 손잡이.
        // 채움은 막대 왼쪽 끝에서 손잡이 가운데까지 빈틈없이 찬다 (채움 칸을 손잡이 칸과 같게 두고, 채움을 왼쪽으로 손잡이 반만큼 늘린다)
        private static Slider CreateSlider(RectTransform box, Vector2 position)
        {
            var go = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(box, false);
            var rect = (RectTransform)go.transform;
            UIKit.Place(rect, new Vector2(0.5f, 0.5f), position, new Vector2(SliderWidth, HandleSize));

            // 홈: 어두운 바탕 + 스킬 칸과 같은 얇은 돌 액자 + 위쪽 안 그림자 (파인 홈처럼)
            Image track = UIKit.CreateImage("Track", rect, null, TrackColor);
            track.raycastTarget = true;   // 막대 아무 곳이나 눌러도 움직인다
            UIKit.Place(track.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(SliderWidth, SliderHeight));
            Image inset = UIKit.CreateImage("Inset", track.rectTransform, null, new Color(0f, 0f, 0f, 0.45f));
            UIKit.Place(inset.rectTransform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(SliderWidth, 4f));

            // 채움: 손잡이와 같은 칸에서, 왼쪽으로 손잡이 반만큼 늘려 막대 왼쪽 끝부터 찬다
            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(rect, false);
            var fillAreaRect = (RectTransform)fillArea.transform;
            // 손잡이가 홈 양 끝까지 가므로 채움 칸도 홈 전체 (0%면 빈 홈, 100%면 끝까지 꽉 찬다)
            UIKit.Place(fillAreaRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(SliderWidth, SliderHeight));
            // 채움: 미니맵 밑 진행 막대와 같은 질감(위 빛줄·아래로 짙어지는 명암·가로 결)의 금색
            Image fill = UIKit.CreateImage("Fill", fillAreaRect, UIKit.BarFill, FillColor);
            UIKit.Stretch(fill.rectTransform);
            fill.rectTransform.offsetMin = Vector2.zero;
            fill.rectTransform.offsetMax = Vector2.zero;

            // 홈 둘레 돌 액자는 채움 위에 얹어 끝이 깔끔하게 (속은 비운다)
            Sprite plate = Resources.Load<Sprite>("HUD_PlateFrame");
            if (plate != null)
            {
                Image frame = UIKit.CreateImage("Frame", rect, plate, Color.white);
                frame.type = Image.Type.Sliced;
                frame.fillCenter = false;
                frame.pixelsPerUnitMultiplier = TrackFrameMultiplier;
                UIKit.Place(frame.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(SliderWidth + 6f, SliderHeight + 6f));
            }

            // 10% 눈금 (채움 위에 새긴 홈, 50%는 길게)
            var ticks = new GameObject("Ticks", typeof(RectTransform));
            ticks.transform.SetParent(rect, false);
            var ticksRect = (RectTransform)ticks.transform;
            UIKit.Stretch(ticksRect);
            for (int i = 1; i < TickCount; i++)
            {
                Image tick = UIKit.CreateImage("Tick", ticksRect, null, new Color(0f, 0f, 0f, 0.35f));
                float x = -SliderWidth * 0.5f + SliderWidth * i / TickCount;
                UIKit.Place(tick.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(x, 0f), new Vector2(2f, SliderHeight - 6f));
            }

            // 손잡이: 마름모 (45도 돌린 네모) + 어두운 테두리 + 붉은 심
            var handleArea = new GameObject("HandleArea", typeof(RectTransform));
            handleArea.transform.SetParent(rect, false);
            var handleAreaRect = (RectTransform)handleArea.transform;
            UIKit.Stretch(handleAreaRect);
            handleAreaRect.offsetMin = Vector2.zero;   // 손잡이 가운데가 홈 양 끝까지 간다 (뼈 마디가 끝에 반쯤 걸친다)
            handleAreaRect.offsetMax = Vector2.zero;
            Image handle = UIKit.CreateImage("Handle", handleAreaRect, null, Color.clear);
            handle.raycastTarget = true;
            handle.rectTransform.sizeDelta = new Vector2(HandleSize, 0f);
            // 손잡이: 상아색 둥근 뼈 마디 (왼쪽 위가 밝은 명암, 짙은 테두리)
            _knob ??= UI_StarShine.DrawSprite(64, KnobPixel);
            Image knob = UIKit.CreateImage("Knob", handle.rectTransform, _knob, Color.white);
            UIKit.Place(knob.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(KnobSize, KnobSize));
            knob.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.6f);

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

        // 둥근 뼈 마디: 상아색, 왼쪽 위 밝은 빛, 가장자리 짙은 갈색 테
        private static Color KnobPixel(float x, float y)
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float light = Mathf.Clamp01(0.78f + (y - x) * 0.22f - r * 0.18f);
            float highlight = Mathf.Clamp01(1f - Mathf.Sqrt((x + 0.32f) * (x + 0.32f) + (y - 0.36f) * (y - 0.36f)) * 3.2f) * 0.25f;
            var bone = new Color(0.95f * light + highlight, 0.88f * light + highlight, 0.72f * light + highlight);
            bone = Color.Lerp(bone, new Color(0.33f, 0.24f, 0.15f), Mathf.Clamp01((r - 0.78f) * 9f));
            bone.a = Mathf.Clamp01((1f - r) * 30f);
            return bone;
        }
    }
}
