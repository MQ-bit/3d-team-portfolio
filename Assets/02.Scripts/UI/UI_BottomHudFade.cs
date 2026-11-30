using BoneBreaker;
using UnityEngine;

/// <summary>
/// 하단 HUD 반투명 (11/28 송재현). 화면 아래쪽(스킬바·체력 구슬 자리)에 가까운 적이 들어오면(PartyCameraPullback.BottomEnemyAlert)
/// 하단 HUD를 잠시 반투명하게 해서 그 뒤의 적이 보이게 하고, 적이 빠지면 다시 또렷하게 돌린다.
/// 하단 HUD는 이 캔버스 바로 아래 자식 중 화면 아래에 붙은 것(앵커 위쪽이 0)으로 찾아 CanvasGroup을 붙인다 (스킬바·체력·자원·구슬 받침).
/// 따로 캔버스를 만드는 하단 오버레이(경험치 바·레벨 글자, ExpBarOverlay)는 CurrentAlpha를 읽어 같이 흐려진다.
/// HUD_Canvas 맨 위에 붙인다. 값은 모두 연출 값이다.
/// </summary>
public class UI_BottomHudFade : MonoBehaviour
{
    [Tooltip("연출 값. 아래쪽 적이 있을 때 하단 HUD의 불투명도 (0~1)")]
    [SerializeField, Range(0f, 1f)] private float _fadedAlpha = 0.35f;
    [Tooltip("연출 값. 흐려지고 돌아오는 시간 (초, 실제 시간)")]
    [SerializeField, Min(0.01f)] private float _fadeSeconds = 0.2f;

    private CanvasGroup[] _groups;
    private float _alpha = 1f;

    /// <summary>지금 하단 HUD 불투명도 (0~1). 이 캔버스 밖의 하단 오버레이가 맞춰 흐려지도록 읽는다. 없으면 1.</summary>
    public static float CurrentAlpha { get; private set; } = 1f;

    private void Awake()
    {
        var found = new System.Collections.Generic.List<CanvasGroup>();
        foreach (Transform child in transform)
        {
            if (child is RectTransform rect && rect.anchorMax.y <= 0.01f)
            {
                CanvasGroup group = child.GetComponent<CanvasGroup>();
                if (group == null)
                {
                    group = child.gameObject.AddComponent<CanvasGroup>();
                }

                found.Add(group);
            }
        }

        _groups = found.ToArray();
    }

    private void OnDisable()
    {
        Apply(1f);
    }

    private void Update()
    {
        float target = PartyCameraPullback.BottomEnemyAlert ? _fadedAlpha : 1f;
        if (Mathf.Approximately(_alpha, target))
        {
            return;
        }

        Apply(Mathf.MoveTowards(_alpha, target, Time.unscaledDeltaTime / _fadeSeconds));
    }

    private void Apply(float alpha)
    {
        _alpha = alpha;
        CurrentAlpha = alpha;
        if (_groups == null)
        {
            return;
        }

        foreach (CanvasGroup group in _groups)
        {
            if (group != null)
            {
                group.alpha = alpha;
            }
        }
    }
}
