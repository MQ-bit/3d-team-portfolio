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
        private const float TitleSoloSeconds = 1.0f;      // 습격 글자만 혼자 떠 있는 시간
        private const float TitleSwapSeconds = 0.3f;      // 습격 글자가 사라지고 무리 글자가 나타나는 시간
        private const float FadeOutSeconds = 0.6f;
        private const float StampScale = 1.45f;
        private const float FinalStampScale = 1.7f;        // 마지막 습격은 한 단계 세게
        private const float ShakeSeconds = 0.3f;           // 내려앉은 뒤 좌우 떨림
        private const float ShakePx = 4f;
        private const float FinalShakePx = 9f;
        private const float ShakeSpeed = 70f;
        private const float StatusFadeSpeed = 6f;
        private const float BarFillSpeed = 1.5f;
        private const float HideDelaySeconds = 0.8f;
        private const float FlashSeconds = 0.5f;           // 무리를 막아 새로 찬 칸이 잠깐 밝게 빛난다
        private const float CurrentPulseSpeed = 5f;
        private const float CurrentMinAlpha = 0.15f;
        private const float CurrentMaxAlpha = 0.55f;
        private static readonly Vector2 BarSize = new Vector2(520f, 22f);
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
            banner._sub.text = $"무리 {wave} / {total}";   // "무리"·번호·전체 수 모두 같은 진행도 색
            banner._sub.color = tone;
            banner._shade.color = new Color(ShadeColor.r, ShadeColor.g, ShadeColor.b, banner._final ? FinalShadeAlpha : ShadeColor.a);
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
                // 새 습격: 빈 막대부터
                banner._fill = 0f;
                banner._targetFill = 0f;
            }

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
            if (target > banner._targetFill)
            {
                // 새로 막은 칸(이전 목표 ~ 새 목표)을 잠깐 밝힌다
                RectTransform flash = banner._flash.rectTransform;
                flash.anchorMin = new Vector2(banner._targetFill, 0f);
                flash.anchorMax = new Vector2(target, 1f);
                banner._flashAt = Time.unscaledTime;
            }

            banner._targetFill = target;
            banner._cleared = cleared;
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
            Image back = UIKit.CreateImage("Bar", _statusGroup.transform, null, BarBackColor);
            // 특수 몬스터 체력 바(UI_TargetBar, 위에서 24~78, 틀까지 ~91)와 겹치지 않게 그 아래
            Place(back.rectTransform, new Vector2(0f, -112f), BarSize);   // 뼈 마디(위아래 6씩 삐져나옴)까지 체력 바 틀에 가리지 않게 조금 더 아래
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
            // 처음엔 습격 글자(뼈 글자 그림)만 혼자 뜨고, 그 글자가 사라지면서 무리 글자가 나타난다 (그림과 일반 글자가 한 화면에 붙지 않게)
            float swap = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - TitleSoloSeconds) / TitleSwapSeconds));
            _titleFade.alpha = 1f - swap;
            _subFade.alpha = swap;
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
                _hideAt = float.PositiveInfinity;
            }

            _statusGroup.alpha = Mathf.MoveTowards(_statusGroup.alpha, _statusOn ? 1f : 0f, StatusFadeSpeed * Time.unscaledDeltaTime);
            _fill = Mathf.MoveTowards(_fill, _targetFill, BarFillSpeed * Time.unscaledDeltaTime);
            _barFill.anchorMax = new Vector2(_fill, 1f);
            UpdateCurrent();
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
            Color color = WaveColor(_cleared + 1, _statusTotal);   // 맥박 색도 글자·채움과 같은 진행도 색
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
