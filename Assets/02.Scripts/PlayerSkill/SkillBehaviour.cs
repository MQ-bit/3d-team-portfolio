using System.Collections;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 스킬 하나의 실제 동작. 스킬마다 이 클래스를 상속한 스크립트를 만들고 Data에 SkillData를 넣는다.
/// 발동 조건(해금·쿨타임) 확인과 쿨타임 시작은 PlayerSkill이 하고, 여기서는 시전 이후의 흐름을 Run 코루틴 하나로 구현한다.
/// 수치는 코드에 두지 않고 context.Value(SkillKeys.X)로 읽는다 (랭크·특성이 반영된 값).
/// 입력을 직접 읽지 않고 context(Caster, AimPoint)만 쓴다: 동료도 같은 스크립트로 시전할 수 있게 하기 위해서다.
/// 모션은 Docs/SkillAnimation.md 규칙을 따른다: 시전 시작에 PlayerAnimator.PlaySkill로 재생하고(속도 = 클립 길이 / 시전 시간),
/// 회피로 모션이 끊기면 시전도 Cancel한다. 쿨타임은 PlayerSkill이 시전 시작에 이미 시작했으므로 끊겨도 그대로 흐른다.
/// </summary>
public abstract class SkillBehaviour : MonoBehaviour
{
    // 클립을 시전 시간에 맞출 때 너무 느리거나 빠르게 재생되지 않도록 둔 범위
    private const float MinMotionSpeed = 0.25f;
    private const float MaxMotionSpeed = 4f;

    // 탈진처럼 캐릭터의 모든 스킬을 잠시 막을 때 쓴다 (LockSkills / UnlockSkills)
    private static readonly System.Collections.Generic.HashSet<GameObject> LockedCasters = new();

    [SerializeField] private SkillData _data;

    private Coroutine _running;
    private SkillCastContext _currentContext;
    private Animator _animatorComponent;

    public SkillData Data => _data;

    /// <summary>시전 시작부터 Run이 끝날 때까지 true. 이 동안 다른 스킬은 시전할 수 없다.</summary>
    public bool IsCasting { get; private set; }

    /// <summary>스킬 자체 조건 (예: 공중이면 불가, 탈진으로 잠김). 해금·쿨타임은 PlayerSkill이 따로 확인한다.</summary>
    public virtual bool CanExecute => !LockedCasters.Contains(gameObject);

    /// <summary>
    /// 지금 회피(Space)를 막는지. 기본은 시전 내내 막아서 회피로 끊기지 않는다 (광전사·쌍석궁).
    /// 메이지처럼 일부 구간만 막는 스킬은 재정의한다. 회피 코드(PlayerAnimator·MageTeleport)가 PlayerSkill.BlocksDodge로 확인한다.
    /// </summary>
    public virtual bool BlocksDodge => IsCasting;

    /// <summary>소용돌이처럼 유지되는 스킬이면 true. 유지 중에 다시 입력하면 Recast가 호출된다.</summary>
    public virtual bool IsChanneling => false;

    /// <summary>
    /// true면 시전 시작에 슬롯 모션을 재생하지 않는다. 마법 준비처럼 다른 모션을 먼저 보여 주는 스킬이
    /// 준비를 마친 뒤 PlayCastMotion으로 직접 재생한다.
    /// </summary>
    protected virtual bool DeferMotion => false;

    protected ICombatEvents CombatEvents { get; private set; }
    protected Rigidbody Body { get; private set; }
    protected PlayerMovement Movement { get; private set; }
    protected IHealth Health { get; private set; }
    protected PlayerAnimator Animator { get; private set; }

    protected virtual void Awake()
    {
        CombatEvents = GetComponent<ICombatEvents>();
        Body = GetComponent<Rigidbody>();
        Movement = GetComponent<PlayerMovement>();
        Health = GetComponent<IHealth>();
        Animator = GetComponent<PlayerAnimator>();
        _animatorComponent = GetComponentInChildren<Animator>();
    }

    protected virtual void OnDisable()
    {
        Cancel();
    }

    // 회피는 PlayerAnimator가 모션만 끊으므로, 판정·이동처럼 스킬이 맡은 나머지는 여기서 멈춘다
    protected virtual void Update()
    {
        // 회피에서 빠져나오는 전환 중에 시작한 스킬(회피 → 스킬 연계)은 끊지 않는다
        if (IsCasting && Animator != null && Animator.BlocksSkillForDodge)
        {
            Cancel();
        }
    }

    /// <summary>caster의 모든 스킬 시전을 막는다. UnlockSkills로 푼다.</summary>
    public static void LockSkills(GameObject caster)
    {
        LockedCasters.Add(caster);
    }

    public static void UnlockSkills(GameObject caster)
    {
        LockedCasters.Remove(caster);
    }

    /// <summary>시전. 쿨타임은 이미 시작된 상태로 호출된다.</summary>
    public void Execute(in SkillCastContext context)
    {
        if (IsCasting)
        {
            return;
        }

        _currentContext = context;
        IsCasting = true;
        CombatEvents?.RaiseCastStarted(context);
        if (!DeferMotion)
        {
            PlayMotion(context);
        }

        _running = StartCoroutine(RunAndFinish(context));
    }

    /// <summary>유지 중 재입력 (예: 마력 폭풍 이동).</summary>
    public virtual void Recast(Vector3 aimPoint)
    {
    }

    /// <summary>시전을 중간에 끊는다 (Space·붙잡힘·사망).</summary>
    public void Cancel()
    {
        if (!IsCasting)
        {
            return;
        }

        if (_running != null)
        {
            StopCoroutine(_running);
            _running = null;
        }

        if (Animator != null)
        {
            Animator.CancelSkill();
        }

        Finish();
    }

    /// <summary>선딜 → 효과 → 후딜 흐름. 끝나면 Finish가 자동으로 호출된다.</summary>
    protected abstract IEnumerator Run(SkillCastContext context);

    /// <summary>
    /// 모션을 맞출 시전 시간(초). 0 이하면 클립을 원래 속도로 재생한다.
    /// 스킬마다 SkillData의 선딜·후딜·지속시간으로 계산한다.
    /// </summary>
    protected virtual float GetMotionDuration(in SkillCastContext context)
    {
        return 0f;
    }

    /// <summary>정상 종료와 Cancel 모두에서 호출된다. 이동속도처럼 시전 중에 바꾼 값을 되돌린다.</summary>
    protected virtual void OnFinished()
    {
    }

    /// <summary>시전 중 이동속도 배율. 0이면 정지. owner를 this로 걸어 평타 등 다른 배율과 따로 쌓이고, Finish에서 풀린다.</summary>
    protected void SetMoveSpeedScale(float scale)
    {
        if (Movement != null)
        {
            Movement.SetSpeedScale(this, scale);
        }
    }

    /// <summary>DeferMotion인 스킬이 준비를 마친 뒤 슬롯 모션을 재생한다.</summary>
    protected void PlayCastMotion(in SkillCastContext context)
    {
        PlayMotion(context);
    }

    private void PlayMotion(in SkillCastContext context)
    {
        if (Animator == null)
        {
            return;
        }

        float speed = 1f;
        float duration = GetMotionDuration(context);
        float clipLength = GetSkillClipLength(context.Slot);
        if (duration > 0f && clipLength > 0f)
        {
            speed = Mathf.Clamp(clipLength / duration, MinMotionSpeed, MaxMotionSpeed);
        }

        Animator.PlaySkill(context.Slot, speed);
    }

    // 직업별 Override 에셋에서 슬롯의 placeholder(Skill_Q_Placeholder 등)에 끼운 클립 길이를 읽는다
    protected float GetSkillClipLength(SkillSlot slot)
    {
        if (_animatorComponent == null || _animatorComponent.runtimeAnimatorController == null)
        {
            return 0f;
        }

        string placeholder = $"Skill_{slot}_Placeholder";
        if (_animatorComponent.runtimeAnimatorController is AnimatorOverrideController overrides)
        {
            AnimationClip clip = overrides[placeholder];
            return clip != null ? clip.length : 0f;
        }

        foreach (AnimationClip clip in _animatorComponent.runtimeAnimatorController.animationClips)
        {
            if (clip != null && clip.name == placeholder)
            {
                return clip.length;
            }
        }

        return 0f;
    }

    private IEnumerator RunAndFinish(SkillCastContext context)
    {
        yield return Run(context);
        _running = null;
        Finish();
    }

    private void Finish()
    {
        OnFinished();
        if (Movement != null)
        {
            Movement.ClearSpeedScale(this);
        }

        IsCasting = false;
        CombatEvents?.RaiseCastEnded(_currentContext);
    }
}