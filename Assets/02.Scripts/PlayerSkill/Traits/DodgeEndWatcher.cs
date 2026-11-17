using UnityEngine;

/// <summary>
/// 회피(구르기·도약·순간이동)가 끝난 시각을 기록한다. 회피 뒤 일정 시간 동안 걸리는 특성(GuardAfterDodgeTrait)이 런타임에 붙였다 뗀다.
/// 회피 코드가 끝을 알려 주지 않아서 PlayerAnimator.IsDodging이 꺼지는 순간을 본다.
/// </summary>
public class DodgeEndWatcher : MonoBehaviour
{
    private PlayerAnimator _animator;
    private bool _wasDodging;

    /// <summary>마지막으로 회피가 끝난 시각(Time.time). 아직 없으면 음의 무한대.</summary>
    public float LastEndTime { get; private set; } = float.NegativeInfinity;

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
        if (_wasDodging && !dodging)
        {
            LastEndTime = Time.time;
        }

        _wasDodging = dodging;
    }
}
