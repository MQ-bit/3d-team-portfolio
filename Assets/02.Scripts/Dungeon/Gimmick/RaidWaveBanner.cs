using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 습격 방 무리 알림 (11/26 송재현). 무리가 올 때마다 화면 위쪽 가운데에 "습격! 1 / 3"을 크게 띄웠다가 사라진다.
    /// 11/27: 습격이 이어지는 동안은 화면 맨 위에 진행 막대를 계속 띄운다. 막대는 무리 수만큼 칸으로 나뉘고 무리를 하나 막을 때마다
    /// 한 칸(3무리면 1/3)씩 찬다 (SetStatus, 끝나면 Hide).
    /// 11/29: 지금 막고 있는 무리의 칸(1/3 무리면 첫 칸)이 붉게 맥박 치며 깜빡여, 빈 막대여도 그 구간을 진행 중인 것이 보이게 한다.
    /// 처음 쓸 때 스스로 화면 덮개 캔버스를 만든다 (HUD 프리팹을 고치지 않는다). 실제 시간으로 움직인다. 값은 모두 연출 값.
    /// </summary>
    public sealed class RaidWaveBanner : MonoBehaviour
    {
        private const int SortingOrder = 30;
        private const float FadeInSeconds = 0.2f;          // 크게 나타나 제 크기로 쿡 내려앉는 시간 (탈출 카운트다운 마지막 10초와 같은 말씨)
        private const float HoldSeconds = 2.2f;           // 습격 글자 혼자 → 무리 글자 순서로 보여 주느라 조금 길게
        private const float FadeOutSeconds = 0.6f;
        private const float StampScale = 1.45f;
        private const float FinalStampScale = 1.7f;        // 마지막 습격은 한 단계 세게
        private const float ShakeSeconds = 0.3f;           // 내려앉은 뒤 좌우 떨림
        private const float ShakePx = 4f;
        private const float FinalShakePx = 9f;
        private const float ShakeSpeed = 70f;
        private const float StatusFadeSpeed = 6f;
        private const float BarFillSpeed = 0.6f;       // 잡을 때마다 조금씩 차오르는 속도 (초당 막대 비율, 한 칸 1/3을 약 0.5초에)
        private const float HideDelaySeconds = 1.6f;   // 마지막 무리를 막은 뒤 미니맵 밑에서 다 찬 막대를 잠깐 보여 주고 흐려진다
        // 무리를 하나 막을 때마다 막대가 다시 가운데로 불려 와 잠깐 보였다가 미니맵 밑으로 돌아간다
        private const float RecallInSeconds = 0.35f;
        private const float RecallHoldSeconds = 1.4f;
        private const float RecallOutSeconds = 0.45f;
        private const float FlashSeconds = 0.5f;           // 무리를 막아 새로 찬 칸이 잠깐 밝게 빛난다
        private const float CurrentPulseSpeed = 5f;
        private const float CurrentMinAlpha = 0.03f;   // 지금 칸은 옅은 흰 빛으로만 숨 쉰다 (진하게 칠하면 이미 찬 것처럼 보인다)
        private const float CurrentMaxAlpha = 0.14f;
        private static readonly Vector2 BarSize = new Vector2(520f, 22f);
        // 진행 막대 자리 (탈출 카운트다운과 같은 말씨): 습격이 시작되면 화면 가운데(습격 알림 밑)에 크게 뜨고,
        // 알림이 끝나면 줄어들며 미니맵 밑(탈출 카운트다운 자리 아래 칸)으로 옮겨 가 그 자리에서 차오른다
        private static readonly Vector2 DockCenter = new Vector2(0f, -300f);        // 위 가운데 기준, 무리 글자(-240) 밑
        private const float DockSideRight = 20f;                                     // 미니맵과 같은 오른쪽 여백
        // 미니맵 밑 자리는 UI_SideStack이 정한다: 먼저 뜬 줄(탈출 카운트다운 등)이 있으면 그 아래, 없으면 첫 칸
        private const float DockSideScale = 0.56f;                                   // 막대 520 → 약 290 (미니맵 폭 300 안)
        private const float DockDelaySeconds = 2.6f;                                 // 시작 알림이 떠 있는 동안은 가운데에
        private const float DockMoveSeconds = 0.45f;
        private const int DockLabelSize = 32;   // 미니맵 밑에서 0.56배 → 약 18 (탈출 카운트다운 글자와 같은 크기)
        private const float BarBorder = 4f;                // 틀 안쪽으로 막대를 들이는 양 (틀은 막대 크기 안에 그려 위 특수 몬스터 체력 바와 겹치지 않는다)
        private static readonly Vector2 JointSize = new Vector2(14f, 34f);   // 무리 경계 뼈 마디 (막대 높이 22보다 위아래로 6씩 나온다)
        private static Sprite _jointSprite;
        private const float FrameMultiplier = 20f;         // 돌 액자(9-slice 96) 두께 배율: 96 ÷ 20 ≈ 5px (스킬 칸 테두리와 같은 결)
        private static readonly Color FrameTint = Color.white;
        private static readonly Color BarBackColor = new Color(0.06f, 0.05f, 0.045f, 0.95f);
        private static readonly Color FlashColor = new Color(1f, 0.9f, 0.75f, 0.85f);
        private static readonly Color ShadeColor = new Color(0f, 0f, 0f, 0.45f);
        private const float FinalShadeAlpha = 0.68f;
        // 빨강: 원색 대신 HUD 빨강을 뼈색 쪽으로 조금 눌러 쓴다. 마지막 습격은 더 짙게
        private const float RedBlend = 0.75f;
        private const float FinalRedBlend = 0.95f;
        private static readonly Color WaveMidColor = new Color(1f, 0.55f, 0.22f);   // 중간 무리 주황
        private static readonly Vector2 TitlePosition = new Vector2(0f, -170f);
        private const float TitleWordHeight = 120f;       // 제목 뼈 글자 그림 높이 (글자 72px 자리, 아래 무리 글자와 겹치지 않게)

        private static RaidWaveBanner _instance;

        private CanvasGroup _group;
        private Text _title;
        private Image _titleArt;   // 제목 뼈 글자 그림 (Resources/Word_Raid_EN·Word_RaidFinal_EN, 영어 RAID!·FINAL RAID!). 없으면 한글 글자
        private Text _sub;
        private CanvasGroup _titleFade;
        private CanvasGroup _subFade;
        private Image _shade;
        private Image _flash;
        private float _flashAt = float.NegativeInfinity;
        private bool _final;
        private CanvasGroup _statusGroup;
        private RectTransform _dock;   // 막대 + 습격 글자 묶음 (가운데 → 미니맵 밑으로 옮긴다)
        private Text _dockLabel;
        private float _statusStartedAt;
        private float _recallAt = float.NegativeInfinity;
        private float _sideTop = UI_SideStack.Top;
        private const float SideSlideSpeed = 10f;
        // 미니맵 밑 표시는 탈출 카운트다운(EscapeHoldout 미니맵 밑 표시)과 같은 꼴·톤: 왼쪽 문구, 오른쪽 큰 숫자, 맨 아래 가는 청동 막대
        private static readonly Vector2 TrackerSize = new Vector2(300f, 46f);
        private const int TrackerLabelSize = 18;
        private const int TrackerCountSize = 26;
        private const float TrackerBarHeight = UI_SideStack.BarHeight;   // 탈출 카운트다운 막대와 같은 두께
        private static Color TrackerBone => UIKit.Theme.Text;   // 탈출 카운트다운과 같은 글자색
        private static readonly Color TrackerBronze = new Color(0.78f, 0.6f, 0.38f);
        private static readonly Color TrackerBarBack = new Color(0.12f, 0.1f, 0.08f, 1f);
        private static readonly Color TrackerShade = new Color(0f, 0f, 0f, 0.5f);
        private static float DockedHeight => TrackerSize.y;
        private const float TrackerCenterScale = 1.7f;   // 가운데에서는 미니맵 밑 표시를 이만큼 키워 보여 준다 (같은 꼴로)
        private RectTransform _tracker;
        private CanvasGroup _trackerGroup;
        private CanvasGroup _dockGroup;
        private Text _trackerCount;
        private RectTransform _trackerFill;
        private RectTransform _trackerBar;
        private Text _trackerLabel;
        private Image _trackerFillImage;
        private static Vector2 TrackerNotchSize => UI_SideStack.NotchSize;
        private RectTransform _barInner;
        private RectTransform _barFill;
        private Image _barFillImage;
        private readonly System.Collections.Generic.List<Image> _dividers = new System.Collections.Generic.List<Image>();
        private bool _statusOn;
        private float _hideAt = float.PositiveInfinity;
        private int _statusTotal = -1;
        private float _targetFill;
        private float _fill;
        private float _shownAt = float.NegativeInfinity;
        private Image _current;
        private int _cleared;

        /// <summary>무리 알림을 띄운다. wave는 1부터.</summary>
        public static void Show(int wave, int total)
        {
            EnsureInstance();
            RaidWaveBanner banner = _instance;
            banner._final = wave == total;
            UIKit.SetWord(banner._title, banner._titleArt, banner._final ? "RaidFinal_EN" : "Raid_EN", banner._final ? "마지막 습격!" : "습격!");
            // 진행도에 따라 글자색이 달라진다: 첫 무리 금색 → 중간 주황 → 마지막 짙은 빨강 (점점 위급해진다)
            Color tone = WaveColor(wave, total);
            banner._title.color = tone;   // 뼈 글자 그림이 없을 때 쓰는 글자
            banner._sub.text = string.Empty;   // 작은 글자는 진행 막대 위 글자("습격 무리 n / m") 하나만 쓴다: 막대와 함께 미니맵 밑으로 옮겨 간다
            banner._sub.color = tone;
            banner._shade.color = new Color(ShadeColor.r, ShadeColor.g, ShadeColor.b, banner._final ? FinalShadeAlpha : ShadeColor.a);
            banner._shownAt = Time.unscaledTime;
            // 11/30: 무리가 올 때마다 전쟁 뿔피리. 마지막 무리는 조금 낮게
            SoundManager.PlayTuned(SoundId.Gimmick_RaidWave, Vector3.zero, null, banner._final ? 0.92f : 1f, 1f);
        }

        // 습격을 다 막았을 때: 금빛 "RAID OVER!" 뼈 글자 (Resources/Word_RaidOver_EN, 없으면 "습격 돌파!")를 무리 알림과 같은 연출로 띄운다
        private static void ShowOver(RaidWaveBanner banner)
        {
            banner._final = false;
            UIKit.SetWord(banner._title, banner._titleArt, "RaidOver_EN", "습격 돌파!");
            banner._title.color = UIKit.Theme.Accent;
            // 미니맵 밑 표시도 "RAID OVER!"와 같은 금색으로 (마지막 무리의 빨강이 남지 않게)
            banner._trackerLabel.color = banner._trackerCount.color = banner._trackerFillImage.color = UIKit.Theme.Accent;
            banner._sub.text = string.Empty;
            banner._shade.color = ShadeColor;
            banner._shownAt = Time.unscaledTime;
        }

        private static Color Red(float blend) => Color.Lerp(UIKit.Theme.Text, UIKit.Theme.HudRed, blend);

        // 무리 진행도(0 = 첫 무리, 1 = 마지막)에 따른 글자색: 금색(Accent) → 주황 → 빨강
        private static Color WaveColor(int wave, int total)
        {
            float progress = total > 1 ? Mathf.Clamp01((wave - 1f) / (total - 1f)) : 1f;
            return progress < 0.5f
                ? Color.Lerp(UIKit.Theme.Accent, WaveMidColor, progress * 2f)
                : Color.Lerp(WaveMidColor, Red(FinalRedBlend), (progress - 0.5f) * 2f);
        }

        /// <summary>습격 중 상단 진행 막대를 켜고, 막은 무리 수(cleared / total)만큼 채운다.</summary>
        public static void SetStatus(int cleared, int total)
        {
            EnsureInstance();
            RaidWaveBanner banner = _instance;
            if (!banner._statusOn)
            {
                // 새 습격: 빈 막대부터, 가운데에서 시작
                banner._fill = 0f;
                banner._targetFill = 0f;
                banner._statusStartedAt = Time.unscaledTime;
                UI_SideStack.Set(banner, true, DockedHeight);   // 미니맵 밑 줄 차례에 들어간다 (지금 떠 있는 줄들 아래)
                banner._sideTop = UI_SideStack.TopOf(banner);
            }

            banner._dockLabel.text = $"습격  무리 {Mathf.Min(cleared + 1, total)} / {total}";
            banner._dockLabel.color = WaveColor(Mathf.Min(cleared + 1, total), total);
            banner._trackerCount.text = $"{Mathf.Min(cleared + 1, total)} / {total}";
            // 단계(무리)에 따라 글자·막대 색이 금색 → 주황 → 빨강으로 바뀐다 (WaveColor)
            Color stage = WaveColor(Mathf.Min(cleared + 1, total), total);
            banner._trackerLabel.color = stage;
            banner._trackerCount.color = stage;
            banner._trackerFillImage.color = stage;

            banner._statusOn = true;
            banner._hideAt = float.PositiveInfinity;
            if (total != banner._statusTotal)
            {
                banner._statusTotal = total;
                banner.BuildDividers(total);
            }

            float target = total > 0 ? Mathf.Clamp01((float)cleared / total) : 0f;
            // 지금 막고 있는 무리의 색 (다 막았으면 마지막 색)
            banner._barFillImage.color = WaveColor(Mathf.Min(cleared + 1, total), total);
            if (target > banner._targetFill && cleared > 0)
            {
                // 11/30: 무리를 막을 때마다 무거운 종. 마지막 무리까지 막으면 낮고 길게 (뒤이어 문 열림 소리)
                SoundManager.PlayTuned(SoundId.Gimmick_RaidWaveClear, Vector3.zero, null, cleared >= total ? 0.85f : 1f, 1f);
                if (cleared >= total)
                {
                    ShowOver(banner);   // 마지막 무리까지 막았다: 가운데에 "RAID OVER!"만, 막대는 미니맵 밑에서 다 차고 그대로 흐려진다
                }
                else
                {
                    banner._recallAt = Time.unscaledTime;   // 무리를 막았다: 가운데로 불러 보여 준다
                }
            }

            if (target > banner._targetFill)
            {
                // 새로 막은 칸(이전 목표 ~ 새 목표)을 잠깐 밝힌다
                RectTransform flash = banner._flash.rectTransform;
                flash.anchorMin = new Vector2(Mathf.Clamp01((cleared - 1f) / total), 0f);   // 막은 무리 한 칸 전체 (조금씩 차올라 목표가 이미 칸 끝 가까이 와 있어도)
                flash.anchorMax = new Vector2(target, 1f);
                banner._flashAt = Time.unscaledTime;
            }

            banner._targetFill = target;
            banner._cleared = cleared;
        }

        /// <summary>
        /// 지금 무리 안에서 잡은 정도(0~1)만큼 막대를 조금씩 채운다. 무리를 다 막았을 때(칸이 넘어갈 때)는 SetStatus를 부른다.
        /// 막대는 줄지 않는다 (무리 안에서 적이 늘어도 그대로).
        /// </summary>
        public static void SetWaveProgress(int wave, float progress, int total)
        {
            if (_instance == null || !_instance._statusOn || total <= 0)
            {
                return;
            }

            float target = Mathf.Clamp01((wave + Mathf.Clamp01(progress) * 0.95f) / total);   // 칸 끝은 SetStatus(무리 완료)가 채운다
            _instance._targetFill = Mathf.Max(_instance._targetFill, target);
        }

        /// <summary>습격이 끝나면 진행 막대를 끈다. 다 찬 막대를 잠깐 보여 준 뒤 사라진다.</summary>
        public static void Hide()
        {
            if (_instance != null && _instance._statusOn)
            {
                _instance._hideAt = Time.unscaledTime + HideDelaySeconds;
            }
        }

        private static void EnsureInstance()
        {
            if (_instance == null)
            {
                _instance = new GameObject("RaidWaveBanner").AddComponent<RaidWaveBanner>();
                _instance.Build();
            }
        }

        private void Build()
        {
            UIKit.CreateCanvas("RaidWaveCanvas", transform, SortingOrder, out _group);
            _group.alpha = 0f;
            _group.blocksRaycasts = false;
            var root = (RectTransform)_group.transform;
            // 제목·무리 글자 뒤 옅은 그늘 (맨 글자로만 뜨지 않게, 탈출 카운트다운 알림과 같은 처리)
            _shade = UIKit.CreateImage("Shade", root, UIKit.SoftGlow, ShadeColor);
            Place(_shade.rectTransform, new Vector2(0f, -200f), new Vector2(780f, 240f));
            _title = CreateText("Title", root, 72, Red(RedBlend));
            Place(_title.rectTransform, TitlePosition, new Vector2(900f, 100f));
            _titleArt = UIKit.CreateWordArt(_title, TitleWordHeight);
            _titleFade = _title.gameObject.AddComponent<CanvasGroup>();
            _sub = CreateText("Sub", root, 34, UIKit.Theme.Text);
            Place(_sub.rectTransform, new Vector2(0f, -240f), new Vector2(900f, 50f));
            _subFade = _sub.gameObject.AddComponent<CanvasGroup>();

            UIKit.CreateCanvas("RaidStatusCanvas", transform, SortingOrder, out _statusGroup);
            _statusGroup.alpha = 0f;
            _statusGroup.blocksRaycasts = false;
            BuildTracker();
            _dock = new GameObject("Dock", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            _dockGroup = _dock.GetComponent<CanvasGroup>();
            _dock.SetParent(_statusGroup.transform, false);
            Place(_dock, DockCenter, new Vector2(BarSize.x, BarSize.y + 48f));
            _dockLabel = CreateText("Label", _dock, 22, UIKit.Theme.Text);
            _dockLabel.fontSize = DockLabelSize;
            _dockLabel.rectTransform.anchorMin = _dockLabel.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            _dockLabel.rectTransform.pivot = new Vector2(0.5f, 1f);
            _dockLabel.rectTransform.anchoredPosition = Vector2.zero;
            _dockLabel.rectTransform.sizeDelta = new Vector2(BarSize.x, 40f);
            _dockLabel.alignment = TextAnchor.MiddleLeft;   // 탈출 카운트다운 줄처럼 왼쪽 정렬
            Image back = UIKit.CreateImage("Bar", _dock, null, BarBackColor);
            RectTransform backRect = back.rectTransform;
            backRect.anchorMin = backRect.anchorMax = new Vector2(0.5f, 0f);
            backRect.pivot = new Vector2(0.5f, 0f);
            backRect.anchoredPosition = Vector2.zero;
            backRect.sizeDelta = BarSize;
            // 하단 HUD 스킬 칸과 같은 돌 액자를 막대 크기 안에 두른다. 채움보다 먼저 만들어 채움이 틀 안쪽을 덮는다 (그림이 없으면 틀 없이)
            Sprite card = Resources.Load<Sprite>("HUD_PlateFrame");
            if (card != null)
            {
                Image frame = UIKit.CreateImage("Frame", back.transform, card, FrameTint);
                frame.type = Image.Type.Sliced;
                frame.fillCenter = false;
                frame.pixelsPerUnitMultiplier = FrameMultiplier;
                UIKit.Stretch(frame.rectTransform);
            }

            _barInner = (RectTransform)UIKit.CreateImage("Inner", back.transform, null, Color.clear).transform;
            UIKit.Stretch(_barInner, BarBorder);
            // 위가 조금 밝은 명암만 그린 흰 막대에 진행도 색(글자와 같은 금색 → 주황 → 빨강)을 입힌다 (SetStatus)
            Sprite gradient = UI_StarShine.DrawSprite(32, (x, y) => Color.Lerp(new Color(0.72f, 0.72f, 0.72f, 1f), Color.white, (y + 1f) * 0.5f));
            Image fill = UIKit.CreateImage("Fill", _barInner, gradient, Red(RedBlend));
            _barFillImage = fill;
            _barFill = fill.rectTransform;
            _barFill.anchorMin = Vector2.zero;
            _barFill.anchorMax = new Vector2(0f, 1f);
            _barFill.offsetMin = _barFill.offsetMax = Vector2.zero;
            _flash = UIKit.CreateImage("Flash", _barInner, null, Color.clear);
            _flash.rectTransform.offsetMin = _flash.rectTransform.offsetMax = Vector2.zero;
            // 지금 막고 있는 무리의 칸 (채움 위에서 맥박 친다)
            _current = UIKit.CreateImage("Current", _barInner, null, Color.clear);
            _current.rectTransform.offsetMin = _current.rectTransform.offsetMax = Vector2.zero;
        }

        // 굵은 글자에 외곽선과 새긴 그림자 (레벨업 카드 Engrave와 같은 값)
        private static Text CreateText(string objectName, Transform parent, int size, Color color)
        {
            Text text = UIKit.CreateText(objectName, parent, string.Empty, size, color, FontStyle.Bold);
            text.supportRichText = true;
            text.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
            Shadow engrave = text.gameObject.AddComponent<Shadow>();
            engrave.effectColor = new Color(0f, 0f, 0f, 0.9f);
            engrave.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }

        // 무리 경계마다 세로 칸막이 (3무리면 1/3, 2/3 자리)
        private void BuildDividers(int total)
        {
            foreach (Image divider in _dividers)
            {
                Destroy(divider.gameObject);
            }

            _dividers.Clear();
            for (int i = 1; i < total; i++)
            {
                // 무리 경계: 막대 위아래로 살짝 삐져나온 뼈 마디 (타이틀·미니맵 뼈 장식과 같은 상아색)
                _jointSprite ??= UI_StarShine.DrawSprite(64, JointPixel);
                Image divider = UIKit.CreateImage("BoneJoint", _barInner, _jointSprite, Color.white);
                RectTransform rect = divider.rectTransform;
                rect.anchorMin = new Vector2((float)i / total, 0.5f);
                rect.anchorMax = new Vector2((float)i / total, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = JointSize;
                rect.anchoredPosition = Vector2.zero;
                divider.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.7f);
                _dividers.Add(divider);

                // 미니맵 밑 막대에도 같은 자리에 칸막이: 큰 막대와 같은 상아색 뼈 마디를 작게 (막대보다 위아래로 살짝 길게)
                Image notch = UIKit.CreateImage("Notch", _trackerBar, _jointSprite, Color.white);
                RectTransform notchRect = notch.rectTransform;
                notchRect.anchorMin = notchRect.anchorMax = new Vector2((float)i / total, 0.5f);
                notchRect.pivot = new Vector2(0.5f, 0.5f);
                notchRect.sizeDelta = TrackerNotchSize;
                notchRect.anchoredPosition = Vector2.zero;
                _dividers.Add(notch);
            }
        }

        // 세로로 선 뼈 마디: 위아래 둥근 관절 두 쌍과 가운데 대. 상아색에 왼쪽 위가 밝은 명암, 짙은 외곽
        private static Color JointPixel(float x, float y)
        {
            float d = Mathf.Abs(x) - 0.42f;                                   // 가운데 대
            foreach (float cy in new[] { 0.62f, -0.62f })
            {
                foreach (float cx in new[] { -0.42f, 0.42f })
                {
                    float knob = Mathf.Sqrt((x - cx) * (x - cx) * 1.4f + (y - cy) * (y - cy) * 4f) - 0.55f;
                    d = Mathf.Min(d, knob);
                }
            }

            float alpha = Mathf.Clamp01(-d * 24f);
            float light = Mathf.Clamp01(0.75f + (y - x) * 0.18f);
            var bone = new Color(0.93f * light, 0.86f * light, 0.70f * light);
            bone = Color.Lerp(new Color(0.35f, 0.28f, 0.2f), bone, Mathf.Clamp01(-d * 10f));   // 가장자리 짙은 테
            bone.a = alpha;
            return bone;
        }

        private static void Place(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private void Update()
        {
            float t = Time.unscaledTime - _shownAt;
            float alpha = t < FadeInSeconds ? t / FadeInSeconds
                : t < FadeInSeconds + HoldSeconds ? 1f
                : 1f - (t - FadeInSeconds - HoldSeconds) / FadeOutSeconds;
            _group.alpha = Mathf.Clamp01(alpha);
            _titleFade.alpha = 1f;   // 뼈 글자는 알림 내내 보인다 (작은 글자는 막대 위에 따로 있어 바꿔 치기하지 않는다)
            _subFade.alpha = 0f;
            // 크게 나타나 쿡 내려앉고, 내려앉은 순간 좌우로 떨렸다 잦아든다. 마지막 습격은 더 크게, 더 세게
            float stamp = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / FadeInSeconds));
            _title.rectTransform.localScale = Vector3.one * Mathf.Lerp(_final ? FinalStampScale : StampScale, 1f, stamp);
            float shakeAge = t - FadeInSeconds;
            float shake = shakeAge >= 0f && shakeAge < ShakeSeconds
                ? Mathf.Sin(shakeAge * ShakeSpeed) * (_final ? FinalShakePx : ShakePx) * Mathf.Pow(1f - shakeAge / ShakeSeconds, 2f)
                : 0f;
            _title.rectTransform.anchoredPosition = TitlePosition + new Vector2(shake, 0f);
            float flash = 1f - Mathf.Clamp01((Time.unscaledTime - _flashAt) / FlashSeconds);
            _flash.color = new Color(FlashColor.r, FlashColor.g, FlashColor.b, FlashColor.a * flash * flash);
            if (_statusOn && Time.unscaledTime >= _hideAt)
            {
                _statusOn = false;
                UI_SideStack.Set(this, false, 0f);
                _hideAt = float.PositiveInfinity;
            }

            _statusGroup.alpha = Mathf.MoveTowards(_statusGroup.alpha, _statusOn ? 1f : 0f, StatusFadeSpeed * Time.unscaledDeltaTime);
            UpdateDock();
            _fill = Mathf.MoveTowards(_fill, _targetFill, BarFillSpeed * Time.unscaledDeltaTime);
            _barFill.anchorMax = new Vector2(_fill, 1f);
            _trackerFill.anchorMax = new Vector2(_fill, 1f);
            UpdateCurrent();
        }

        // 시작 알림 동안은 가운데, 그 뒤 줄어들며 미니맵 밑으로 옮겨 간다 (위 가운데 기준 좌표로 오른쪽 끝을 계산한다)
        private void UpdateDock()
        {
            float move = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Time.unscaledTime - _statusStartedAt - DockDelaySeconds) / DockMoveSeconds));
            // 무리를 막은 순간: 가운데로 불려 왔다가 → 잠시 머물고 → 다시 미니맵 밑으로
            float since = Time.unscaledTime - _recallAt;
            float recall = since < RecallInSeconds ? Mathf.SmoothStep(0f, 1f, since / RecallInSeconds)
                : since < RecallInSeconds + RecallHoldSeconds ? 1f
                : 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((since - RecallInSeconds - RecallHoldSeconds) / RecallOutSeconds));
            move *= 1f - recall;
            float halfCanvas = ((RectTransform)_statusGroup.transform).rect.width * 0.5f;
            float scale = Mathf.Lerp(1f, DockSideScale, move);
            _sideTop = Mathf.Lerp(_sideTop, UI_SideStack.TopOf(this), 1f - Mathf.Exp(-SideSlideSpeed * Time.unscaledDeltaTime));
            var side = new Vector2(halfCanvas - DockSideRight - TrackerSize.x * 0.5f, _sideTop - DockedHeight * 0.5f);
            _dock.anchoredPosition = Vector2.Lerp(DockCenter, side, move);
            _dock.localScale = Vector3.one * scale;
            // 모양이 바뀌지 않게 탈출 카운트다운 꼴의 표시 하나만 쓴다: 가운데에서는 크게, 미니맵 밑으로 줄어들며 옮겨 간다
            _dockGroup.alpha = 0f;
            _trackerGroup.alpha = 1f;
            float trackerScale = Mathf.Lerp(TrackerCenterScale, 1f, move);
            _tracker.localScale = Vector3.one * trackerScale;
            // 표시는 오른쪽 위 꼭짓점 기준: 가운데에서는 그 꼭짓점을 화면 가운데에서 표시 폭의 반만큼 오른쪽에 둔다
            var center = new Vector2(-(halfCanvas - TrackerSize.x * trackerScale * 0.5f), DockCenter.y + TrackerSize.y * TrackerCenterScale * 0.5f);
            _tracker.anchoredPosition = Vector2.Lerp(center, new Vector2(-DockSideRight, _sideTop), move);
            // 가운데에서는 위 알림이 "무리 n / m"을 보여 주므로 막대 글자는 미니맵 밑으로 옮겨 가면서 나타난다
            Color label = _dockLabel.color;
            label.a = 1f;   // 가운데 큰 막대 위 글자 (미니맵 밑에서는 탈출 카운트다운 꼴의 표시가 대신한다)
            _dockLabel.color = label;
        }

        // 미니맵 밑 표시: 탈출 카운트다운 미니맵 밑 표시와 같은 꼴 (옅은 그늘, 왼쪽 "습격 무리", 오른쪽 "n / m", 맨 아래 가는 청동 막대)
        private void BuildTracker()
        {
            _tracker = new GameObject("Tracker", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            _tracker.SetParent(_statusGroup.transform, false);
            _tracker.anchorMin = _tracker.anchorMax = _tracker.pivot = Vector2.one;
            _tracker.sizeDelta = TrackerSize;
            _trackerGroup = _tracker.GetComponent<CanvasGroup>();
            _trackerGroup.alpha = 0f;
            Image shade = UIKit.CreateImage("Shade", _tracker, UIKit.SoftGlow, TrackerShade);
            UIKit.Place(shade.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(TrackerSize.x * 1.2f, TrackerSize.y * 1.6f));

            Text label = _trackerLabel = CreateText("Label", _tracker, TrackerLabelSize, TrackerBone);
            label.text = "습격 무리";
            label.alignment = TextAnchor.MiddleLeft;
            PlaceCorner(label.rectTransform, new Vector2(0f, 1f), new Vector2(4f, -6f), new Vector2(160f, 30f));

            _trackerCount = CreateText("Count", _tracker, TrackerCountSize, TrackerBone);
            // 탈출 카운트다운 시간("1:11")과 같은 칸(오른쪽 위 76×34, 가운데 정렬)이라 두 숫자의 가운데가 한 줄에 선다
            _trackerCount.alignment = TextAnchor.MiddleCenter;
            _trackerCount.horizontalOverflow = HorizontalWrapMode.Overflow;   // "2 / 3"이 칸보다 조금 넓어도 가운데 기준으로 양쪽에 넘친다
            PlaceCorner(_trackerCount.rectTransform, Vector2.one, new Vector2(-4f, -4f), new Vector2(76f, 34f));

            Image back = UIKit.CreateImage("BarBack", _tracker, null, TrackerBarBack);
            RectTransform bar = back.rectTransform;
            bar.anchorMin = new Vector2(0f, 0f);
            bar.anchorMax = new Vector2(1f, 0f);
            bar.pivot = new Vector2(0.5f, 0f);
            bar.offsetMin = new Vector2(4f, 2f);
            bar.offsetMax = new Vector2(-4f, 2f + TrackerBarHeight);
            _trackerBar = bar;
            _trackerFillImage = UIKit.CreateImage("BarFill", bar, UIKit.BarFill, TrackerBronze);   // 질감 있는 채움 (탈출 카운트다운 막대와 같다)
            _trackerFill = _trackerFillImage.rectTransform;
            _trackerFill.anchorMin = Vector2.zero;
            _trackerFill.anchorMax = new Vector2(0f, 1f);
            _trackerFill.offsetMin = _trackerFill.offsetMax = Vector2.zero;
        }

        private static void PlaceCorner(RectTransform rect, Vector2 corner, Vector2 offset, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = corner;
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
        }

        // 지금 막고 있는 무리의 칸을 진행도 색으로 맥박 치게 한다. 다 막았으면 끈다 (칸막이는 그 위에 그려지도록 칸만 옮긴다)
        private void UpdateCurrent()
        {
            bool active = _statusOn && _statusTotal > 0 && _cleared < _statusTotal;
            if (!active)
            {
                _current.color = Color.clear;
                return;
            }

            RectTransform rect = _current.rectTransform;
            rect.anchorMin = new Vector2((float)_cleared / _statusTotal, 0f);
            rect.anchorMax = new Vector2((float)(_cleared + 1) / _statusTotal, 1f);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * CurrentPulseSpeed);
            Color color = Color.white;   // 채움(진행도 색)과 헷갈리지 않게 흰 빛
            color.a = Mathf.Lerp(CurrentMinAlpha, CurrentMaxAlpha, pulse);
            _current.color = color;
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }
    }
}
