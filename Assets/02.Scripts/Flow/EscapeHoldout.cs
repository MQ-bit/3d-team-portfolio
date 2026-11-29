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
    /// 화면: 시작·열림만 원래 자리(_offset)에 크게 알리고, 버티는 동안은 미니맵 바로 밑에 작게, 마지막 10초는 다시 원래 자리에 크게 둔다 (긴 대기를 가운데에 두면 전투 시야를 가린다).
    /// EscapeZone과 같은 오브젝트에 붙인다. 이 컴포넌트가 없으면 EscapeZone은 예전처럼 바로 탈출시킨다.
    /// </summary>
    public class EscapeHoldout : MonoBehaviour
    {
        private const string HoldingFormat = "탈출구 개방까지 {0}";
        private const string OpenText = "탈출구가 열렸다!";

        [Tooltip("버티기 시간을 읽는다 (06.ScriptableObjects/Rules/CombatRules)")]
        [SerializeField] private CombatRulesData _rules;
        // 아래는 연출 값이다 (게임플레이 수치 아님)
        [Tooltip("비우면 테마 글꼴(UIKit.Font)")]
        [SerializeField] private Font _font;
        [SerializeField] private int _fontSize = 40;
        [Tooltip("시작·열림 알림의 화면 위 가운데 기준 위치 (1920×1080 기준 px)")]
        [SerializeField] private Vector2 _offset = new Vector2(0f, -124f);
        [Tooltip("숫자 색에 조금 섞는 따뜻한 기운 (기본은 HUD 뼈색)")]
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

        // ---- 연출 (게임플레이 수치 아님, 실제 시간). 레벨업 카드 등장·구슬 % 팝과 같은 말씨
        private const float EnterSeconds = 0.24f;
        private const float EnterStartScale = 0.93f;
        private const float BannerHoldSeconds = 1.8f;     // 시작 알림을 원래 자리에 보여 주는 시간
        private const float BannerMoveSeconds = 0.45f;    // 시작 알림이 미니맵 밑으로 줄어들며 날아가는 시간
        private const float BannerEndScale = 0.35f;
        private const float BannerSizeRatio = 1.4f;       // _fontSize 대비 알림 글자 크기
        private const float ExitSeconds = 0.5f;
        private const float TrackerExitSeconds = 0.3f;
        private const float PopSeconds = 0.18f;
        private const float PopScale = 1.12f;             // 고비마다 한 번
        private static readonly int[] MilestoneSeconds = { 120, 90, 60, 30 };   // 150초 내내 매초 튀지 않게 고비에만
        private const int FinalSeconds = 10;              // 이 초부터 다시 원래 자리에 크게 (매초 팝)
        private const float StampSeconds = 0.22f;         // 마지막 10초 알림이 크게 나타나 제 크기로 내려앉는 시간
        private const float StampStartScale = 1.4f;
        // 마지막 10초는 1초 남을 때까지 매초 조금씩 세진다 (10초 값 → 1초 값). 5초에 한 번에 바뀌지 않고 점점 조여 온다
        private const float FinalPopMin = 1.08f;
        private const float FinalPopMax = 1.38f;
        private const float FinalRestScaleMax = 1.18f;    // 팝 사이에 쉬는 크기도 점점 커진다
        private const float FinalShakeMax = 7f;           // 팝 순간 좌우 떨림 (px), 팝과 함께 잦아든다
        private const float FinalShakeSpeed = 70f;
        private const float FinalShadeMax = 0.72f;        // 뒤 그늘이 점점 짙어진다 (평소 0.45)
        private const float OpenPopSeconds = 0.32f;
        private const float OpenPopScale = 1.25f;
        private const float OpenWordRatio = 1.1f;         // 열림 뼈 글자 그림 높이 (알림 칸 높이 대비)

        // 색: 노란 금색 대신 HUD 글자와 같은 따뜻한 뼈색, 장식·막대는 청동 (어두운 돌·청동 톤의 던전에 맞춘다)
        private const float WarmBlend = 0.2f;             // 뼈색에 _holdingColor를 섞는 정도
        private const float UrgentBlend = 0.7f;           // 뼈색에 HUD 빨강을 섞는 정도
        private const float OpenToBone = 0.45f;           // 열림 민트를 뼈색 쪽으로 눌러 차분하게
        private static readonly Color Bronze = new Color(0.78f, 0.6f, 0.38f);
        private static readonly Color BarBack = new Color(0.12f, 0.1f, 0.08f, 1f);
        private static readonly Color BannerShade = new Color(0f, 0f, 0f, 0.45f);

        // 미니맵 밑 표시: 따로 박스를 두지 않고 미니맵(HUD_Canvas MiniMap: 오른쪽 위 -20,-12, UI_MinimapStyle이 300×210으로 키움, 아래 가로 뼈 포함 -232까지) 바로 밑에 글자와 가는 막대만 붙여
        // 미니맵의 일부처럼 보이게 한다. shortcut: 미니맵 자리를 숫자로 맞췄다. 미니맵 크기·자리가 바뀌면 같이 옮긴다
        private static readonly Vector2 TrackerPosition = new Vector2(-20f, -238f);
        private static readonly Vector2 TrackerSize = new Vector2(300f, 46f);
        private static readonly Color TrackerShade = new Color(0f, 0f, 0f, 0.5f);
        private const int TrackerLabelSize = 18;
        private const int TrackerTimeSize = 26;
        private const float TrackerBarHeight = UI_SideStack.BarHeight;   // 습격 진행 막대와 같은 두께

        private Phase _phase = Phase.Waiting;
        private float _trackerTop = UI_SideStack.Top;   // 미니맵 밑 줄 자리 (먼저 뜬 줄 순서로 쌓인다, UI_SideStack)
        private const float SideSlideSpeed = 10f;
        private float _remaining;
        private float _openedAt;
        private float _shownAt;
        private float _finalAt = float.PositiveInfinity;   // 마지막 10초에 들어선 순간 (이때부터 다시 가운데로)
        private float _finalLevel;                          // 마지막 10초의 세기: 10초 0 → 1초 1
        private int _shownSecond = -1;
        private float _popAt = float.NegativeInfinity;
        private float _popScale = 1f;
        private float _popSeconds = PopSeconds;
        private RectTransform _popTarget;

        private CanvasGroup _group;
        private RectTransform _bannerRoot;
        private Text _banner;
        private Image _bannerArt;   // 열림 알림 뼈 글자 그림 (Resources/Word_ExitOpen_EN, 영어 EXIT OPEN!). 카운트다운 동안은 끄고 글자를 쓴다
        private Image _bannerShade;
        private CanvasGroup _bannerGroup;
        private CanvasGroup _trackerGroup;
        private RectTransform _tracker;
        private Text _trackerTime;
        private RectTransform _barFill;
        private Image _barFillImage;

        public bool IsHolding => _phase == Phase.Holding;
        public bool IsOpen => _phase == Phase.Open;

        /// <summary>남은 버티기 시간 (초). 시작 전에는 전체 시간.</summary>
        public float Remaining => _phase == Phase.Waiting ? HoldSeconds : _remaining;

        /// <summary>버티기를 시작한 순간 (레버·연출용). 적 증가 쪽은 GameEvents.GimmickStarted를 듣는다.</summary>
        public event Action<EscapeHoldout> HoldStarted;

        /// <summary>탈출구가 열린 순간.</summary>
        public event Action<EscapeHoldout> Opened;

        private float HoldSeconds => _rules != null ? _rules.EscapeHoldSeconds : 0f;

        private Color Bone => UIKit.Theme.Text;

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
            UI_SideStack.Set(this, true, TrackerSize.y);
            _trackerTop = UI_SideStack.TopOf(this);
            if (_group == null)
            {
                Build();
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

        private void OnDestroy()
        {
            UI_SideStack.Set(this, false, 0f);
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

        // 초가 바뀔 때만 글자를 바꾼다. 평소엔 조용히, 고비(120·90·60·30초)에 미니맵 밑 숫자만 한 번 팝한다.
        // 마지막 10초는 원래 자리에 크게 돌아와 매초 팝하고, 1초에 가까울수록 붉고 크고 세게
        private void ShowSecond(int second)
        {
            if (second == _shownSecond)
            {
                return;
            }

            _shownSecond = second;
            string time = FormatTime(second);
            UIKit.SetWord(_banner, _bannerArt, null, string.Format(HoldingFormat, time));
            _trackerTime.text = time;
            _finalLevel = second <= FinalSeconds ? Mathf.Clamp01((FinalSeconds - second) / (FinalSeconds - 1f)) : 0f;
            Color holding = Color.Lerp(Bone, _holdingColor, WarmBlend);
            Color urgentColor = Color.Lerp(Bone, UIKit.Theme.HudRed, UrgentBlend);
            _trackerTime.color = holding;
            _banner.color = Color.Lerp(holding, urgentColor, _finalLevel);
            _barFillImage.color = Color.Lerp(Bronze, UIKit.Theme.HudRed, _finalLevel);
            _bannerShade.color = new Color(BannerShade.r, BannerShade.g, BannerShade.b, Mathf.Lerp(BannerShade.a, FinalShadeMax, _finalLevel));
            if (second <= FinalSeconds)
            {
                if (float.IsPositiveInfinity(_finalAt))
                {
                    // 첫 초는 쿡 찍히는 등장(Animate)이 대신한다 (팝과 겹치면 지나치게 커진다)
                    _finalAt = Time.unscaledTime;
                    UI_SideStack.Set(this, false, 0f);   // 마지막 10초는 가운데로 돌아가므로 미니맵 밑 자리를 비운다
                }
                else
                {
                    Pop(_bannerRoot, Mathf.Lerp(FinalPopMin, FinalPopMax, _finalLevel), PopSeconds);
                }
            }
            else if (Array.IndexOf(MilestoneSeconds, second) >= 0)
            {
                Pop(_trackerTime.rectTransform, PopScale, PopSeconds);
            }
        }

        private static string FormatTime(int seconds) => $"{seconds / 60}:{seconds % 60:00}";

        private void Pop(RectTransform target, float scale, float seconds)
        {
            if (_popTarget != null && _popTarget != target)
            {
                _popTarget.localScale = Vector3.one;
            }

            _popTarget = target;
            _popAt = Time.unscaledTime;
            _popScale = scale;
            _popSeconds = seconds;
        }

        private void Animate()
        {
            if (_group == null || !_group.gameObject.activeInHierarchy)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (_phase == Phase.Open)
            {
                // 열림: 미니맵 밑 표시는 사라지고, 원래 자리에 열림 알림이 크게 떴다가 흐려진다
                float openAge = now - _openedAt;
                float openEnter = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(openAge / EnterSeconds));
                _bannerGroup.alpha = openEnter * (1f - Mathf.Clamp01((openAge - _openTextSeconds) / ExitSeconds));
                _bannerRoot.anchoredPosition = BannerCenter;
                // 마지막 1초와 같은 크기로 (작아지면 열림이 오히려 약해 보인다)
                _bannerRoot.localScale = Vector3.one * (Mathf.Lerp(EnterStartScale, 1f, openEnter) * FinalRestScaleMax);
                // 지금보다 밝아지지 않게: 마지막 10초에 이미 사라진 미니맵 밑 표시가 열림 순간 다시 번쩍 나타나지 않는다
                _trackerGroup.alpha = Mathf.Min(_trackerGroup.alpha, 1f - Mathf.Clamp01(openAge / TrackerExitSeconds));
            }
            else
            {
                _barFill.anchorMax = new Vector2(HoldSeconds > 0f ? 1f - _remaining / HoldSeconds : 1f, 1f);
                if (!float.IsPositiveInfinity(_finalAt))
                {
                    // 마지막 10초: 날아오지 않고 원래 자리에 크게 나타났다 제 크기로 쿡 내려앉는다. 미니맵 밑 표시는 그 자리에서 흐려진다
                    float stamp = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((now - _finalAt) / StampSeconds));
                    // 매초 팝 순간 좌우로 떨리고 팝과 함께 잦아든다. 떨림·쉬는 크기는 1초에 가까울수록 커진다
                    float tick = _popTarget == _bannerRoot ? 1f - Mathf.Clamp01((now - _popAt) / _popSeconds) : 0f;
                    float shake = Mathf.Sin((now - _popAt) * FinalShakeSpeed) * FinalShakeMax * _finalLevel * tick * tick;
                    _bannerGroup.alpha = stamp;
                    _bannerRoot.anchoredPosition = BannerCenter + new Vector2(shake, 0f);
                    _bannerRoot.localScale = Vector3.one * (Mathf.Lerp(StampStartScale, 1f, stamp) * Mathf.Lerp(1f, FinalRestScaleMax, _finalLevel));
                    _trackerGroup.alpha = 1f - Mathf.Clamp01((now - _finalAt) / TrackerExitSeconds);
                }
                else
                {
                    // 시작: 원래 자리에 크게 → 잠시 뒤 작아지며 미니맵 밑으로 날아가고, 그 자리에 미니맵 밑 표시가 나타난다
                    float age = now - _shownAt;
                    float enter = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / EnterSeconds));
                    float move = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((age - BannerHoldSeconds) / BannerMoveSeconds));
                    _bannerGroup.alpha = enter * (1f - move);
                    _bannerRoot.anchoredPosition = Vector2.Lerp(BannerCenter, TrackerCenterInBannerSpace(), move);
                    _bannerRoot.localScale = Vector3.one * (Mathf.Lerp(EnterStartScale, 1f, enter) * Mathf.Lerp(1f, BannerEndScale, move));
                    _trackerGroup.alpha = move;
                    // 미니맵 밑 줄 차례 자리 (먼저 뜬 줄이 위). 위 줄이 사라지면 부드럽게 올라간다
                    _trackerTop = Mathf.Lerp(_trackerTop, UI_SideStack.TopOf(this), 1f - Mathf.Exp(-SideSlideSpeed * Time.unscaledDeltaTime));
                    _tracker.anchoredPosition = new Vector2(TrackerPosition.x, _trackerTop) + new Vector2(0f, 8f * (1f - move));
                }
            }

            if (_popTarget != null)
            {
                float pop = 1f - Mathf.Clamp01((now - _popAt) / _popSeconds);
                _popTarget.localScale = (_popTarget == _bannerRoot ? _bannerRoot.localScale : Vector3.one) * (1f + (_popScale - 1f) * pop * pop);
            }
        }

        // 알림 글자 가운데: 윗변이 원래 글자와 같은 자리(_offset)
        private Vector2 BannerCenter => _offset + new Vector2(0f, -BannerHeight * 0.5f);

        private float BannerHeight => _fontSize * BannerSizeRatio * 1.5f;

        // 미니맵 밑 표시 가운데를 알림 기준(화면 위 가운데) 좌표로
        private Vector2 TrackerCenterInBannerSpace()
        {
            float halfWidth = ((RectTransform)_group.transform).rect.width * 0.5f;
            return new Vector2(halfWidth + TrackerPosition.x - TrackerSize.x * 0.5f, _trackerTop - TrackerSize.y * 0.5f);
        }

        private void Open()
        {
            _remaining = 0f;
            _phase = Phase.Open;
            UI_SideStack.Set(this, false, 0f);
            _openedAt = Time.unscaledTime;
            if (_group != null)
            {
                UIKit.SetWord(_banner, _bannerArt, "ExitOpen_EN", OpenText);   // 영어 EXIT OPEN! (금빛)
                _banner.color = Color.Lerp(_openColor, Bone, OpenToBone);
                _bannerShade.color = BannerShade;
                _barFill.anchorMax = Vector2.one;
                Pop(_bannerRoot, OpenPopScale, OpenPopSeconds);
            }

            Debug.Log("[EscapeHoldout] 탈출구 열림", this);
            Opened?.Invoke(this);
            GameEvents.RaiseGimmickEnded(GimmickKind.EscapeHold, true);
        }

        // 열림 알림을 잠시 보여 준 뒤 흐려지며 숨긴다 (흐려지는 것은 Animate가 한다)
        private void UpdateOpen()
        {
            float elapsed = Time.unscaledTime - _openedAt;
            if (_group != null && elapsed > _openTextSeconds + ExitSeconds)
            {
                _group.gameObject.SetActive(false);
            }
        }

        // 클릭을 받지 않는 오버레이 캔버스에 알림 글자와 미니맵 밑 표시를 만든다
        private void Build()
        {
            UIKit.CreateCanvas("EscapeHoldoutCanvas", transform, _sortingOrder, out _group);
            _group.blocksRaycasts = false;
            _group.interactable = false;
            Transform root = _group.transform;
            var top = new Vector2(0.5f, 1f);

            // 알림: 옅은 그늘 위 새긴 뼈색 글자
            _bannerRoot = new GameObject("Banner", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            _bannerRoot.SetParent(root, false);
            UIKit.Place(_bannerRoot, top, BannerCenter, new Vector2(900f, BannerHeight));
            _bannerGroup = _bannerRoot.GetComponent<CanvasGroup>();
            _bannerGroup.alpha = 0f;
            _bannerShade = UIKit.CreateImage("Shade", _bannerRoot, UIKit.SoftGlow, BannerShade);
            UIKit.Place(_bannerShade.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, BannerHeight * 1.5f));
            _banner = CreateText("Text", _bannerRoot, Mathf.RoundToInt(_fontSize * BannerSizeRatio), Color.Lerp(Bone, _holdingColor, WarmBlend));
            UIKit.Place(_banner.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, BannerHeight));
            _bannerArt = UIKit.CreateWordArt(_banner, BannerHeight * OpenWordRatio);

            // 미니맵 밑 표시: 박스 없이 옅은 그늘 위에 왼쪽 문구, 오른쪽 남은 시간, 맨 아래 미니맵 폭의 가는 막대
            _tracker = new GameObject("Tracker", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            _tracker.SetParent(root, false);
            _tracker.anchorMin = _tracker.anchorMax = _tracker.pivot = Vector2.one;
            _tracker.anchoredPosition = TrackerPosition;
            _tracker.sizeDelta = TrackerSize;
            _trackerGroup = _tracker.GetComponent<CanvasGroup>();
            _trackerGroup.alpha = 0f;
            Image trackerShade = UIKit.CreateImage("Shade", _tracker, UIKit.SoftGlow, TrackerShade);
            UIKit.Place(trackerShade.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(TrackerSize.x * 1.2f, TrackerSize.y * 1.6f));

            Text label = CreateText("Label", _tracker, TrackerLabelSize, Bone);
            label.text = HoldingFormat.Replace("{0}", string.Empty).TrimEnd();
            label.alignment = TextAnchor.MiddleLeft;
            SetCorner(label.rectTransform, new Vector2(0f, 1f), new Vector2(4f, -6f), new Vector2(160f, 30f));

            _trackerTime = CreateText("Time", _tracker, TrackerTimeSize, Bone);
            _trackerTime.alignment = TextAnchor.MiddleCenter;
            SetCorner(_trackerTime.rectTransform, Vector2.one, new Vector2(-4f, -4f), new Vector2(76f, 34f));

            Image barBack = UIKit.CreateImage("BarBack", _tracker, null, BarBack);
            RectTransform bar = barBack.rectTransform;
            bar.anchorMin = new Vector2(0f, 0f);
            bar.anchorMax = new Vector2(1f, 0f);
            bar.pivot = new Vector2(0.5f, 0f);
            bar.offsetMin = new Vector2(4f, 2f);
            bar.offsetMax = new Vector2(-4f, 2f + TrackerBarHeight);
            _barFillImage = UIKit.CreateImage("BarFill", bar, UIKit.BarFill, Bronze);   // 질감 있는 채움 (습격 진행 막대와 같다)
            _barFill = _barFillImage.rectTransform;
            _barFill.anchorMin = Vector2.zero;
            _barFill.anchorMax = new Vector2(0f, 1f);
            _barFill.offsetMin = _barFill.offsetMax = Vector2.zero;
        }

        // 테마 글꼴(또는 _font)로 새긴 그림자가 있는 굵은 글자 한 줄
        private Text CreateText(string objectName, Transform parent, int size, Color color)
        {
            Text text = UIKit.CreateText(objectName, parent, string.Empty, size, color, FontStyle.Bold);
            if (_font != null)
            {
                text.font = _font;
            }

            // 줄 높이가 칸보다 커도 잘리지 않게 (기본값 Truncate는 넘치는 줄을 통째로 그리지 않는다)
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            // 새긴 글자 그림자 (레벨업 카드 Engrave와 같은 값)
            Shadow engrave = text.gameObject.AddComponent<Shadow>();
            engrave.effectColor = new Color(0f, 0f, 0f, 0.9f);
            engrave.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }

        // 부모의 한 모서리(corner)를 기준으로, 그 모서리 쪽 가장자리를 offset만큼 띄워 놓는다
        private static void SetCorner(RectTransform rect, Vector2 corner, Vector2 offset, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = corner;
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
        }
    }
}
