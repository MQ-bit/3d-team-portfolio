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
        // 세로 쌓기 (타이머 게임들의 흔한 형태): 위에 작은 "탈출구 개방까지", 아래 큰 숫자, 그 밑에 양끝 마름모가 달린 짧은 청동 선.
        // 판·띠가 없어 플레이 화면을 가장 덜 가린다. 문구는 그대로, 줄과 크기만 나눈다
        private const float NumberSizeRatio = 1.4f;        // _fontSize 대비 숫자 크기
        private const float PrefixSizeRatio = 0.6f;        // _fontSize 대비 앞 문구 크기
        private const float PrefixAlpha = 0.85f;
        private const float LineGap = 2f;                  // 숫자와 아래 선 사이
        // 선·마름모는 숫자 색을 어둡게 눌러 금속 톤으로 쓴다: 금색 숫자엔 금빛 청동, 붉은 숫자엔 붉은 금속, 열림 초록엔 초록빛 금속
        private static readonly Color MetalShadow = new Color(0.22f, 0.15f, 0.09f, 1f);
        private const float LineDarken = 0.45f;   // 선: 숫자 색에서 어두운 금속색으로 섞는 정도
        private const float CapDarken = 0.25f;    // 마름모: 선보다 덜 눌러 숫자 색에 더 가깝게
        private const float LineAlpha = 0.9f;
        private const float UnderlinePaddingX = 28f;       // 가장 긴 글자 양옆으로 선이 더 나가는 길이
        private const float BronzeLineHeight = 2f;
        private const float CapSize = 12f;                 // 선 양끝 마름모 크기

        private Phase _phase = Phase.Waiting;
        private float _remaining;
        private float _openedAt;
        private Text _label;    // 숫자 (열린 뒤에는 열림 문구). 팝은 이 줄만
        private Text _prefix;   // "탈출구 개방까지"
        private RectTransform _underline;
        private Image _line;
        private readonly System.Collections.Generic.List<Image> _caps = new System.Collections.Generic.List<Image>();
        private CanvasGroup _group;
        private RectTransform _plaque;   // 전체 묶음 (등장 때 살짝 커진다)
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
            FitPlaque(Mathf.CeilToInt(_remaining));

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
            SetHolding(second);
            // 붉은 강조는 숫자에만 (앞 문구는 뼈색 그대로)
            SetNumberColor(urgent ? Color.Lerp(_holdingColor, UIKit.Theme.HudRed, UrgentColorBlend) : _holdingColor);
            Pop(urgent ? UrgentPopScale : PopScale, PopSeconds);
        }

        // HoldingFormat("탈출구 개방까지 {0}")의 문구를 그대로 쓰되, 앞 문구는 윗줄에 작게, 숫자는 아랫줄에 크게 그린다
        private void SetHolding(int second)
        {
            _prefix.text = HoldingFormat.Replace("{0}", string.Empty).TrimEnd();
            _label.text = second.ToString();
            _label.fontSize = NumberSize;
        }

        // 열리면 윗줄을 비우고 숫자 자리에 열림 문구를 둔다 (아래 선은 그대로)
        private void SetOpen()
        {
            _prefix.text = string.Empty;
            _label.text = OpenText;
            _label.fontSize = _fontSize;
        }

        // 숫자(또는 열림 문구) 색을 바꾸고, 선·마름모를 그 색의 금속 톤으로 맞춘다
        private void SetNumberColor(Color color)
        {
            _label.color = color;
            Color line = Color.Lerp(color, MetalShadow, LineDarken);
            line.a = LineAlpha;
            _line.color = line;
            Color cap = Color.Lerp(color, MetalShadow, CapDarken);
            foreach (Image image in _caps)
            {
                image.color = cap;
            }
        }

        // 아래 선 길이는 시작할 때 한 번만 정한다: 앞 문구·가장 긴 숫자·열림 문구 중 가장 넓은 것 + 양옆 여유.
        // 자릿수가 줄거나 열림 문구로 바뀌어도 선이 출렁이지 않는다
        private void FitPlaque(int longestSecond)
        {
            SetOpen();
            float width = _label.preferredWidth;
            SetHolding(longestSecond);
            width = Mathf.Max(width, Mathf.Max(_prefix.preferredWidth, _label.preferredWidth));
            _underline.sizeDelta = new Vector2(width + UnderlinePaddingX * 2f, BronzeLineHeight);
        }

        private int NumberSize => Mathf.RoundToInt(_fontSize * NumberSizeRatio);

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
            // 묶음은 등장 때만 살짝 커지고, 팝은 숫자 줄만 튄다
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
                SetOpen();
                SetNumberColor(_openColor);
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

        private static Sprite _capSprite;

        // 선 양끝 마름모: 가장자리는 진하고 가운데는 살짝 밝다
        private static Color CapPixel(float u, float v)
        {
            float d = Mathf.Abs(u) + Mathf.Abs(v);
            float alpha = Mathf.Clamp01((1f - d) / 0.12f);
            float shade = Mathf.Lerp(0.55f, 1.15f, 1f - d);
            return new Color(shade, shade, shade, alpha);
        }

        // 클릭을 받지 않는 오버레이 캔버스에 세로로 쌓은 글자와 아래 선을 만든다. 윗변은 예전 글자와 같은 자리(_offset)다
        private Text CreateLabel()
        {
            UIKit.CreateCanvas("EscapeHoldoutCanvas", transform, _sortingOrder, out _group);
            _group.alpha = 0f;
            _group.blocksRaycasts = false;
            _group.interactable = false;

            int prefixSize = Mathf.RoundToInt(_fontSize * PrefixSizeRatio);
            float prefixHeight = prefixSize * 1.35f;
            float numberHeight = NumberSize * 1.15f;
            var top = new Vector2(0.5f, 1f);

            _plaque = new GameObject("Countdown", typeof(RectTransform)).GetComponent<RectTransform>();
            _plaque.SetParent(_group.transform, false);
            _plaque.anchorMin = _plaque.anchorMax = _plaque.pivot = top;
            _plaque.anchoredPosition = _offset;
            _plaque.sizeDelta = new Vector2(800f, prefixHeight + numberHeight + LineGap + CapSize);

            Color prefixColor = UIKit.Theme.Text;
            prefixColor.a = PrefixAlpha;
            _prefix = CreateLine("Prefix", prefixSize, prefixColor, -prefixHeight * 0.5f, prefixHeight);
            Text number = CreateLine("Number", NumberSize, _holdingColor, -(prefixHeight + numberHeight * 0.5f), numberHeight);

            // 숫자 밑 짧은 청동 선 + 양끝 마름모 (길이는 FitPlaque가 정한다)
            _capSprite ??= UI_StarShine.DrawSprite(32, CapPixel);
            _line = UIKit.CreateImage("Underline", _plaque, null, Color.white);
            _underline = _line.rectTransform;
            _underline.anchorMin = _underline.anchorMax = top;
            _underline.pivot = new Vector2(0.5f, 0.5f);
            _underline.anchoredPosition = new Vector2(0f, -(prefixHeight + numberHeight + LineGap + BronzeLineHeight * 0.5f));
            _underline.sizeDelta = new Vector2(_fontSize * 6f, BronzeLineHeight);
            foreach (float side in new[] { 0f, 1f })
            {
                Image cap = UIKit.CreateImage("Cap", _underline, _capSprite, Color.white);
                _caps.Add(cap);
                RectTransform capRect = cap.rectTransform;
                capRect.anchorMin = capRect.anchorMax = new Vector2(side, 0.5f);
                capRect.pivot = new Vector2(0.5f, 0.5f);
                capRect.anchoredPosition = Vector2.zero;
                capRect.sizeDelta = new Vector2(CapSize, CapSize);
            }

            _label = number;
            SetNumberColor(_holdingColor);
            return number;
        }

        // 묶음 윗변에서 y만큼 내려온 자리에 가로 가운데로 놓이는 글자 한 줄 (외곽선 + 새긴 그림자)
        private Text CreateLine(string objectName, int size, Color color, float y, float height)
        {
            Text text = UIKit.CreateText(objectName, _plaque, string.Empty, size, color, FontStyle.Bold);
            if (_font != null)
            {
                text.font = _font;
            }

            UIKit.Place(text.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(800f, height));
            text.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            // 새긴 글자 그림자 (레벨업 카드 Engrave와 같은 값)
            Shadow engrave = text.gameObject.AddComponent<Shadow>();
            engrave.effectColor = new Color(0f, 0f, 0f, 0.9f);
            engrave.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }
    }
}
