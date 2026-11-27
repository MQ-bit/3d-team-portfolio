using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD 플레이어 체력: 지금 조종 중인 캐릭터(Party의 플레이어)의 IHealth를 게이지에 연결한다.
/// 조종 캐릭터가 바뀌면 그 캐릭터로 다시 연결한다. Party에는 이벤트가 없어서 주기적으로 다시 읽는다.
/// Party에 플레이어가 아직 없으면(등록 전) 켜져 있는 몸(PlayerMovement.FindControlled)을 대신 쓴다.
/// 모양(붉은 체력 구슬)은 프리팹에 들어 있다: 04.Art/UI/HUD의 HUD_Orb* 그림이고, 채움은 세로로 아래에서 차오른다.
/// </summary>
public class UI_PlayerHealth : MonoBehaviour
{
    private const float RefreshInterval = 0.25f;

    // ---- 맞았을 때 연출 (게임플레이 수치 아님)
    private const float GhostHoldSeconds = 0.35f;   // 줄어든 부분이 그대로 머무는 시간
    private const float GhostSpeed = 0.5f;          // 그 뒤 따라 줄어드는 속도 (초당 비율)
    private const float HitFlashSeconds = 0.25f;    // 맞은 순간 테두리가 붉게 번쩍이는 시간
    private const float LowHealthRatio = 0.3f;      // 이 비율 아래면 테두리가 붉게 깜박인다
    private const float LowPulseSpeed = 5f;
    private const float PercentHoldSeconds = 1.2f;  // 맞은 뒤 남은 체력 % 글자가 또렷이 보이는 시간
    private const float PercentFadeSeconds = 0.5f;
    private const float PercentPopSeconds = 0.18f;  // 맞는 순간 글자가 커졌다 돌아오는 시간
    private const float PercentPopScale = 1.3f;
    private static readonly Color GhostColor = new(1f, 0.72f, 0.55f, 0.9f);
    private static readonly Color HitRimColor = new(1f, 0.30f, 0.26f, 1f);
    private static readonly Color RecoverySurfaceColor = new(0.74f, 0.12f, 0.15f);   // 체력 액체 빨강에 맞춘 수면 색
    // 구슬 % 글자: 경험치 바 레벨 글자(ExpBarOverlay)와 같은 뼈색·검은 윤곽 (자원 구슬도 같은 값을 쓴다)
    internal static readonly Color PercentColor = new(0.84f, 0.79f, 0.68f, 1f);
    internal static readonly Color PercentOutlineColor = new(0f, 0f, 0f, 0.8f);

    [SerializeField] private UI_HealthGauge _gauge;

    private GameObject _current;
    private float _nextRefreshTime;
    private Image _fill;
    private Image _ghost;
    private UI_OrbRefill _refill;
    private Image _rim;
    private Color _rimColor;
    private float _lastFill = -1f;
    private float _ghostHoldUntil;
    private float _flashUntil;
    private Text _percent;
    private float _percentShownAt = -100f;
    private float _lastHealthRatio = -1f;
    private const float HealShowStep = 0.005f;      // 한 프레임에 이만큼(0.5%) 넘게 오르면 회복으로 보고 %를 띄운다

    private void Awake()
    {
        // 구슬 가운데에 맞았을 때만 남은 체력 %를 띄운다 (평소엔 숨김)
        _percent = UIKit.CreateText("DamagePercent", transform, string.Empty, 24, Color.white, FontStyle.Bold);
        _percent.alignment = TextAnchor.MiddleCenter;
        _percent.raycastTarget = false;
        _percent.horizontalOverflow = HorizontalWrapMode.Overflow;
        RectTransform percentRect = _percent.rectTransform;
        percentRect.anchorMin = percentRect.anchorMax = new Vector2(0.5f, 0.5f);
        percentRect.sizeDelta = new Vector2(140f, 40f);
        percentRect.anchoredPosition = Vector2.zero;
        Outline outline = _percent.gameObject.AddComponent<Outline>();
        outline.effectColor = PercentOutlineColor;
        outline.effectDistance = new Vector2(1.5f, -1.5f);
        _percent.color = Color.clear;

        Transform fillArea = transform.Find("FillArea");
        _fill = fillArea != null ? fillArea.GetComponentInChildren<Image>() : null;
        Transform frame = transform.Find("Frame");
        _rim = frame != null ? frame.GetComponent<Image>() : null;
        _rimColor = _rim != null ? _rim.color : Color.white;
        if (_fill != null)
        {
            // 채움 바로 뒤에 같은 모양의 옅은 층을 깔아, 줄어든 만큼이 잠깐 남았다가 따라 줄어든다
            _ghost = Instantiate(_fill, _fill.transform.parent);
            _ghost.name = "Ghost";
            _ghost.color = GhostColor;
            _ghost.transform.SetAsFirstSibling();
            _refill = new UI_OrbRefill(_fill);
            _refill.AddWaveLayer(_ghost);
            _gauge.SmoothRecovery = true;
        }
    }

    private void OnEnable()
    {
        _nextRefreshTime = 0f;
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextRefreshTime)
        {
            return;
        }

        _nextRefreshTime = Time.unscaledTime + RefreshInterval;
        GameObject controlled = FindControlled();
        if (controlled != null && controlled != _current)
        {
            _current = controlled;
            _gauge.Bind(controlled.GetComponent<IHealth>());
            _lastFill = -1f;
            _lastHealthRatio = -1f;   // 조종 캐릭터가 바뀐 비율 차이를 회복으로 보지 않게
            if (_refill != null)
            {
                _refill.Reset();
                _ghost.fillAmount = _fill.fillAmount;
            }
        }
    }

    // 게이지(UI_HealthGauge)가 채움을 움직인 뒤에 그려야 하므로 LateUpdate에서 본다
    private void LateUpdate()
    {
        if (_fill == null || _ghost == null)
        {
            return;
        }

        float now = Time.unscaledTime;
        float fill = _fill.fillAmount;
        // 피격·회복은 채움이 아니라 실제 체력으로 판단한다 (채움은 여러 프레임에 걸쳐 흘러내리므로 매 프레임 다시 걸린다)
        IHealth target = _gauge.Health;
        float healthRatio = target != null && !(target is Object dead && dead == null) && target.Max > 0f ? target.Current / target.Max : -1f;
        if (_lastHealthRatio >= 0f && healthRatio >= 0f && healthRatio < _lastHealthRatio - 0.0005f)
        {
            _ghostHoldUntil = now + GhostHoldSeconds;
            _flashUntil = now + HitFlashSeconds;
            _percentShownAt = now;
        }

        // 회복(포션·흡혈·최대 체력 강화)으로 한 번에 오를 때도 %를 띄운다. 프레임당 조금씩 차는 자연 회복은 띄우지 않는다
        if (_lastHealthRatio >= 0f && healthRatio > _lastHealthRatio + HealShowStep)
        {
            _percentShownAt = now;
        }

        _lastHealthRatio = healthRatio;
        UpdatePercent(now);

        _refill.Update(_lastFill >= 0f ? _lastFill : fill, RecoverySurfaceColor);
        _lastFill = fill;
        _ghost.fillAmount = UI_OrbRefill.DrainGhost(_ghost.fillAmount, fill, _ghostHoldUntil, now, GhostSpeed);

        if (_rim != null)
        {
            float flash = Mathf.Clamp01((_flashUntil - now) / HitFlashSeconds);
            _rim.color = Color.Lerp(_rimColor, HitRimColor, Mathf.Max(flash, LowHealthPulse(now) * 0.8f));
        }
    }

    // 맞은 순간 남은 체력 %가 커졌다 돌아오고, 잠시 보인 뒤 흐려진다 (낮은 체력이면 붉은 기를 띤다)
    private void UpdatePercent(float now)
    {
        IHealth health = _gauge.Health;
        float age = now - _percentShownAt;
        float visible = 1f - Mathf.Clamp01((age - PercentHoldSeconds) / PercentFadeSeconds);
        if (health == null || (health is Object unityObject && unityObject == null) || health.Max <= 0f || visible <= 0f)
        {
            _percent.color = Color.clear;
            return;
        }

        float ratio = Mathf.Clamp01(health.Current / health.Max);
        _percent.text = $"{ratio * 100f:0.0}%";
        float pop = Mathf.Clamp01(age / PercentPopSeconds);
        _percent.rectTransform.localScale = Vector3.one * Mathf.Lerp(PercentPopScale, 1f, pop * pop * (3f - 2f * pop));
        Color color = PercentColor;
        color.a = visible;
        _percent.color = color;
    }

    // 체력이 낮을수록(살아 있을 때만) 0~1로 깜박이는 값
    private float LowHealthPulse(float now)
    {
        IHealth health = _gauge.Health;
        if (health == null || (health is Object unityObject && unityObject == null) || health.Max <= 0f || health.Current <= 0f)
        {
            return 0f;
        }

        return health.Current / health.Max < LowHealthRatio ? 0.5f + 0.5f * Mathf.Sin(now * LowPulseSpeed) : 0f;
    }

    private static GameObject FindControlled()
    {
        var movement = PlayerMovement.FindControlled();
        return movement != null ? movement.gameObject : null;
    }
}
