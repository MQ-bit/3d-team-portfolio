using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 습격 방 무리 알림 (11/26 송재현). 무리가 올 때마다 화면 위쪽 가운데에 "습격! 1 / 3"을 크게 띄웠다가 사라진다.
    /// 처음 쓸 때 스스로 화면 덮개 캔버스를 만든다 (HUD 프리팹을 고치지 않는다). 실제 시간으로 움직인다. 값은 모두 연출 값.
    /// </summary>
    public sealed class RaidWaveBanner : MonoBehaviour
    {
        private const int SortingOrder = 30;
        private const float FadeInSeconds = 0.2f;
        private const float HoldSeconds = 1.4f;
        private const float FadeOutSeconds = 0.6f;
        private const float PunchScale = 1.25f;
        private static readonly Color TitleColor = new Color(1f, 0.35f, 0.25f, 1f);

        private static RaidWaveBanner _instance;

        private CanvasGroup _group;
        private Text _title;
        private Text _sub;
        private float _shownAt = float.NegativeInfinity;

        /// <summary>무리 알림을 띄운다. wave는 1부터.</summary>
        public static void Show(int wave, int total)
        {
            if (_instance == null)
            {
                _instance = new GameObject("RaidWaveBanner").AddComponent<RaidWaveBanner>();
                _instance.Build();
            }

            _instance._title.text = wave == total ? "마지막 습격!" : "습격!";
            _instance._sub.text = $"무리 {wave} / {total}";
            _instance._shownAt = Time.unscaledTime;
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
