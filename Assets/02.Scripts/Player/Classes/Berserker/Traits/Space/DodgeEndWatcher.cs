using UnityEngine;

/// <summary>
/// 회피(구르기·도약·순간이동)가 끝난 시각을 기록한다. 회피 뒤 일정 시간 동안 걸리는 특성(GuardAfterDodgeTrait)이 런타임에 붙였다 뗀다.
/// 회피의 "끝"은 이동(도약)이 아니라 모션이 끝나는 순간, 즉 PlayerAnimator.IsDodging이 꺼질 때로 정했다 (2026-11-18). 이동은 그보다 먼저 끝난다.
/// </summary>
public class DodgeEndWatcher : MonoBehaviour
{
    private PlayerAnimator _animator;
    private bool _wasDodging;

    /// <summary>마지막으로 회피가 끝난 시각(Time.time). 아직 없으면 음의 무한대.</summary>
    public float LastEndTime { get; private set; } = float.NegativeInfinity;

    /// <summary>회피 모션이 시작된 순간 (특성 연출이 회피 중에 서서히 변할 때 쓴다).</summary>
    public event System.Action Started;

    /// <summary>회피가 끝난 순간 (특성 연출이 보호 시간을 보여 줄 때 쓴다).</summary>
    public event System.Action Ended;

    public void Watch(PlayerAnimator animator)
    {
        _animator = animator;
        _wasDodging = animator != null && animator.IsDodging;
    }

    private void Update()
    {
        if (_animator == null)
        {
            return;
        }

        bool dodging = _animator.IsDodging;
        if (!_wasDodging && dodging)
        {
            Started?.Invoke();
        }
        else if (_wasDodging && !dodging)
        {
            LastEndTime = Time.time;
            Ended?.Invoke();
        }

        _wasDodging = dodging;
    }
}
