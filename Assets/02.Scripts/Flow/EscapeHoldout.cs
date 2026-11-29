using System;
using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 탈출구 개방 기믹 (JH28). 탈출구 옆 레버(EscapeLever)를 당기면 Begin이 불리고 (레버가 없으면 탈출 지점에 처음 들어올 때 EscapeZone이 부른다),
    /// CombatRulesData.EscapeHoldSeconds(11/29: 90초) 동안 버티면 탈출구가 열린다. 열린 뒤의 탈출 판정은 EscapeZone·EscapeExit이 한다.
    /// 시작·완료는 GameEvents.GimmickStarted/GimmickEnded(EscapeHold)로도 알린다 (습격 스폰 HJ23-2가 듣는다).
    /// 카운트다운은 게임 시간이다(결과 화면·스킬 트리로 멈추면 같이 멈춘다). 지점을 벗어나도 계속 흐른다.
    /// 문 연출은 EscapeDoor가 Opened를 듣고 한다. EscapeDoor가 없으면 화면 글자만 바뀐다.
    /// 남은 시간은 스스로 만든 오버레이 캔버스에 그린다 (HUD 프리팹 수정 없음).
    /// EscapeZone과 같은 오브젝트에 붙인다. 이 컴포넌트가 없으면 EscapeZone은 예전처럼 바로 탈출시킨다.
    /// </summary>
    public class EscapeHoldout : MonoBehaviour
    {
        private const string HoldingFormat = "탈출구 개방까지 {0}";
        private const string OpenText = "탈출구가 열렸다!";

        [Tooltip("버티기 시간을 읽는다 (06.ScriptableObjects/Rules/CombatRules)")]
        [SerializeField] private CombatRulesData _rules;
        // 아래는 연출 값이다 (게임플레이 수치 아님)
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
        private Text _label;

        public bool IsHolding => _phase == Phase.Holding;
        public bool IsOpen => _phase == Phase.Open;

        /// <summary>남은 버티기 시간 (초). 시작 전에는 전체 시간.</summary>
        public float Remaining => _phase == Phase.Waiting ? HoldSeconds : _remaining;

        /// <summary>버티기를 시작한 순간 (레버·연출용). 적 증가 쪽은 GameEvents.GimmickStarted를 듣는다.</summary>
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
        }

        /// <summary>레버(EscapeLever) 또는 EscapeZone이 부른다. 이미 시작했으면 무시한다.</summary>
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
            GameEvents.RaiseGimmickStarted(GimmickKind.EscapeHold);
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
            GameEvents.RaiseGimmickEnded(GimmickKind.EscapeHold, true);
        }

        // 안내 글자는 잠시 보여 준 뒤 숨긴다
        private void UpdateOpen()
        {
            float elapsed = Time.unscaledTime - _openedAt;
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
