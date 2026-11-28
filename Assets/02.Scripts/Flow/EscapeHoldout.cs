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
        private const float PopScale = 1.08f;          // 고비마다 한 번 (원본 느낌을 해치지 않게 작게)
        private static readonly int[] MilestoneSeconds = { 120, 90, 60, 30, 10 };
        private const float UrgentSeconds = 5f;        // 이 초부터 붉게 강조
        private const float UrgentPopScale = 1.2f;
        private const float UrgentColorBlend = 0.6f;   // 대기 금색에 HUD 빨강을 섞는 정도
        private const float OpenPopSeconds = 0.32f;
        private const float OpenPopScale = 1.25f;
        private static readonly Color ShadeColor = new Color(0f, 0f, 0f, 0.4f);   // 밝은 벽에서도 읽히게 하는 옅은 그늘
        // 원본 글자에 양옆 작은 마름모만 더한다. 마름모는 글자 끝에 붙어 함께 팝하고, 색은 글자 색을 조금 어둡게 따라간다
        private const float CapSize = 12f;
        private const float CapGap = 14f;              // 글자 끝과 마름모 사이
        private static readonly Color MetalShadow = new Color(0.22f, 0.15f, 0.09f, 1f);
        private const float CapDarken = 0.2f;
        private static Sprite _capSprite;
        private readonly System.Collections.Generic.List<Image> _caps = new System.Collections.Generic.List<Image>();

        private Phase _phase = Phase.Waiting;
        private float _remaining;
        private float _openedAt;
        private Text _label;
        private CanvasGroup _group;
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
            SetLabel(string.Format(HoldingFormat, second),
                urgent ? Color.Lerp(_holdingColor, UIKit.Theme.HudRed, UrgentColorBlend) : _holdingColor);
            // 150초 내내 매초 튀면 시선을 빼앗으므로, 평소엔 숫자만 조용히 바꾸고 고비(120·90·60·30·10초)와 마지막 5초만 팝한다
            if (urgent)
            {
                Pop(UrgentPopScale, PopSeconds);
            }
            else if (System.Array.IndexOf(MilestoneSeconds, second) >= 0)
            {
                Pop(PopScale, PopSeconds);
            }
        }

        // 글자와 색을 바꾸고, 양옆 마름모를 새 글자 끝에 붙이며 색을 맞춘다
        private void SetLabel(string content, Color color)
        {
            _label.text = content;
            _label.color = color;
            float half = _label.preferredWidth * 0.5f + CapGap + CapSize * 0.5f;
            Color cap = Color.Lerp(color, MetalShadow, CapDarken);
            for (int i = 0; i < _caps.Count; i++)
            {
                _caps[i].rectTransform.anchoredPosition = new Vector2(i == 0 ? -half : half, 0f);
                _caps[i].color = cap;
            }
        }

        // 작은 마름모: 어두운 테두리 + 위쪽이 밝은 금속 면
        private static Color CapPixel(float u, float v)
        {
            float d = Mathf.Abs(u) + Mathf.Abs(v);
            float alpha = Mathf.Clamp01((1f - d) / 0.08f);
            float rim = Mathf.Clamp01((d - 0.62f) / 0.25f);
            float face = Mathf.Lerp(0.85f, 1.35f, Mathf.Clamp01(0.5f + 0.5f * v));
            return new Color(Mathf.Lerp(face, 0.35f, rim), Mathf.Lerp(face, 0.35f, rim), Mathf.Lerp(face, 0.35f, rim), alpha);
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
            float pop = 1f - Mathf.Clamp01((now - _popAt) / _popSeconds);
            float scale = Mathf.Lerp(EnterStartScale, 1f, enter) * (1f + (_popScale - 1f) * pop * pop);
            _label.rectTransform.localScale = Vector3.one * scale;
        }

        private void Open()
        {
            _remaining = 0f;
            _phase = Phase.Open;
            _openedAt = Time.unscaledTime;
            if (_label != null)
            {
                SetLabel(OpenText, _openColor);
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

        // 클릭을 받지 않는 오버레이 캔버스에 그늘과 글자를 만든다. 튜토리얼 카드처럼 둥근 그늘 위에 외곽선 글자를 얹어 벽 무늬 위에서도 읽히게 한다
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

            Image shade = UIKit.CreateImage("Shade", root, UIKit.SoftGlow, ShadeColor);
            UIKit.Place(shade.rectTransform, anchor, center, new Vector2(_fontSize * 12f, height * 1.6f));

            Text text = UIKit.CreateText("Countdown", root, string.Empty, _fontSize, _holdingColor, FontStyle.Bold);
            if (_font != null)
            {
                text.font = _font;
            }

            UIKit.Place(text.rectTransform, anchor, center, new Vector2(800f, height));
            text.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            // 새긴 글자 그림자 (레벨업 카드 Engrave와 같은 값)
            Shadow engrave = text.gameObject.AddComponent<Shadow>();
            engrave.effectColor = new Color(0f, 0f, 0f, 0.9f);
            engrave.effectDistance = new Vector2(1.5f, -1.5f);

            _capSprite ??= UI_StarShine.DrawSprite(32, CapPixel);
            for (int i = 0; i < 2; i++)
            {
                Image cap = UIKit.CreateImage("Cap", text.rectTransform, _capSprite, Color.white);
                UIKit.Place(cap.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(CapSize, CapSize));
                _caps.Add(cap);
            }

            return text;
        }
    }
}
