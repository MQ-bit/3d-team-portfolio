using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 체력 게이지 하나: 연결한 IHealth의 비율을 Filled 이미지(가로 바·원형 링)에 그리고, 숫자 텍스트가 있으면 "현재 / 최대"를 쓴다.
/// 체력이 바뀌면(Changed) 목표 비율이 바뀌고, 채움은 그 값으로 빠르게 따라간다. 죽으면 _dimOnDeath를 어둡게 한다.
/// 연결은 UI_PlayerHealth(조작 캐릭터)와 UI_Party(동료 칸)가 Bind로 한다. 연결이 없으면 빈 게이지로 둔다.
/// </summary>
public class UI_HealthGauge : MonoBehaviour
{
    private static readonly Color DeadTint = new(0.35f, 0.35f, 0.35f, 1f);

    [SerializeField] private Image _fill;
    [Tooltip("\"현재 / 최대\"를 쓸 텍스트 (없으면 비워 둠)")]
    [SerializeField] private Text _text;
    [Tooltip("죽었을 때 어둡게 할 그래픽 (예: 초상화, 없으면 비워 둠)")]
    [SerializeField] private Graphic _dimOnDeath;
    [Tooltip("채움이 목표 비율을 따라가는 속도 (초당 비율). 0이면 바로 맞춘다")]
    [SerializeField, Min(0f)] private float _followSpeed = 3f;
    [Tooltip("최대 체력일 때 채울 이미지 비율. 원형 링의 문양 구간을 제외할 때 쓴다")]
    [SerializeField, Range(0f, 1f)] private float _fillSpan = 1f;

    private IHealth _health;
    private float _target = 1f;
    private Color _dimBaseColor = Color.white;
    private bool _hasDimBase;

    public IHealth Health => _health;
    /// <summary>실제 체력 비율. 채움 애니메이션의 지연 없이 상태 색을 판정할 때 쓴다.</summary>
    public float Ratio => _target;
    internal bool SmoothRecovery { get; set; }

    public void SetFillSpan(float span)
    {
        _fillSpan = Mathf.Clamp01(span);
        if (_fill != null)
        {
            _fill.fillAmount = _target * _fillSpan;
        }
    }

    private void OnDestroy()
    {
        Unsubscribe();
    }

    private void Update()
    {
        float targetFill = _target * _fillSpan;
        if (_fill == null || Mathf.Approximately(_fill.fillAmount, targetFill))
        {
            return;
        }

        // 구슬(플레이어 체력)은 액체처럼 차오르고 흘러내린다. 파티 초상화는 아래의 따라가기 속도를 쓴다
        if (SmoothRecovery)
        {
            // 피해도 회복처럼: 차오를 때와 같은 속도·곡선으로 부드럽게 내려간다
            _fill.fillAmount = targetFill < _fill.fillAmount
                ? UI_OrbRefill.SmoothFall(_fill.fillAmount, targetFill)
                : UI_OrbRefill.SmoothRise(_fill.fillAmount, targetFill);
            return;
        }

        _fill.fillAmount = _followSpeed <= 0f
            ? targetFill
            : Mathf.MoveTowards(_fill.fillAmount, targetFill, _followSpeed * _fillSpan * Time.unscaledDeltaTime);
    }

    /// <summary>보여 줄 체력을 바꾼다. null이면 연결을 끊는다. 바뀌는 순간에는 채움을 바로 맞춘다.</summary>
    public void Bind(IHealth health)
    {
        if (ReferenceEquals(health, _health))
        {
            return;
        }

        Unsubscribe();
        _health = health;
        if (_health != null)
        {
            _health.Changed += OnChanged;
        }

        Refresh(true);
    }

    private void Unsubscribe()
    {
        if (_health != null)
        {
            _health.Changed -= OnChanged;
        }
    }

    private void OnChanged(float current, float max)
    {
        Refresh(false);
    }

    private void Refresh(bool snap)
    {
        bool bound = _health != null && !(_health is Object unityObject && unityObject == null);
        float current = bound ? _health.Current : 0f;
        float max = bound ? _health.Max : 0f;
        _target = max > 0f ? Mathf.Clamp01(current / max) : 0f;

        if (_fill != null && snap)
        {
            _fill.fillAmount = _target * _fillSpan;
        }

        if (_text != null)
        {
            _text.text = bound ? $"{Mathf.CeilToInt(current)} / {Mathf.CeilToInt(max)}" : string.Empty;
        }

        if (_dimOnDeath != null)
        {
            if (!_hasDimBase)
            {
                _dimBaseColor = _dimOnDeath.color;
                _hasDimBase = true;
            }

            _dimOnDeath.color = bound && current <= 0f ? _dimBaseColor * DeadTint : _dimBaseColor;
        }
    }
}
