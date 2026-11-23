using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 엔딩 씬(JU38)의 결과 화면. 엔딩 컷신이 끝나거나 건너뛰면(CutscenePlayer.Finished) 「탈출 성공」과 던전에서 남긴 기록 줄(RunResult)을 띄운다.
    /// 버튼: 다시 하기(같은 직업으로 던전부터), 직업 선택.
    /// 씬·프리팹을 늘리지 않도록 화면은 실행할 때 코드로 만든다. 배치·크기·색·시간은 연출 값이다.
    /// 엔딩 씬의 CutscenePlayer는 다음 씬을 비워 두어 이 화면이 다음 진행을 맡는다.
    /// </summary>
    public class EndingResultScreen : MonoBehaviour
    {
        private const string ClearedTitle = "탈출 성공";
        private const string RestartLabel = "다시 하기";
        private const string ClassSelectLabel = "직업 선택";
        private const float FadeSeconds = 0.6f;
        private const int SortingOrder = 100;   // 컷신 페이드·건너뛰기 안내보다 위

        private static readonly Vector2 ReferenceResolution = new(1920f, 1080f);
        private static readonly Color DimColor = new(0f, 0f, 0f, 0.75f);
        private static readonly Color TitleColor = new(1f, 0.86f, 0.5f);
        private static readonly Color TextColor = new(0.93f, 0.9f, 0.82f);
        private static readonly Color ButtonColor = new(0.16f, 0.14f, 0.13f, 0.95f);

        [SerializeField] private CutscenePlayer _player;
        [Tooltip("다시 하기로 불러올 던전 씬")]
        [SerializeField] private string _dungeonSceneName = "Dungeon";
        [Tooltip("직업 선택 씬")]
        [SerializeField] private string _classSelectSceneName = "ClassSelect";

        private CanvasGroup _group;
        private Font _font;
        private float _alpha = -1f;   // 0 이상이면 나타나는 중
        private bool _leaving;

        private void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Build();
            _group.alpha = 0f;
            _group.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (_player != null)
            {
                _player.Finished += Show;
            }
        }

        private void OnDisable()
        {
            if (_player != null)
            {
                _player.Finished -= Show;
            }
        }

        private void Update()
        {
            if (_alpha < 0f || _alpha >= 1f)
            {
                return;
            }

            _alpha = Mathf.Min(1f, _alpha + Time.unscaledDeltaTime / FadeSeconds);
            _group.alpha = _alpha;
        }

        private void Show()
        {
            EnsureEventSystem();
            _group.gameObject.SetActive(true);
            _alpha = 0f;
        }

        private void Restart()
        {
            // 같은 직업으로 다시 (GameFlow.Restart와 같은 초기화). 오프닝은 다시 보여 주지 않는다
            Leave(_dungeonSceneName);
        }

        private void GoToClassSelect()
        {
            Leave(_classSelectSceneName);
        }

        private void Leave(string sceneName)
        {
            if (_leaving)
            {
                return;
            }

            _leaving = true;
            TimeControl.Clear();
            GameSession.Reset();
            CompanionSession.Reset();
            RunResult.Clear();
            SceneManager.LoadScene(sceneName);
        }

        // 버튼 클릭은 EventSystem이 있어야 받는다. 엔딩 씬에는 없다
        private static void EnsureEventSystem()
        {
            if (EventSystem.current == null && FindFirstObjectByType<EventSystem>() == null)
            {
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            }
        }

        // ---------------------------------------------------------------- 화면 만들기

        private void Build()
        {
            var canvasObject = new GameObject("EndingResultCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
            canvasObject.transform.SetParent(transform, false);
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.matchWidthOrHeight = 0.5f;
            _group = canvasObject.GetComponent<CanvasGroup>();

            var root = (RectTransform)canvasObject.transform;

            Image dim = CreateImage("Dim", root, DimColor);
            dim.raycastTarget = true;   // 뒤의 컷신 화면을 누르지 않게 막는다
            dim.rectTransform.anchorMin = Vector2.zero;
            dim.rectTransform.anchorMax = Vector2.one;
            dim.rectTransform.offsetMin = Vector2.zero;
            dim.rectTransform.offsetMax = Vector2.zero;

            Text title = CreateText("Title", root, ClearedTitle, 96, TitleColor);
            Place(title.rectTransform, new Vector2(0f, 140f), new Vector2(1200f, 130f));

            Text stats = CreateText("Stats", root, RunResult.StatsLine, 40, TextColor);
            Place(stats.rectTransform, new Vector2(0f, 20f), new Vector2(1400f, 60f));

            CreateButton(root, RestartLabel, new Vector2(-170f, -140f), Restart);
            CreateButton(root, ClassSelectLabel, new Vector2(170f, -140f), GoToClassSelect);
        }

        private void CreateButton(RectTransform parent, string label, Vector2 position, UnityEngine.Events.UnityAction onClick)
        {
            Image background = CreateImage("Button_" + label, parent, ButtonColor);
            background.raycastTarget = true;
            Place(background.rectTransform, position, new Vector2(280f, 80f));
            Button button = background.gameObject.AddComponent<Button>();
            button.onClick.AddListener(onClick);

            Text text = CreateText("Label", background.rectTransform, label, 36, TextColor);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = Vector2.zero;
            text.rectTransform.offsetMax = Vector2.zero;
        }

        private static Image CreateImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private Text CreateText(string name, Transform parent, string content, int size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            Text text = go.GetComponent<Text>();
            text.font = _font;
            text.text = content;
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            return text;
        }

        private static void Place(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
