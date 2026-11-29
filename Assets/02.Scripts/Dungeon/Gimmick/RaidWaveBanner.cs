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
        private const float FadeInSeconds = 0.2f;
        private const float HoldSeconds = 1.4f;
        private const float FadeOutSeconds = 0.6f;
        private const float PunchScale = 1.25f;
        private const float StatusFadeSpeed = 6f;
        private const float BarFillSpeed = 1.5f;
        private const float HideDelaySeconds = 0.8f;
        private const float CurrentPulseSpeed = 5f;
        private const float CurrentMinAlpha = 0.15f;
        private const float CurrentMaxAlpha = 0.55f;
        private static readonly Vector2 BarSize = new Vector2(520f, 22f);
        private const float BarBorder = 3f;
        private const float DividerWidth = 3f;
        private static readonly Color BarBackColor = new Color(0f, 0f, 0f, 0.7f);
        private static readonly Color DividerColor = new Color(0f, 0f, 0f, 0.9f);
        private static readonly Color TitleColor = new Color(1f, 0.35f, 0.25f, 1f);

        private static RaidWaveBanner _instance;

        private CanvasGroup _group;
        private Text _title;
        private Text _sub;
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
        private Image _current;
        private int _cleared;

        /// <summary>무리 알림을 띄운다. wave는 1부터.</summary>
        public static void Show(int wave, int total)
        {
            EnsureInstance();
            _instance._title.text = wave == total ? "마지막 습격!" : "습격!";
            _instance._sub.text = $"무리 {wave} / {total}";
            _instance._shownAt = Time.unscaledTime;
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
            }

            banner._statusOn = true;
            banner._hideAt = float.PositiveInfinity;
            if (total != banner._statusTotal)
            {
                banner._statusTotal = total;
                banner.BuildDividers(total);
            }

            banner._targetFill = total > 0 ? Mathf.Clamp01((float)cleared / total) : 0f;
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
            _title = UIKit.CreateText("Title", root, string.Empty, 72, TitleColor, FontStyle.Bold);
            _title.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
            Place(_title.rectTransform, new Vector2(0f, -170f), new Vector2(900f, 100f));
            _sub = UIKit.CreateText("Sub", root, string.Empty, 34, UIKit.Theme.Text, FontStyle.Bold);
            _sub.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
            Place(_sub.rectTransform, new Vector2(0f, -240f), new Vector2(900f, 50f));

            UIKit.CreateCanvas("RaidStatusCanvas", transform, SortingOrder, out _statusGroup);
            _statusGroup.alpha = 0f;
            _statusGroup.blocksRaycasts = false;
            Image back = UIKit.CreateImage("Bar", _statusGroup.transform, null, BarBackColor);
            // 특수 몬스터 체력 바(UI_TargetBar, 위에서 24~78)와 겹치지 않게 그 아래
            Place(back.rectTransform, new Vector2(0f, -100f), BarSize);
            _barInner = (RectTransform)UIKit.CreateImage("Inner", back.transform, null, Color.clear).transform;
            UIKit.Stretch(_barInner, BarBorder);
            Image fill = UIKit.CreateImage("Fill", _barInner, null, TitleColor);
            _barFill = fill.rectTransform;
            _barFill.anchorMin = Vector2.zero;
            _barFill.anchorMax = new Vector2(0f, 1f);
            _barFill.offsetMin = _barFill.offsetMax = Vector2.zero;
            // 지금 막고 있는 무리의 칸 (채움 위에서 맥박 친다)
            _current = UIKit.CreateImage("Current", _barInner, null, Color.clear);
            _current.rectTransform.offsetMin = _current.rectTransform.offsetMax = Vector2.zero;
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
            float punch = t < FadeInSeconds ? Mathf.Lerp(PunchScale, 1f, t / FadeInSeconds) : 1f;
            _title.rectTransform.localScale = Vector3.one * punch;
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

        // 지금 막고 있는 무리의 칸을 붉게 맥박 치게 한다. 다 막았으면 끈다 (칸막이는 그 위에 그려지도록 칸만 옮긴다)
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
            Color color = TitleColor;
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
