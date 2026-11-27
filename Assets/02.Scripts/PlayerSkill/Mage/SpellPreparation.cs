using System.Collections;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 마법 준비 단계 (마법사 Q·E·R 공용). 스킬의 Run이 선딜 대신 Prepare를 기다리면:
/// 준비 모션(애니메이터 Skill 레이어의 준비 상태)이 재생되고, 발밑에 마법진이 그려지고, 몸에 오라가 일렁인다.
/// 준비가 끝나면 스킬이 Release를 부르고 발사 모션·효과로 넘어간다. 마법진과 오라는 입자로 흩어진다.
/// 준비 중에 피해를 받으면(피해량 0 초과) 그 스킬의 시전을 취소한다. 회피·붙잡힘·사망으로 끊길 때와 같이
/// 스킬의 OnFinished에서 Abort가 불려 마법진과 오라가 흩어진다 (취소 연출은 더 빠르고 어둡다).
/// 왼손에 든 마법책(_book)을 연결해 두면 준비하는 동안 책이 펼쳐져 계속 넘어가고, 끝나면 덮인다.
/// 이 컴포넌트가 없는 캐릭터(원본 마법사·동료)에서는 스킬이 지금처럼 선딜만큼 기다린다.
/// </summary>
public class SpellPreparation : MonoBehaviour
{
    private const string SkillLayerName = "Skill";
    private const float CrossFadeSeconds = 0.08f;
    private static readonly int BookOpenHash = Animator.StringToHash("IsOpen");

    [Tooltip("준비 중 바닥에 그릴 마법진 (MagicCircleVfx)")]
    [SerializeField] private MagicCircleVfx _circlePrefab;
    [Tooltip("준비 중 켤 오라 (없으면 비워 둠)")]
    [SerializeField] private MageAuraVfx _aura;
    [Tooltip("애니메이터 Skill 레이어의 준비 모션 상태 이름")]
    [SerializeField] private string _prepareState = "Prepare";
    [Tooltip("왼손에 든 마법책의 Animator (MagicBook 프리팹). 준비 중에 펼친다. 없으면 비워 둠")]
    [SerializeField] private Animator _book;

    private Animator _animator;
    private IHealth _health;
    private SkillBehaviour _owner;
    private MagicCircleVfx _circle;
    private int _skillLayer = -1;
    private int _prepareHash;

    /// <summary>준비 중이면 true (Release·Abort 전까지).</summary>
    public bool IsPreparing => _owner != null;

    private void Awake()
    {
        _animator = GetComponentInChildren<Animator>();
        _health = GetComponent<IHealth>();
        _prepareHash = Animator.StringToHash(SkillLayerName + "." + _prepareState);
        if (_animator != null)
        {
            _skillLayer = _animator.GetLayerIndex(SkillLayerName);
        }

        if (_aura == null)
        {
            _aura = GetComponent<MageAuraVfx>();
        }
    }

    private void OnDisable()
    {
        Abort();
    }

    /// <summary>
    /// seconds 동안 준비한다. 스킬의 Run에서 yield return으로 기다린다.
    /// 끊기면(스킬 Cancel) 이 코루틴도 함께 멈추므로, 스킬은 OnFinished에서 Abort를 불러야 한다.
    /// haste는 기본 준비 시간 ÷ 이번 준비 시간이다. 1보다 크면(빠른 영창 등) 마법진이 더 빨리 돌고 테두리에 빛이 감돈다.
    /// </summary>
    public IEnumerator Prepare(SkillBehaviour owner, float seconds, float haste = 1f)
    {
        Abort();
        _owner = owner;
        if (_health != null)
        {
            _health.Damaged += OnDamaged;
        }

        if (_animator != null && _skillLayer >= 0 && _animator.HasState(_skillLayer, _prepareHash))
        {
            _animator.CrossFadeInFixedTime(_prepareHash, CrossFadeSeconds, _skillLayer);
        }

        if (_circlePrefab != null)
        {
            _circle = Instantiate(_circlePrefab, transform.position, Quaternion.identity);
            _circle.Begin(transform, seconds);
            _circle.SetHaste(haste);
        }

        if (_aura != null)
        {
            _aura.Show();
        }

        OpenBook();
        yield return new WaitForSeconds(seconds);
    }

    /// <summary>
    /// 스킬 Run에서 선딜 대신 쓴다. preparation이 있으면 준비 → Release → onReleased(발사 모션 재생) 순으로 진행하고,
    /// 없으면 seconds만큼 기다리기만 한다.
    /// </summary>
    public static IEnumerator Wait(SpellPreparation preparation, SkillBehaviour owner, float seconds,
                                   System.Action onReleased, float haste = 1f)
    {
        if (preparation == null)
        {
            yield return new WaitForSeconds(seconds);
            yield break;
        }

        yield return preparation.Prepare(owner, seconds, haste);
        preparation.Release();
        onReleased?.Invoke();
    }

    /// <summary>준비를 마치고 마법을 쏠 때 부른다. 마법진과 오라가 흩어진다.</summary>
    public void Release()
    {
        End(false);
    }

    /// <summary>준비 중에 끊겼을 때 부른다 (준비 중이 아니면 아무것도 하지 않는다).</summary>
    public void Abort()
    {
        End(true);
    }

    private void End(bool aborted)
    {
        if (_owner == null)
        {
            return;
        }

        if (_health != null)
        {
            _health.Damaged -= OnDamaged;
        }

        _owner = null;
        if (_circle != null)
        {
            _circle.Vanish(aborted);
            _circle = null;
        }

        if (_aura != null)
        {
            _aura.Hide(aborted);
        }

        CloseBook();
    }

    private void OpenBook()
    {
        if (_book != null && _book.isActiveAndEnabled)
        {
            _book.SetBool(BookOpenHash, true);
        }
    }

    private void CloseBook()
    {
        if (_book != null && _book.isActiveAndEnabled)
        {
            _book.SetBool(BookOpenHash, false);
        }
    }

    private void OnDamaged(DamageInfo info, DamageResult result)
    {
        if (_owner != null && result.FinalAmount > 0f)
        {
            _owner.Cancel();
        }
    }
}
