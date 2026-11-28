using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 습격 방 무리 알림 (11/26 송재현). 무리가 올 때마다 화면 위쪽 가운데에 "습격! 1 / 3"을 크게 띄웠다가 사라진다.
    /// 11/27: 습격이 이어지는 동안은 화면 맨 위에 진행 막대를 계속 띄운다. 막대는 무리 수만큼 칸으로 나뉘고 무리를 하나 막을 때마다
    /// 한 칸(3무리면 1/3)씩 찬다 (SetStatus, 끝나면 Hide).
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
        private static readonly Vector2 BarSize = new Vector2(520f, 22f);
        private const float BarBorder = 4f;                // 틀 안쪽으로 막대를 들이는 양 (틀은 막대 크기 안에 그려 위 특수 몬스터 체력 바와 겹치지 않는다)
        private const float DividerWidth = 3f;
        private const float FrameMultiplier = 18f;         // 카드 틀(9-slice 180) 두께 배율: 180 ÷ 18 = 10px (그림의 금속 선은 그 안쪽 일부)
        private static readonly Color FrameTint = new Color(1f, 0.86f, 0.80f, 1f);   // 특수 몬스터 체력 바(UI_TargetBar) 틀과 같은 붉은 기 청동
        private static readonly Color BarBackColor = new Color(0.06f, 0.05f, 0.045f, 0.95f);
        private static readonly Color DividerColor = new Color(0f, 0f, 0f, 0.9f);
        private static readonly Color FlashColor = new Color(1f, 0.9f, 0.75f, 0.85f);
        private static readonly Color ShadeColor = new Color(0f, 0f, 0f, 0.45f);
        private const float FinalShadeAlpha = 0.68f;
        // 빨강: 원색 대신 HUD 빨강을 뼈색 쪽으로 조금 눌러 쓴다. 마지막 습격은 더 짙게
        private const float RedBlend = 0.75f;
        private const float FinalRedBlend = 0.95f;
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
        private readonly System.Collections.Generic.List<Image> _dividers = new System.Collections.Generic.List<Image>();
        private bool _statusOn;
        private float _hideAt = float.PositiveInfinity;
        private int _statusTotal = -1;
        private float _targetFill;
        private float _fill;
        private float _shownAt = float.NegativeInfinity;

        /// <summary>무리 알림을 띄운다. wave는 1부터.</summary>
        public static void Show(int wave, int total)
        {
            EnsureInstance();
            RaidWaveBanner banner = _instance;
            banner._final = wave == total;
            UIKit.SetWord(banner._title, banner._titleArt, banner._final ? "RaidFinal_EN" : "Raid_EN", banner._final ? "마지막 습격!" : "습격!");
            Color red = Red(banner._final ? FinalRedBlend : RedBlend);
            banner._title.color = red;
            // 무리 번호만 제목 빨강으로
            banner._sub.text = $"무리 <color=#{ColorUtility.ToHtmlStringRGB(red)}>{wave}</color> / {total}";
            banner._shade.color = new Color(ShadeColor.r, ShadeColor.g, ShadeColor.b, banner._final ? FinalShadeAlpha : ShadeColor.a);
            banner._shownAt = Time.unscaledTime;
        }

        private static Color Red(float blend) => Color.Lerp(UIKit.Theme.Text, UIKit.Theme.HudRed, blend);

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
            if (target > banner._targetFill)
            {
                // 새로 막은 칸(이전 목표 ~ 새 목표)을 잠깐 밝힌다
                RectTransform flash = banner._flash.rectTransform;
                flash.anchorMin = new Vector2(banner._targetFill, 0f);
                flash.anchorMax = new Vector2(target, 1f);
                banner._flashAt = Time.unscaledTime;
            }

            banner._targetFill = target;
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
            Place(back.rectTransform, new Vector2(0f, -100f), BarSize);
            // 특수 몬스터 체력 바와 같은 카드 틀을 막대 크기 안에 두른다. 채움보다 먼저 만들어 채움이 틀 안쪽을 덮는다 (그림이 없으면 틀 없이)
            Sprite card = Resources.Load<Sprite>("UILevelUpCard");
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
            // 위가 조금 밝은 빨강 (평면 원색 대신)
            Color fillRed = Red(RedBlend);
            Sprite gradient = UI_StarShine.DrawSprite(32, (x, y) => Color.Lerp(new Color(fillRed.r * 0.75f, fillRed.g * 0.75f, fillRed.b * 0.75f, 1f), Color.Lerp(fillRed, Color.white, 0.25f), (y + 1f) * 0.5f));
            Image fill = UIKit.CreateImage("Fill", _barInner, gradient, Color.white);
            _barFill = fill.rectTransform;
            _barFill.anchorMin = Vector2.zero;
            _barFill.anchorMax = new Vector2(0f, 1f);
            _barFill.offsetMin = _barFill.offsetMax = Vector2.zero;
            _flash = UIKit.CreateImage("Flash", _barInner, null, Color.clear);
            _flash.rectTransform.offsetMin = _flash.rectTransform.offsetMax = Vector2.zero;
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
                Image divider = UIKit.CreateImage("Divider", _barInner, null, DividerColor);
                RectTransform rect = divider.rectTransform;
                rect.anchorMin = new Vector2((float)i / total, 0f);
                rect.anchorMax = new Vector2((float)i / total, 1f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(DividerWidth, 0f);
                rect.anchoredPosition = Vector2.zero;
                _dividers.Add(divider);
            }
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
