using System;
using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 탈출구 개방 기믹 (JH28). 탈출구 옆 레버(EscapeLever)를 당기면 Begin이 불리고 (레버가 없으면 탈출 지점에 처음 들어올 때 EscapeZone이 부른다),
    /// CombatRulesData.EscapeHoldSeconds(150초) 동안 버티면 탈출구가 열린다. 열린 뒤의 탈출 판정은 EscapeZone·EscapeExit이 한다.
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

        // 글자 연출 (게임플레이 수치 아님, 실제 시간). 레벨업 카드 등장·구슬 % 팝과 같은 말씨
        private const float EnterSeconds = 0.24f;
        private const float EnterStartScale = 0.93f;
        private const float ExitSeconds = 0.5f;
        private const float PopSeconds = 0.18f;
        private const float PopScale = 1.12f;          // 초가 바뀔 때
        private const float UrgentSeconds = 5f;        // 이 초부터 붉게 강조
        private const float UrgentPopScale = 1.28f;
        private const float UrgentColorBlend = 0.6f;   // 대기 금색에 HUD 빨강을 섞는 정도
        private const float OpenPopSeconds = 0.32f;
        private const float OpenPopScale = 1.35f;
        // 청동 명판: 적 체력바와 같은 틀(UILevelUpCard)을 테두리만 쓰고, 바탕은 반투명이라 뒤 플레이 화면이 비친다. 글자 길이에 딱 맞춘다
        private static readonly Color PlaqueBackColor = new Color(0.06f, 0.05f, 0.045f, 0.6f);
        private static readonly Color PlaqueRimColor = new Color(1f, 0.86f, 0.80f, 1f);   // UI_TargetBar 특수 몬스터 틀과 같은 청동
        private const float PlaqueFrameMultiplier = 18f;   // 틀(9-slice 180) 두께: 180 ÷ 18 = 10px
        private const float PlaquePaddingX = 40f;
        private const float PlaqueHeightRatio = 1.6f;      // 글자 크기 대비 명판 높이 (위아래 여유)

        private Phase _phase = Phase.Waiting;
        private float _remaining;
        private float _openedAt;
        private Text _label;
        private CanvasGroup _group;
        private RectTransform _plaque;
        private float _shownAt;
        private int _shownSecond = -1;
        private float _popAt = float.NegativeInfinity;
        private float _popScale = 1f;
        private float _popSeconds = PopSeconds;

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

            _shownAt = Time.unscaledTime;
            FitPlaque(string.Format(HoldingFormat, Mathf.CeilToInt(_remaining)));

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

                    ShowSecond(Mathf.CeilToInt(_remaining));
                    break;

                case Phase.Open:
                    UpdateOpen();
                    break;
            }

            Animate();
        }

        // 초가 바뀔 때만 글자를 바꾸고 팝한다. 마지막 몇 초는 붉게, 더 크게
        private void ShowSecond(int second)
        {
            if (second == _shownSecond)
            {
                return;
            }

            _shownSecond = second;
            bool urgent = second <= UrgentSeconds;
            _label.text = string.Format(HoldingFormat, second);
            _label.color = urgent ? Color.Lerp(_holdingColor, UIKit.Theme.HudRed, UrgentColorBlend) : _holdingColor;
            Pop(urgent ? UrgentPopScale : PopScale, PopSeconds);
        }

        // 명판 크기는 시작할 때 한 번만 정한다: 가장 긴 숫자(시작 시간)의 문구와 열림 문구 중 긴 쪽.
        // 자릿수가 줄거나 열림 문구로 바뀌어도 판이 출렁이지 않는다
        private void FitPlaque(string longestHolding)
        {
            _label.text = OpenText;
            float width = _label.preferredWidth;
            _label.text = longestHolding;
            width = Mathf.Max(width, _label.preferredWidth);
            _plaque.sizeDelta = new Vector2(width + PlaquePaddingX * 2f, _fontSize * PlaqueHeightRatio);
        }

        private void Pop(float scale, float seconds)
        {
            _popAt = Time.unscaledTime;
            _popScale = scale;
            _popSeconds = seconds;
        }

        // 등장(페이드 + 살짝 커짐), 팝, 열린 뒤 페이드 아웃
        private void Animate()
        {
            if (_label == null || !_label.gameObject.activeInHierarchy)
            {
                return;
            }

            float now = Time.unscaledTime;
            float enter = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((now - _shownAt) / EnterSeconds));
            float alpha = enter;
            if (_phase == Phase.Open)
            {
                alpha *= 1f - Mathf.Clamp01((now - _openedAt - _openTextSeconds) / ExitSeconds);
            }

            _group.alpha = alpha;
            // 명판은 등장 때만 살짝 커지고, 팝은 글자만 튄다 (판은 차분하게)
            _plaque.localScale = Vector3.one * Mathf.Lerp(EnterStartScale, 1f, enter);
            float pop = 1f - Mathf.Clamp01((now - _popAt) / _popSeconds);
            _label.rectTransform.localScale = Vector3.one * (1f + (_popScale - 1f) * pop * pop);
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
                Pop(OpenPopScale, OpenPopSeconds);
            }

            Debug.Log("[EscapeHoldout] 탈출구 열림", this);
            Opened?.Invoke(this);
            GameEvents.RaiseGimmickEnded(GimmickKind.EscapeHold, true);
        }

        // 안내 글자는 잠시 보여 준 뒤 흐려지며 숨긴다 (흐려지는 것은 Animate가 한다)
        private void UpdateOpen()
        {
            float elapsed = Time.unscaledTime - _openedAt;
            if (_label != null && elapsed > _openTextSeconds + ExitSeconds)
            {
                _group.gameObject.SetActive(false);
            }
        }

        // 클릭을 받지 않는 오버레이 캔버스에 청동 명판과 글자를 만든다. 명판은 글자 크기에 딱 맞는 얇은 띠라 플레이 화면을 거의 가리지 않는다
        private Text CreateLabel()
        {
            UIKit.CreateCanvas("EscapeHoldoutCanvas", transform, _sortingOrder, out _group);
            _group.alpha = 0f;
            _group.blocksRaycasts = false;
            _group.interactable = false;
            Transform root = _group.transform;

            // 글자 윗변이 예전과 같은 자리(_offset)에 오게 하고, 팝은 가운데를 기준으로 커지게 한다
            float height = _fontSize * 1.5f;
            Vector2 center = _offset + new Vector2(0f, -height * 0.5f);
            var anchor = new Vector2(0.5f, 1f);

            _plaque = new GameObject("Plaque", typeof(RectTransform)).GetComponent<RectTransform>();
            _plaque.SetParent(root, false);
            UIKit.Place(_plaque, anchor, center, new Vector2(_fontSize * 8f, _fontSize * PlaqueHeightRatio));
            Image back = UIKit.CreateImage("Back", _plaque, null, PlaqueBackColor);
            UIKit.Stretch(back.rectTransform);
            Sprite card = Resources.Load<Sprite>("UILevelUpCard");
            if (card != null)
            {
                Image rim = UIKit.CreateImage("Rim", _plaque, card, PlaqueRimColor);
                rim.type = Image.Type.Sliced;
                rim.fillCenter = false;   // 테두리만. 가운데는 반투명 바탕이 비친다
                rim.pixelsPerUnitMultiplier = PlaqueFrameMultiplier;
                UIKit.Stretch(rim.rectTransform);
            }

            Text text = UIKit.CreateText("Countdown", _plaque, string.Empty, _fontSize, _holdingColor, FontStyle.Bold);
            if (_font != null)
            {
                text.font = _font;
            }

            UIKit.Place(text.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(800f, height));
            text.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            // 새긴 글자 그림자 (레벨업 카드 Engrave와 같은 값)
            Shadow engrave = text.gameObject.AddComponent<Shadow>();
            engrave.effectColor = new Color(0f, 0f, 0f, 0.9f);
            engrave.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }
    }
}
