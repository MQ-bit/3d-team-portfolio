using System;
using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 탈출구 개방 기믹 (JH28). 플레이어가 탈출 지점에 처음 들어오면 EscapeZone이 Begin을 부르고,
    /// CombatRulesData.EscapeHoldSeconds(30초) 동안 버티면 탈출구가 열린다. 열린 뒤 탈출 지점 안에 있으면 탈출한다(EscapeZone).
    /// 카운트다운은 게임 시간이다(결과 화면·스킬 트리로 멈추면 같이 멈춘다). 지점을 벗어나도 계속 흐른다.
    /// 문은 탈출 포털 연출로 보여 준다: 닫힌 동안 작게, 열리면 원래 크기로 커진다. 포털이 비어 있으면 화면 글자만 바뀐다.
    /// 남은 시간은 스스로 만든 오버레이 캔버스에 그린다 (HUD 프리팹 수정 없음).
    /// EscapeZone과 같은 오브젝트에 붙인다. 이 컴포넌트가 없으면 EscapeZone은 예전처럼 바로 탈출시킨다.
    /// </summary>
    public class EscapeHoldout : MonoBehaviour
    {
        private const string HoldingFormat = "탈출구 개방까지 {0}";
        private const string OpenText = "탈출구가 열렸다!";

        [Tooltip("버티기 시간을 읽는다 (06.ScriptableObjects/Rules/CombatRules)")]
        [SerializeField] private CombatRulesData _rules;
        [Tooltip("탈출 포털 연출. 닫힌 동안 작게 두었다가 열리면 원래 크기로 키운다 (비워도 동작)")]
        [SerializeField] private Transform _portal;

        // 아래는 연출 값이다 (게임플레이 수치 아님)
        [Tooltip("닫힌 동안 포털 크기 배율")]
        [SerializeField, Range(0.05f, 1f)] private float _closedScale = 0.35f;
        [Tooltip("열릴 때 포털이 커지는 시간 (초)")]
        [SerializeField] private float _openGrowSeconds = 0.6f;
        [Tooltip("비우면 Unity 기본 폰트(LegacyRuntime)")]
        [SerializeField] private Font _font;
        [SerializeField] private int _fontSize = 40;
        [Tooltip("화면 위 가운데 기준 위치 (1920×1080 기준 px). 부순 뼈 카운터 아래")]
        [SerializeField] private Vector2 _offset = new Vector2(0f, -124f);
        [SerializeField] private Color _holdingColor = new Color(1f, 0.82f, 0.45f);
        [SerializeField] private Color _openColor = new Color(0.55f, 1f, 0.7f);
        [Tooltip("열린 뒤 안내 글자를 보여 주는 시간 (실제 시간, 초)")]
        [SerializeField] private float _openTextSeconds = 3f;
        [Tooltip("HUD(10) 위, 결과 화면(100) 아래")]
        [SerializeField] private int _sortingOrder = 20;

        private enum Phase
        {
            Waiting,
            Holding,
            Open
        }

        private Phase _phase = Phase.Waiting;
        private float _remaining;
        private float _openedAt;
        private Vector3 _portalScale;
        private Text _label;

        public bool IsHolding => _phase == Phase.Holding;
        public bool IsOpen => _phase == Phase.Open;

        /// <summary>남은 버티기 시간 (초). 시작 전에는 전체 시간.</summary>
        public float Remaining => _phase == Phase.Waiting ? HoldSeconds : _remaining;

        /// <summary>버티기를 시작한 순간. 나중에 적 증가(SpawnTableData.EscapeMinionCount) 쪽이 들을 수 있다.</summary>
        public event Action<EscapeHoldout> HoldStarted;

        /// <summary>탈출구가 열린 순간.</summary>
        public event Action<EscapeHoldout> Opened;

        private float HoldSeconds => _rules != null ? _rules.EscapeHoldSeconds : 0f;

        private void Awake()
        {
            if (_rules == null)
            {
                Debug.LogError($"[EscapeHoldout] {name}: CombatRulesData가 연결되지 않아 버티기 없이 바로 열립니다.", this);
            }

            if (_portal != null)
            {
                _portalScale = _portal.localScale;
                _portal.localScale = _portalScale * _closedScale;
            }
        }

        /// <summary>플레이어가 처음 도착했을 때 EscapeZone이 부른다. 이미 시작했으면 무시한다.</summary>
        public void Begin()
        {
            if (_phase != Phase.Waiting)
            {
                return;
            }

            _remaining = HoldSeconds;
            _phase = Phase.Holding;
            if (_label == null)
            {
                _label = CreateLabel();
            }

            Debug.Log($"[EscapeHoldout] 버티기 시작 ({_remaining:F0}초)", this);
            HoldStarted?.Invoke(this);
            if (_remaining <= 0f)
            {
                Open();
            }
        }

        private void Update()
        {
            switch (_phase)
            {
                case Phase.Holding:
                    _remaining -= Time.deltaTime;
                    if (_remaining <= 0f)
                    {
                        Open();
                        break;
                    }

                    _label.text = string.Format(HoldingFormat, Mathf.CeilToInt(_remaining));
                    break;

                case Phase.Open:
                    UpdateOpen();
                    break;
            }
        }

        private void Open()
        {
            _remaining = 0f;
            _phase = Phase.Open;
            _openedAt = Time.unscaledTime;
            if (_label != null)
            {
                _label.text = OpenText;
                _label.color = _openColor;
            }

            Debug.Log("[EscapeHoldout] 탈출구 열림", this);
            Opened?.Invoke(this);
        }

        // 포털을 원래 크기로 키우고, 안내 글자는 잠시 보여 준 뒤 숨긴다
        private void UpdateOpen()
        {
            float elapsed = Time.unscaledTime - _openedAt;
            if (_portal != null)
            {
                float t = _openGrowSeconds > 0f ? Mathf.Clamp01(elapsed / _openGrowSeconds) : 1f;
                _portal.localScale = _portalScale * Mathf.Lerp(_closedScale, 1f, t);
            }

            if (_label != null && elapsed > _openTextSeconds)
            {
                _label.gameObject.SetActive(false);
            }
        }

        // 클릭을 받지 않는 오버레이 캔버스와 글자 하나를 만든다 (GraphicRaycaster 없음). BoneCounter와 같은 방식
        private Text CreateLabel()
        {
            var canvasObject = new GameObject("EscapeHoldoutCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);

            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = _sortingOrder;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var textObject = new GameObject("Countdown", typeof(RectTransform), typeof(Text), typeof(Outline));
            textObject.transform.SetParent(canvasObject.transform, false);

            RectTransform rect = textObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = _offset;
            rect.sizeDelta = new Vector2(800f, _fontSize * 1.5f);

            Text text = textObject.GetComponent<Text>();
            text.font = _font != null ? _font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = _fontSize;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.UpperCenter;
            text.color = _holdingColor;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;

            textObject.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            return text;
        }
    }
}
