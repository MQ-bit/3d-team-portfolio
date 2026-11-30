using System.Collections;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 유지형 스킬 공통 (소용돌이, 난사, 관통 광선, 마력 폭풍).
/// Duration 동안 TickInterval마다 OnTick을 부르고(MaxTicks가 있으면 그 횟수까지), 시전 중 이동속도는 MoveSpeedMul이다.
/// 첫 틱은 시작하자마자 들어간다.
/// </summary>
public abstract class ChannelSkillBehaviour : SkillBehaviour
{
    // TickInterval이 0이면 매 프레임 틱이 몰리므로 하한을 둔다
    private const float MinTickInterval = 0.01f;

    public override bool IsChanneling => IsCasting;

    // 모션은 유지 시간 전체에 맞춘다
    protected override float GetMotionDuration(in SkillCastContext context)
    {
        return context.Value(SkillKeys.Duration);
    }

    protected sealed override IEnumerator Run(SkillCastContext context)
    {
        SetMoveSpeedScale(context.Value(SkillKeys.MoveSpeedMul, 1f));
        OnChannelStarted(context);

        float duration = context.Value(SkillKeys.Duration);
        float interval = Mathf.Max(MinTickInterval, context.Value(SkillKeys.TickInterval, duration));
        int maxTicks = Mathf.RoundToInt(context.Value(SkillKeys.MaxTicks));

        float elapsed = 0f;
        float nextTickTime = Mathf.Max(0f, FirstTickDelay(context));
        int tickIndex = 0;

        while (elapsed < duration)
        {
            if (elapsed >= nextTickTime && (maxTicks <= 0 || tickIndex < maxTicks))
            {
                OnTick(context, tickIndex);
                tickIndex++;
                nextTickTime += interval;
            }

            yield return null;
            elapsed += Time.deltaTime;
        }
    }

    /// <summary>첫 틱까지 기다리는 시간(초). 준비 동작이 있는 스킬은 그 동안 피해를 주지 않게 늘린다.</summary>
    protected virtual float FirstTickDelay(in SkillCastContext context)
    {
        return 0f;
    }

    /// <summary>유지 시작 (연출 시작 등).</summary>
    protected virtual void OnChannelStarted(in SkillCastContext context)
    {
    }

    /// <summary>틱 한 번. tickIndex는 0부터.</summary>
    protected abstract void OnTick(in SkillCastContext context, int tickIndex);
}
