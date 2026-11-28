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
        // 숫자가 주인공: "탈출구 개방까지"는 작은 뼈색, 숫자는 크게 (문구는 그대로, 크기만 나눈다)
        private const float NumberSizeRatio = 1.4f;        // _fontSize 대비 숫자 크기
        private const float PrefixSizeRatio = 0.6f;        // _fontSize 대비 앞 문구 크기
        private const float PrefixAlpha = 0.85f;
        // 띠: 네모 틀 대신 양끝으로 사라지는 반투명 띠 + 위아래 가는 금속 선 + 양끝 창끝 장식 (뒤 플레이 화면이 비친다)
        private static readonly Color BandColor = new Color(0.06f, 0.05f, 0.045f, 0.72f);
        private const float BandPaddingX = 46f;            // 글자 양옆 여백 (띠가 양끝에서 흐려지는 몫 포함)
        private const float BandHeightRatio = 1.12f;       // 숫자 크기 대비 띠 높이 (선이 글자에 바짝 붙게)
        private const float MetalLineHeight = 2f;
        private const float CapWidth = 22f;                // 양끝 창끝 장식 (가로로 긴 마름모)
        private const float CapHeight = 12f;
        private const float CapGap = 12f;                  // 글자 끝과 장식 사이
        // 선·장식은 숫자 색을 어두운 금속색으로 눌러 쓴다: 금색 숫자엔 금빛 청동, 붉은 숫자엔 붉은 금속, 열림 초록엔 초록빛 금속
        private static readonly Color MetalShadow = new Color(0.22f, 0.15f, 0.09f, 1f);
        private const float LineDarken = 0.45f;
        private const float CapDarken = 0.2f;

        private Phase _phase = Phase.Waiting;
        private float _remaining;
        private float _openedAt;
        private Text _label;    // 숫자 (열린 뒤에는 열림 문구)
        private Text _prefix;   // "탈출구 개방까지"
        private RectTransform _content;   // 앞 문구 + 숫자 묶음 (팝은 묶음 전체에)
        private CanvasGroup _group;
        private RectTransform _plaque;
        private readonly System.Collections.Generic.List<Image> _lines = new System.Collections.Generic.List<Image>();
        private readonly System.Collections.Generic.List<Image> _caps = new System.Collections.Generic.List<Image>();
        private const float PrefixGap = 12f;   // 앞 문구와 숫자 사이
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

        // HoldingFormat("탈출구 개방까지 {0}")의 문구를 그대로 쓰되, 앞 문구와 숫자를 따로 그린다.
        // 한 줄에 크기를 섞으면 바닥선이 맞춰져 작은 앞 문구가 아래로 처지므로, 두 글자 칸을 각각 띠의 세로 가운데에 둔다
        private void SetHolding(int second)
        {
            _prefix.text = HoldingFormat.Replace("{0}", string.Empty).TrimEnd();
            _label.text = second.ToString();
            _label.fontSize = NumberSize;
            Arrange();
        }

        private void SetOpen()
        {
            _prefix.text = string.Empty;
            _label.text = OpenText;
            _label.fontSize = _fontSize;
            Arrange();
        }

        // 앞 문구 + 간격 + 숫자 묶음을 띠 가로 가운데에 놓는다. 묶음 폭을 돌려준다
        private float Arrange()
        {
            float prefixWidth = string.IsNullOrEmpty(_prefix.text) ? 0f : _prefix.preferredWidth;
            float numberWidth = _label.preferredWidth;
            float gap = prefixWidth > 0f ? PrefixGap : 0f;
            float total = prefixWidth + gap + numberWidth;
            _prefix.rectTransform.anchoredPosition = new Vector2(-total * 0.5f + prefixWidth * 0.5f, 0f);
            _label.rectTransform.anchoredPosition = new Vector2(total * 0.5f - numberWidth * 0.5f, 0f);
            return total;
        }

        // 띠 크기는 시작할 때 한 번만 정한다: 가장 긴 숫자(시작 시간)의 묶음과 열림 문구 중 긴 쪽.
        // 자릿수가 줄거나 열림 문구로 바뀌어도 띠가 출렁이지 않는다
        private void FitPlaque(int longestSecond)
        {
            SetOpen();
            float width = Arrange();
            SetHolding(longestSecond);
            width = Mathf.Max(width, Arrange());
            _plaque.sizeDelta = new Vector2(width + BandPaddingX * 2f, NumberSize * BandHeightRatio);
        }

        private int NumberSize => Mathf.RoundToInt(_fontSize * NumberSizeRatio);

        // 숫자(또는 열림 문구) 색을 바꾸고, 선·장식을 그 색의 금속 톤으로 맞춘다
        private void SetNumberColor(Color color)
        {
            _label.color = color;
            Color line = Color.Lerp(color, MetalShadow, LineDarken);
            foreach (Image image in _lines)
            {
                image.color = line;
            }

            Color cap = Color.Lerp(color, MetalShadow, CapDarken);
            foreach (Image image in _caps)
            {
                image.color = cap;
            }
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
            _content.localScale = Vector3.one * (1f + (_popScale - 1f) * pop * pop);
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

        private static Sprite _bandSprite;
        private static Sprite _capSprite;

        // 가로로 양끝이 부드럽게 사라지는 띠 (가운데가 가장 진하다)
        private static Color BandPixel(float u, float v)
        {
            float edge = 1f - Mathf.SmoothStep(0.55f, 1f, Mathf.Abs(u));
            return new Color(1f, 1f, 1f, edge);
        }

        // 양끝 창끝 장식 (가로로 늘려 쓰는 마름모): 어두운 테두리 + 위쪽이 밝은 금속 면
        private static Color CapPixel(float u, float v)
        {
            float d = Mathf.Abs(u) + Mathf.Abs(v);
            float alpha = Mathf.Clamp01((1f - d) / 0.08f);
            float rim = Mathf.Clamp01((d - 0.62f) / 0.25f);
            float face = Mathf.Lerp(0.85f, 1.35f, Mathf.Clamp01(0.5f + 0.5f * v));
            float shade = Mathf.Lerp(face, 0.35f, rim);
            return new Color(shade, shade, shade, alpha);
        }

        // 클릭을 받지 않는 오버레이 캔버스에 띠와 글자를 만든다. 네모 틀로 감싸지 않고 양끝 장식만 둬 플레이 화면을 덜 가린다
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

            _bandSprite ??= UI_StarShine.DrawSprite(64, BandPixel);
            _capSprite ??= UI_StarShine.DrawSprite(32, CapPixel);
            _plaque = new GameObject("Band", typeof(RectTransform)).GetComponent<RectTransform>();
            _plaque.SetParent(root, false);
            UIKit.Place(_plaque, anchor, center, new Vector2(_fontSize * 8f, NumberSize * BandHeightRatio));
            Image back = UIKit.CreateImage("Back", _plaque, _bandSprite, BandColor);
            UIKit.Stretch(back.rectTransform);
            // 위아래 가는 청동 선 (띠와 같이 양끝에서 사라진다)
            foreach (float edge in new[] { 1f, 0f })
            {
                Image line = UIKit.CreateImage(edge > 0.5f ? "TopLine" : "BottomLine", _plaque, _bandSprite, Color.white);
                _lines.Add(line);
                RectTransform lineRect = line.rectTransform;
                lineRect.anchorMin = new Vector2(0f, edge);
                lineRect.anchorMax = new Vector2(1f, edge);
                lineRect.pivot = new Vector2(0.5f, edge);
                lineRect.sizeDelta = new Vector2(0f, MetalLineHeight);
                lineRect.anchoredPosition = Vector2.zero;
            }

            // 양끝 창끝 장식: 글자 끝에서 CapGap만큼 바깥 (띠 끝에서 안쪽으로 잰다)
            foreach (float side in new[] { -1f, 1f })
            {
                Image cap = UIKit.CreateImage("Cap", _plaque, _capSprite, Color.white);
                _caps.Add(cap);
                RectTransform capRect = cap.rectTransform;
                capRect.anchorMin = capRect.anchorMax = new Vector2(side < 0f ? 0f : 1f, 0.5f);
                capRect.pivot = new Vector2(0.5f, 0.5f);
                capRect.sizeDelta = new Vector2(CapWidth, CapHeight);
                capRect.anchoredPosition = new Vector2(-side * (BandPaddingX - CapGap - CapWidth * 0.5f), 0f);
            }

            _content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            _content.SetParent(_plaque, false);
            UIKit.Stretch(_content);

            Color prefixColor = UIKit.Theme.Text;
            prefixColor.a = PrefixAlpha;
            _prefix = CreateLine("Prefix", Mathf.RoundToInt(_fontSize * PrefixSizeRatio), prefixColor, height);
            _label = CreateLine("Countdown", NumberSize, _holdingColor, height);
            SetNumberColor(_holdingColor);
            return _label;
        }

        // 띠 세로 가운데에 놓이는 글자 한 칸 (외곽선 + 새긴 그림자)
        private Text CreateLine(string objectName, int size, Color color, float height)
        {
            Text text = UIKit.CreateText(objectName, _content, string.Empty, size, color, FontStyle.Bold);
            if (_font != null)
            {
                text.font = _font;
            }

            UIKit.Place(text.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(800f, height));
            // 줄 높이가 칸보다 커도 잘리지 않게 (기본값 Truncate는 넘치는 줄을 통째로 그리지 않는다)
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            // 새긴 글자 그림자 (레벨업 카드 Engrave와 같은 값)
            Shadow engrave = text.gameObject.AddComponent<Shadow>();
            engrave.effectColor = new Color(0f, 0f, 0f, 0.9f);
            engrave.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }
    }
}
