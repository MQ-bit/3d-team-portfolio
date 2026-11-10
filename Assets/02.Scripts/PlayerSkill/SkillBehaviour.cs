using System.Collections;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 스킬 하나의 실제 동작. 스킬마다 이 클래스를 상속한 스크립트를 만들고 Data에 SkillData를 넣는다.
/// 발동 조건(해금·쿨타임) 확인과 쿨타임 시작은 PlayerSkill이 하고, 여기서는 시전 이후의 흐름을 Run 코루틴 하나로 구현한다.
/// 수치는 코드에 두지 않고 context.Value(SkillKeys.X)로 읽는다 (랭크·특성이 반영된 값).
/// 입력을 직접 읽지 않고 context(Caster, AimPoint)만 쓴다: 동료도 같은 스크립트로 시전할 수 있게 하기 위해서다.
/// </summary>
public abstract class SkillBehaviour : MonoBehaviour
{
    [SerializeField] private SkillData _data;

    private Coroutine _running;
    private SkillCastContext _currentContext;
    private float _moveSpeedScale = 1f;

    public SkillData Data => _data;

    /// <summary>시전 시작부터 Run이 끝날 때까지 true. 이 동안 다른 스킬은 시전할 수 없다.</summary>
    public bool IsCasting { get; private set; }

    /// <summary>스킬 자체 조건 (예: 공중이면 불가). 해금·쿨타임은 PlayerSkill이 따로 확인한다.</summary>
    public virtual bool CanExecute => true;

    /// <summary>소용돌이처럼 유지되는 스킬이면 true. 유지 중에 다시 입력하면 Recast가 호출된다.</summary>
    public virtual bool IsChanneling => false;

    protected ICombatEvents CombatEvents { get; private set; }
    protected Rigidbody Body { get; private set; }
    protected PlayerMovement Movement { get; private set; }
    protected IHealth Health { get; private set; }

    protected virtual void Awake()
    {
        CombatEvents = GetComponent<ICombatEvents>();
        Body = GetComponent<Rigidbody>();
        Movement = GetComponent<PlayerMovement>();
        Health = GetComponent<IHealth>();
    }

    protected virtual void OnDisable()
    {
        Cancel();
    }

    // 평타(BerserkerBasicAttack)가 Update마다 MoveSpeedScale을 덮어쓰므로, 시전 중에는 LateUpdate에서 다시 적용한다.
    // PlayerMovement는 다음 FixedUpdate에서 이 값을 읽는다.
    protected virtual void LateUpdate()
    {
        if (IsCasting && Movement != null)
        {
            Movement.MoveSpeedScale = _moveSpeedScale;
        }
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

        Finish();
    }

    /// <summary>선딜 → 효과 → 후딜 흐름. 끝나면 Finish가 자동으로 호출된다.</summary>
    protected abstract IEnumerator Run(SkillCastContext context);

    /// <summary>정상 종료와 Cancel 모두에서 호출된다. 이동속도처럼 시전 중에 바꾼 값을 되돌린다.</summary>
    protected virtual void OnFinished()
    {
    }

    /// <summary>시전 중 이동속도 배율. 0이면 정지.</summary>
    protected void SetMoveSpeedScale(float scale)
    {
        _moveSpeedScale = scale;
        if (Movement != null)
        {
            Movement.MoveSpeedScale = scale;
        }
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
        SetMoveSpeedScale(1f);
        IsCasting = false;
        CombatEvents?.RaiseCastEnded(_currentContext);
    }
}
