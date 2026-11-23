using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 결과 화면 공통 모양 (11/23). 게임 오버(던전 씬, ResultScreen)와 탈출 성공(엔딩 씬, EndingResultScreen)이 같은 판을 쓴다.
    /// 어두운 막 위에 돌 테두리 판: 제목 · 기록 한 줄 · [다시 하기] [직업 선택].
    /// 모양은 UIKit 테마를 따르고, 나타날 때 PanelFadeSeconds 동안 실제 시간으로 밝아진다 (시간이 멈춰 있어도 돈다).
    /// </summary>
    public class ResultPanel : MonoBehaviour
    {
        private const int SortingOrder = 100;   // HUD·컷신 위, 씬 전환 페이드 아래
        private static readonly Vector2 PanelSize = new Vector2(900f, 520f);

        private CanvasGroup _group;
        private Text _title;
        private Text _stats;
        private float _alpha = -1f;

        /// <summary>parent 아래에 결과 판을 만든다 (처음엔 숨김). 버튼 동작은 부르는 쪽이 정한다.</summary>
        public static ResultPanel Create(Transform parent, UnityAction onRestart, UnityAction onClassSelect)
        {
            var go = new GameObject(nameof(ResultPanel));
            go.transform.SetParent(parent, false);
            ResultPanel panel = go.AddComponent<ResultPanel>();
            panel.Build(onRestart, onClassSelect);
            return panel;
        }

        public void Show(string title, string stats, bool cleared)
        {
            UIThemeData theme = UIKit.Theme;
            _title.text = title;
            _title.color = cleared ? theme.Accent : theme.Text;
            _stats.text = stats;
            _stats.gameObject.SetActive(!string.IsNullOrEmpty(stats));
            UIKit.EnsureEventSystem();
            _group.gameObject.SetActive(true);
            _alpha = 0f;
            _group.alpha = 0f;
        }

        private void Update()
        {
            if (_alpha < 0f || _alpha >= 1f)
            {
                return;
            }

            float seconds = Mathf.Max(0.01f, UIKit.Theme.PanelFadeSeconds);
            _alpha = Mathf.Min(1f, _alpha + Time.unscaledDeltaTime / seconds);
            _group.alpha = _alpha;
        }

        private void Build(UnityAction onRestart, UnityAction onClassSelect)
        {
            UIThemeData theme = UIKit.Theme;
            UIKit.CreateCanvas("ResultCanvas", transform, SortingOrder, out _group);
            Transform root = _group.transform;

            Image dim = UIKit.CreateImage("Dim", root, null, theme.Dim);
            dim.raycastTarget = true;   // 뒤의 게임 화면을 누르지 않게 막는다
            UIKit.Stretch(dim.rectTransform);

            Image frame = UIKit.CreateFramedPanel("Frame", root, Vector2.zero, PanelSize);
            RectTransform box = frame.rectTransform;

            _title = UIKit.CreateText("Title", box, string.Empty, theme.TitleSize + 24, theme.Text, FontStyle.Bold);
            UIKit.Place(_title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 140f), new Vector2(PanelSize.x - 60f, 120f));

            _stats = UIKit.CreateText("Stats", box, string.Empty, theme.BodySize + 6, theme.SubText);
            UIKit.Place(_stats.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(PanelSize.x - 60f, 60f));

            float gap = theme.ButtonSize2.x * 0.5f + 24f;
            UIKit.CreateButton("다시 하기", box, new Vector2(-gap, -140f), onRestart);
            UIKit.CreateButton("직업 선택", box, new Vector2(gap, -140f), onClassSelect);

            _group.gameObject.SetActive(false);
        }
    }
}
