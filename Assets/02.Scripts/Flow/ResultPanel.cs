using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 결과 화면 공통 모양 (11/23). 게임 오버(던전 씬, ResultScreen)와 탈출 성공(엔딩 씬, EndingResultScreen)이 같은 판을 쓴다.
    /// 어두운 막 위에 돌 테두리 판: 제목 · 한 줄 평 · 기록 네 칸(처치, 도달 레벨, 플레이 시간, 동료 점수) · [다시 하기] [재선택] (11/29: 직업 선택 → 재선택).
    /// 11/28: 구출한 동료 칸을 동료 점수(도움·동료 피격 비율로 매김)로 바꿨다. 점수 근거는 동료 점수 칸 이름 아래에 작게 적는다.
    /// 재료는 인게임 HUD와 같다 (테마의 HUD 톤: 돌 테두리·돌결 판·스킬 칸 테두리). 게임 오버 제목은 체력 구슬의 붉은색.
    /// 기록 칸은 차례로 떠오르며 숫자가 0부터 올라간다. 기록이 없는 칸은 "-"로 둔다.
    /// 모양은 UIKit 테마를 따르고, 실제 시간으로 움직인다 (시간이 멈춰 있어도 돈다). 값은 모두 연출 값이다.
    /// </summary>
    public class ResultPanel : MonoBehaviour
    {
        private const int SortingOrder = 100;   // HUD·컷신 위, 씬 전환 페이드 아래
        private const int TileCount = 4;
        private const float TileStagger = 0.12f;
        private const float CountUpSeconds = 0.8f;
        private static readonly Vector2 PanelSize = new Vector2(1000f, 600f);
        private const float PanelScale = 1.3f;      // 화면에 띄우는 배율 (1300×780)
        // 결말 글자 (판보다 먼저 혼자 찍힌 뒤, 위로 올라가 판의 제목이 된다. 연출 값)
        private const float SplashHoldSeconds = 0.9f;   // 찍히고 가운데 머무는 시간. 끝나면 올라가기 시작하고 판이 함께 뜬다
        private const float SplashStampSeconds = 0.25f;
        private const float SplashRiseSeconds = 0.45f;  // 판 제목 자리까지 올라가는 시간
        private const float SplashStartScale = 1.4f;
        private const float SplashTitleScale = 0.45f;   // 판 제목 자리에 앉았을 때 크기
        private const float TitleY = 200f;              // 판 안 제목 높이 (판 배율 적용 전)
        // 버튼을 누르면 판을 걷는 시간 (결말 글자는 바로 지운다). 씬 전환 검은 막보다 빠르게
        private const float CloseSeconds = 0.2f;
        private static readonly Vector2 SplashSize = new Vector2(1100f, 330f);
        private const float SplashRaise = 120f;         // 결말 글자(ESCAPED!·GAME OVER)를 화면 가운데보다 올리는 거리 (px)
        private const float DividerBoneHeight = 24f;     // 부제 밑 뼈 구분선 굵기 (폭은 판의 60%)
        private static readonly Vector2 TileSize = new Vector2(190f, 110f);
        private static readonly string[] TileLabels = { "처치", "도달 레벨", "플레이 시간", "동료 점수" };

        private CanvasGroup _group;
        private Image _titleGlow;
        private Image _divider;
        private Text _title;
        private Text _subtitle;
        private Text _scoreDetail;
        private readonly CanvasGroup[] _tiles = new CanvasGroup[TileCount];
        private readonly Text[] _values = new Text[TileCount];
        // 11/30 소리: 칸마다 떠오를 때 한 번, 숫자가 바뀔 때마다 짧게
        private readonly bool[] _tileSounded = new bool[TileCount];
        private readonly string[] _lastValues = new string[TileCount];
        private RunSummary _summary;
        private float _shownAt = -1f;
        private CanvasGroup _splashGroup;
        private Image _splash;
        private Image _splashShade;
        private float _splashAt;
        private float _closedAt = -1f;

        /// <summary>parent 아래에 결과 판을 만든다 (처음엔 숨김). 버튼 동작은 부르는 쪽이 정한다.</summary>
        public static ResultPanel Create(Transform parent, UnityAction onRestart, UnityAction onClassSelect)
        {
            var go = new GameObject(nameof(ResultPanel), typeof(RectTransform));
            go.transform.SetParent(parent, false);
            UIKit.Stretch((RectTransform)go.transform);   // 결과 화면 프리팹(캔버스) 안에 들어가도 화면을 꽉 채운다
            ResultPanel panel = go.AddComponent<ResultPanel>();
            panel.Build(onRestart, onClassSelect);
            return panel;
        }

        public void Show(string title, RunSummary summary, bool cleared)
        {
            UIThemeData theme = UIKit.Theme;
            _summary = summary;
            _title.text = title;
            // 탈출 성공은 금빛, 게임 오버는 체력 구슬의 붉은색. 제목 뒤 빛도 같은 색
            Color tone = cleared ? theme.Accent : theme.HudRed;
            _title.color = tone;
            _titleGlow.color = new Color(tone.r, tone.g, tone.b, 0.22f);
            // 뼈 구분선은 뼈색 그대로 둔다 (결과 색은 제목과 뒤 빛이 맡는다)
            _subtitle.text = Comment(summary, cleared);
            // 동료 점수 근거를 칸 이름 아래에 작게 적는다
            _scoreDetail.text = summary.CompanionScore >= 0
                ? $"도와줌 {Mathf.Max(0, summary.CompanionHelpPercent)}% · 구출 {Mathf.Max(0, summary.CompanionRescues)} · 쓰러짐 {Mathf.Max(0, summary.CompanionDowns)}"
                : string.Empty;
            UIKit.EnsureEventSystem();
            _group.gameObject.SetActive(true);
            _group.alpha = 0f;
            // 판보다 먼저 결말 글자(뼈 글자 그림)만 화면 가운데에 혼자 크게 찍는다. 그림이 없으면 판이 바로 뜬다
            Sprite splash = Resources.Load<Sprite>(cleared ? "Word_EscapeSuccess_EN" : "Word_GameOver_EN");   // 영어 ESCAPED! / GAME OVER
            _splash.sprite = splash;
            // 결말 글자는 화면 가운데보다 위에 띄운다 (가운데면 낮아 보인다). ESCAPED!·GAME OVER 같은 높이
            _splash.rectTransform.anchoredPosition = new Vector2(0f, SplashRaise);
            _splashGroup.gameObject.SetActive(splash != null);
            _splashGroup.alpha = 0f;
            _splashShade.color = new Color(0f, 0f, 0f, 0.6f);
            // 결말 글자가 그대로 판 제목이 되므로 글자 제목은 그림이 없을 때만 쓴다 (같은 말이 두 번 나오지 않게)
            _title.enabled = splash == null;
            _splashAt = Time.unscaledTime;
            _closedAt = -1f;
            _shownAt = Time.unscaledTime + (splash != null ? SplashHoldSeconds : 0f);
            SoundManager.Play(cleared ? SoundId.UI_ResultStamp : SoundId.UI_GameOver);
            // 11/30 기록 칸 소리: 칸마다 떠오를 때 한 번, 숫자가 바뀔 때마다 (PlayTileSound)
            for (int i = 0; i < TileCount; i++)
            {
                _tileSounded[i] = false;
                _lastValues[i] = null;
            }

            Refresh(0f);
        }

        private void Update()
        {
            if (_shownAt < 0f)
            {
                return;
            }

            AnimateSplash(Time.unscaledTime - _splashAt);
            float elapsed = Time.unscaledTime - _shownAt;
            _group.alpha = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, UIKit.Theme.PanelFadeSeconds));
            // 결말 글자가 떠 있는 동안은 보이지 않는 판의 버튼이 눌리지 않게
            _group.blocksRaycasts = elapsed >= 0f;
            Refresh(Mathf.Max(0f, elapsed));

            // 닫는 중이면 판을 걷는다 (결말 글자는 누르는 순간 Closing에서 바로 지웠다)
            if (_closedAt >= 0f)
            {
                _group.alpha *= 1f - Mathf.Clamp01((Time.unscaledTime - _closedAt) / CloseSeconds);
                _group.interactable = false;
            }
        }

        // 버튼을 누르면 판을 걷기 시작하고 부르는 쪽 동작(씬 이동 등)을 한다
        private UnityAction Closing(UnityAction action)
        {
            return () =>
            {
                if (_closedAt < 0f)
                {
                    _closedAt = Time.unscaledTime;
                    // 밝은 결말 글자는 조금만 남아도 어두운 판보다 오래 비쳐 보여서, 흐리게 걷지 않고 바로 지운다
                    _splashGroup.gameObject.SetActive(false);
                }

                action?.Invoke();
            };
        }

        // 크게 나타나 쿵 내려앉고, 잠시 머문 뒤 판 제목 자리로 올라가 작아진다 (올라가는 동안 판이 그 아래로 뜬다)
        private void AnimateSplash(float age)
        {
            if (!_splashGroup.gameObject.activeSelf)
            {
                return;
            }

            float stamp = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / SplashStampSeconds));
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((age - SplashHoldSeconds) / SplashRiseSeconds));
            _splashGroup.alpha = stamp;
            float scale = rise > 0f ? Mathf.Lerp(1f, SplashTitleScale, rise) : Mathf.Lerp(SplashStartScale, 1f, stamp);
            _splash.rectTransform.localScale = Vector3.one * scale;
            _splash.rectTransform.anchoredPosition = new Vector2(0f, Mathf.Lerp(SplashRaise, TitleY * PanelScale, rise));
            // 글자 뒤 그늘은 판이 뜨면 필요 없어서 올라가며 걷어 낸다
            _splashShade.color = new Color(0f, 0f, 0f, 0.6f * (1f - rise));
        }

        // 칸이 차례로 떠오르고, 숫자는 0부터 올라간다
        private void Refresh(float elapsed)
        {
            for (int i = 0; i < TileCount; i++)
            {
                float start = UIKit.Theme.PanelFadeSeconds * 0.5f + i * TileStagger;
                float appear = Mathf.Clamp01((elapsed - start) / 0.25f);
                _tiles[i].alpha = appear;
                ((RectTransform)_tiles[i].transform).localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, appear);

                float count = Mathf.Clamp01((elapsed - start) / CountUpSeconds);
                count = 1f - (1f - count) * (1f - count);
                string value = ValueText(i, count);
                _values[i].text = value;
                PlayTileSound(i, appear, value);
            }
        }

        // 칸이 떠오르기 시작하면 한 번 쿵, 그 뒤 숫자가 바뀔 때마다 딸깍 (너무 잦으면 큐의 최소 간격이 거른다)
        private void PlayTileSound(int index, float appear, string value)
        {
            if (appear <= 0f)
            {
                _lastValues[index] = value;
                return;
            }

            if (!_tileSounded[index])
            {
                _tileSounded[index] = true;
                SoundManager.Play(SoundId.UI_ResultSlot);
            }
            else if (value != _lastValues[index])
            {
                SoundManager.Play(SoundId.UI_ResultTick);
            }

            _lastValues[index] = value;
        }

        private string ValueText(int index, float t)
        {
            switch (index)
            {
                case 0:
                    return _summary.Kills >= 0 ? Mathf.RoundToInt(_summary.Kills * t).ToString() : "-";
                case 1:
                    return _summary.Level >= 0 ? Mathf.Max(1, Mathf.RoundToInt(_summary.Level * t)).ToString() : "-";
                case 2:
                    return string.IsNullOrEmpty(_summary.PlayTime) ? "-" : _summary.PlayTime;
                default:
                    return _summary.CompanionScore >= 0 ? $"{Mathf.RoundToInt(_summary.CompanionScore * t)}점" : "-";
            }
        }

        // 한 줄 평: 결과와 기록에 따라 고른다
        private static string Comment(RunSummary summary, bool cleared)
        {
            string comment;
            if (cleared)
            {
                comment = summary.CompanionScore >= 70 ? "동료들과 손발을 맞춰 던전을 빠져나왔다."
                    : summary.CompanionScore >= 0 ? "동료들과 함께 던전을 빠져나왔다."
                    : "살아서 던전을 빠져나왔다.";
            }
            else
            {
                comment = summary.CompanionScore >= 0 ? "동료들과 함께 싸웠지만 쓰러졌다…" : "홀로 던전의 어둠에 쓰러졌다…";
            }

            return comment;
        }

        // 인게임 HUD와 같은 재료로 만든다: 미니맵의 돌 테두리 + 스킬바의 돌결 판,
        // 기록 칸과 버튼은 스킬 칸 테두리(마우스를 올리면 체력 구슬의 붉은색), 칸 이름은 스킬 칸 아래 키 표시처럼 칸 밑에 둔다
        private void Build(UnityAction onRestart, UnityAction onClassSelect)
        {
            UIThemeData theme = UIKit.Theme;
            Canvas canvas = UIKit.CreateCanvas("ResultCanvas", transform, SortingOrder, out _group);
            if (!canvas.isRootCanvas)
            {
                // 다른 캔버스 안에 만들어지면 100×100으로 줄고 정렬도 부모를 따른다: 부모를 꽉 채우고 정렬 순서는 따로 갖는다
                canvas.overrideSorting = true;
                canvas.sortingOrder = SortingOrder;
                UIKit.Stretch((RectTransform)canvas.transform);
            }

            // 결말 글자용 캔버스: 판(_group)과 따로 두어 판이 숨어 있는 동안에도 보인다
            Canvas splashCanvas = UIKit.CreateCanvas("ResultSplashCanvas", transform, SortingOrder + 1, out _splashGroup);
            if (!splashCanvas.isRootCanvas)
            {
                splashCanvas.overrideSorting = true;
                splashCanvas.sortingOrder = SortingOrder + 1;
                UIKit.Stretch((RectTransform)splashCanvas.transform);
            }

            _splashGroup.blocksRaycasts = false;
            _splashGroup.interactable = false;
            _splashShade = UIKit.CreateImage("Shade", _splashGroup.transform, UIKit.SoftGlow, new Color(0f, 0f, 0f, 0.6f));
            UIKit.Place(_splashShade.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, SplashSize * 1.4f);
            _splash = UIKit.CreateImage("Word", _splashGroup.transform, null, Color.white);
            _splash.preserveAspect = true;
            UIKit.Place(_splash.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, SplashSize);
            _splashGroup.gameObject.SetActive(false);

            Transform root = _group.transform;

            Image dim = UIKit.CreateImage("Dim", root, null, theme.Dim);
            dim.raycastTarget = true;   // 뒤의 게임 화면을 누르지 않게 막는다
            UIKit.Stretch(dim.rectTransform);

            RectTransform box = UIKit.CreateFramedPanel("Frame", root, Vector2.zero, PanelSize).rectTransform;
            box.localScale = Vector3.one * PanelScale;   // 판 전체(안의 글·칸·버튼 포함)를 같은 비율로 키운다

            _titleGlow = UIKit.CreateImage("TitleGlow", box, UIKit.SoftGlow, Color.clear);
            UIKit.Place(_titleGlow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, TitleY), new Vector2(PanelSize.x * 0.7f, 200f));
            _title = UIKit.CreateTitle("Title", box, string.Empty, theme.TitleSize + 20);   // 색은 Show에서 결과에 맞춰 바꾼다
            UIKit.Place(_title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, TitleY), new Vector2(PanelSize.x - 60f, 110f));

            _subtitle = UIKit.CreateText("Comment", box, string.Empty, theme.BodySize - 2, theme.SubText);
            UIKit.Place(_subtitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 128f), new Vector2(PanelSize.x - 60f, 44f));

            _divider = UIKit.CreateBoneDivider(box, DividerBoneHeight, PanelSize.x * 0.6f);   // 가는 색 줄 대신 타이틀 메뉴와 같은 뼈
            UIKit.Place(_divider.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 98f), _divider.rectTransform.sizeDelta);

            float gap = 26f;
            float total = TileCount * TileSize.x + (TileCount - 1) * gap;
            for (int i = 0; i < TileCount; i++)
            {
                float x = -total * 0.5f + TileSize.x * 0.5f + i * (TileSize.x + gap);
                BuildTile(box, i, new Vector2(x, 10f));
            }

            float buttonGap = theme.ButtonSize2.x * 0.5f + 24f;
            UIKit.CreateButton("다시 하기", box, new Vector2(-buttonGap, -205f), Closing(onRestart));
            UIKit.CreateButton("재선택", box, new Vector2(buttonGap, -205f), Closing(onClassSelect));   // 11/29: 직업 선택 → 재선택

            _group.gameObject.SetActive(false);
        }

        // 스킬 칸처럼 어두운 바탕 + 칸 테두리. 값은 칸 안, 이름은 칸 밑 (스킬 칸 아래 키 표시처럼)
        private void BuildTile(RectTransform box, int index, Vector2 position)
        {
            UIThemeData theme = UIKit.Theme;
            Image tile = UIKit.CreateSlot("Stat_" + TileLabels[index], box, position, TileSize);
            _tiles[index] = tile.gameObject.AddComponent<CanvasGroup>();

            Text value = UIKit.CreateText("Value", tile.rectTransform, "-", theme.HeadingSize, theme.Text, FontStyle.Bold);
            value.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.7f);
            UIKit.Stretch(value.rectTransform);
            _values[index] = value;

            Text label = UIKit.CreateText("Label", tile.rectTransform, TileLabels[index], theme.BodySize - 6, theme.SubText);
            UIKit.Place(label.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, -26f), new Vector2(TileSize.x + 20f, 34f));

            // 마지막 칸(동료 점수)은 근거(도움·동료 피격)를 이름 밑에 한 줄 더 적는다
            if (index == TileCount - 1)
            {
                _scoreDetail = UIKit.CreateText("Detail", tile.rectTransform, string.Empty, theme.SmallSize, theme.SubText);
                UIKit.Place(_scoreDetail.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, -54f), new Vector2(TileSize.x + 80f, 28f));
            }
        }
    }
}
