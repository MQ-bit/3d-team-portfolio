using System;
using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 부순 뼈 카운터 (JH24). 적이 죽을 때마다(GameEvents.EnemyKilled) 1씩 센다.
    /// 화면 위 가운데 숫자는 이 컴포넌트가 스스로 만든 오버레이 캔버스에 그린다. HUD 프리팹은 고치지 않는다.
    /// 씬이나 Run 프리팹에 이 컴포넌트 하나만 붙이면 동작한다. 결과 화면(ResultScreen)은 연결돼 있으면 Count를 읽어 표시한다.
    /// 씬을 다시 불러오면 새 인스턴스가 0부터 센다.
    /// </summary>
    public class BoneCounter : MonoBehaviour
    {
        private const string LabelFormat = "부순 뼈 {0}";

        // 아래 값은 모두 표시 연출 값이다 (게임플레이 수치 아님)
        [Tooltip("끄면 화면에 숫자를 그리지 않고 세기만 한다 (결과 화면만 쓸 때)")]
        [SerializeField] private bool _showHud = true;
        [Tooltip("비우면 Unity 기본 폰트(LegacyRuntime)")]
        [SerializeField] private Font _font;
        [SerializeField] private int _fontSize = 34;
        [Tooltip("화면 위 가운데 기준 위치 (1920×1080 기준 px). HUD 체력바(위 24px, 높이 38px) 바로 아래")]
        [SerializeField] private Vector2 _offset = new Vector2(0f, -76f);
        [SerializeField] private Color _color = new Color(0.93f, 0.89f, 0.8f);
        [Tooltip("HUD(10) 위, 결과 화면(100) 아래")]
        [SerializeField] private int _sortingOrder = 20;
        [Tooltip("숫자가 오를 때 잠깐 커지는 배율")]
        [SerializeField] private float _punchScale = 1.25f;
        [Tooltip("커졌다 돌아오는 시간 (실제 시간, 초)")]
        [SerializeField] private float _punchSeconds = 0.15f;

        private Text _label;
        private float _punchUntil;

        /// <summary>이번 판에 부순 뼈 수.</summary>
        public int Count { get; private set; }

        /// <summary>수가 바뀐 뒤 (새 수).</summary>
        public event Action<int> Changed;

        private void Awake()
        {
            if (_showHud)
            {
                _label = CreateLabel();
                Refresh();
            }
        }

        private void OnEnable()
        {
            GameEvents.EnemyKilled += OnEnemyKilled;
        }

        private void OnDisable()
        {
            GameEvents.EnemyKilled -= OnEnemyKilled;
        }

        private void Update()
        {
            if (_label == null)
            {
                return;
            }

            float remaining = _punchUntil - Time.unscaledTime;
            float t = _punchSeconds > 0f ? Mathf.Clamp01(remaining / _punchSeconds) : 0f;
            _label.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, _punchScale, t);
        }

        private void OnEnemyKilled(EnemyType type)
        {
            Count++;
            _punchUntil = Time.unscaledTime + _punchSeconds;
            Refresh();
            Changed?.Invoke(Count);
        }

        private void Refresh()
        {
            if (_label != null)
            {
                _label.text = string.Format(LabelFormat, Count);
            }
        }

        // 클릭을 받지 않는 오버레이 캔버스와 글자 하나를 만든다 (GraphicRaycaster 없음)
        private Text CreateLabel()
        {
            var canvasObject = new GameObject("BoneCounterCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);

            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = _sortingOrder;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var textObject = new GameObject("BoneCount", typeof(RectTransform), typeof(Text), typeof(Outline));
            textObject.transform.SetParent(canvasObject.transform, false);

            RectTransform rect = textObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = _offset;
            rect.sizeDelta = new Vector2(400f, _fontSize * 1.5f);

            Text text = textObject.GetComponent<Text>();
            text.font = _font != null ? _font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = _fontSize;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.UpperCenter;
            text.color = _color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;

            textObject.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            return text;
        }
    }
}
