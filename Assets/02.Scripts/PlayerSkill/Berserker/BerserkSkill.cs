using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 R 광폭화: 잔상을 남기며 단계적으로 커진 뒤 큰 모델로 변신해 Duration 동안 강해진다.
/// 강화: 준 피해의 DamageBonus만큼 추가 피해, 최대 체력 × MaxHpMul, 이동 속도 × MoveSpeedMul. 대신 피격 몸체도 × HitboxMul.
/// 변신 중에는 Q·E·R을 잠그고 평타 콤보와 우클릭 강공격만 쓴다.
/// 광폭화 중에는 모든 상태 이상(Brute 돌진 넘어짐, Rogue 붙잡힘, 둔화, 경직, 표식)을 받지 않는다 (IStatusFilter). 변신하는 순간 걸려 있던 상태 이상도 푼다.
/// 돌진은 넘어짐이 걸려야 밀어내므로 밀려나지도 않는다. 변신을 마치면 오라(_auraPrefab: BerserkMeshAura면 몸 표면에서 붉은 기운을 뿜는다)와
/// 몸 윤곽 껍질(_bodyAura)을 두르고, 발밑에 피의 문양(_sigilPrefab)이 디졸브로 나타나 빛이 일렁인다. 광폭화가 끝나면 사그라든다.
/// 끝나면 단계적으로 줄어 원래 모델로 돌아오고 StunTime 동안 탈진(이동·공격·스킬·회피 불가)한다. 사망하면 탈진 없이 바로 풀린다.
/// 시전(IsCasting)은 커지는 동안만이다: 시전 중에는 평타가 막히므로 지속·축소·탈진은 별도 코루틴으로 돈다.
/// 큰 모델은 같은 Animator 아래에 붙여 두고 컨트롤러만 바꿔 끼운다 (PlayerAnimator가 Animator 하나만 알기 때문).
/// 광폭화 동안 평타·우클릭은 기본 공격(BerserkerAttack) 대신 광폭화 전용 공격(_berserkAttack: 커진 팔 길이에 맞춘 넓은 범위 공격)이 맡는다.
/// 피흡: 광폭화 동안 준 피해(추가 타격 포함)의 LifestealRate만큼 회복하고, 한 번의 광폭화에서 회복량은 최대 체력 × LifestealCap까지다 (두 수치 모두 가안).
/// 회복할 때 E 소용돌이처럼 맞은 적에게서 피가 빨려 오고(_drainPrefab) 몸에서 흡혈 기운이 피어오른다(_absorbPrefab).
/// </summary>
public class BerserkSkill : SkillBehaviour, IStatusFilter
{
    private static readonly StatusType[] AllStatusTypes = (StatusType[])System.Enum.GetValues(typeof(StatusType));

    private static readonly int IsMovingHash = UnityEngine.Animator.StringToHash("IsMoving");

    // 커질 때는 원래 모델이 1.1 → 1.2 → 1.3, 줄어들 때는 큰 모델이 0.9 → 0.8 → 0.7
    private static readonly float[] GrowSteps = { 1.1f, 1.2f, 1.3f };
    private static readonly float[] ShrinkSteps = { 0.9f, 0.8f, 0.7f };

    private const float AfterimageSeconds = 0.45f;
    // 돌 부스러기·흔들림을 다시 낼 수 있는 최소 간격(초). 여럿을 한꺼번에 베도 한두 번만 튀게 한다 (연출 파라미터)
    private const float ImpactInterval = 0.06f;
    // 흡혈 줄기를 다시 띄울 수 있는 최소 간격(초). 여럿을 한꺼번에 베도 줄기가 너무 쌓이지 않게 한다 (연출 파라미터)
    private const float DrainInterval = 0.1f;
    // 흡혈 줄기를 띄운 뒤 몸에서 흡혈 기운이 피어오르기까지, 기운을 다시 피울 수 있는 최소 간격 (연출 파라미터)
    private const float AbsorbDelaySeconds = 0.32f;
    private const float AbsorbInterval = 0.6f;

    [Header("모델")]
    [Tooltip("Animator가 붙은 모델 루트 (비우면 Animator가 붙은 자식)")]
    [SerializeField] private Transform _model;
    [Tooltip("큰 모델 프리팹. 시작할 때 내용물을 모델 루트 아래로 옮겨 두고 꺼 둔다")]
    [SerializeField] private GameObject _largeModelPrefab;
    [Tooltip("큰 모델용 애니메이터 컨트롤러 (같은 상태 구조의 Override)")]
    [SerializeField] private RuntimeAnimatorController _largeController;

    [Header("상태 효과")]
    [Tooltip("광폭화 동안 거는 버프 효과 (버프 목록·Has 확인용, 변신 연출은 아래 연출 항목이 맡는다). 비우면 걸지 않는다")]
    [SerializeField] private StatusDef _berserkStatus;

    [Header("연출")]
    [SerializeField] private Material _afterimageMaterial;
    [Tooltip("변신·복귀 순간 발밑에 재생 (재생이 끝나면 스스로 사라진다)")]
    [SerializeField] private GameObject _burstPrefab;
    [Tooltip("탈진 중 머리 위에 붙는 표시")]
    [SerializeField] private GameObject _stunPrefab;
    [SerializeField] private float _stunEffectHeight = 2.6f;
    [Tooltip("광폭화 동안 몸에 붙는 붉은 불꽃 오라 (끝나면 방출을 멈추고 남은 불꽃이 사그라든 뒤 사라진다)")]
    [SerializeField] private ParticleSystem _auraPrefab;
    [Tooltip("오라가 사그라드는 시간 (방출을 멈춘 뒤 지울 때까지)")]
    [SerializeField] private float _auraFadeSeconds = 0.8f;
    [Tooltip("광폭화 동안 몸 윤곽이 붉게 일렁이는 껍질 (붉은 오라 머티리얼을 쓴 MageAuraVfx, 비우면 쓰지 않는다)")]
    [SerializeField] private MageAuraVfx _bodyAura;
    [Tooltip("광폭화 동안 발밑에 디졸브로 나타나 빛이 일렁이는 피의 문양 (끝나면 디졸브로 사라진다. 비우면 쓰지 않는다)")]
    [SerializeField] private BloodSigilVfx _sigilPrefab;
    [Tooltip("광폭화 동안 맨몸 곳곳에 디졸브로 새겨지는 문신 (끝나면 디졸브로 사라진다. 비우면 쓰지 않는다)")]
    [SerializeField] private BerserkTattooVfx _tattooPrefab;
    [Tooltip("광폭화 동안 기본 평타·우클릭 대신 쓰는 공격 (꺼 둔 채로 붙여 둔다. 비우면 기본 공격을 그대로 쓴다)")]
    [SerializeField] private BerserkAttack _berserkAttack;
    [Tooltip("광폭화 중 맞은 자리·내려앉은 자리에서 튀는 돌 부스러기 (재생이 끝나면 스스로 사라진다. 비우면 흔들림만)")]
    [SerializeField] private GameObject _impactDebrisPrefab;
    [Tooltip("피흡으로 회복할 때 맞은 적에게서 피가 캐릭터로 빨려 오는 이펙트 (BloodDrainVfx, E 소용돌이와 같은 것. 비우면 없다)")]
    [SerializeField] private GameObject _drainPrefab;
    [Tooltip("흡혈 줄기가 다 빨려 들 즈음 몸에서 피어오르는 흡혈 기운 (비우면 없다)")]
    [SerializeField] private GameObject _absorbPrefab;

    private readonly List<GameObject> _normalParts = new();
    private readonly List<GameObject> _largeParts = new();
    private Animator _animator;
    private RuntimeAnimatorController _normalController;
    private PlayerAim _aim;
    private PlayerAnimator _playerAnimator;
    private CapsuleCollider _capsule;
    private Coroutine _state;
    private GameObject _stunEffect;
    private ParticleSystem _aura;
    private BloodSigilVfx _sigil;
    private BerserkTattooVfx _tattoo;
    private BerserkerAttack _baseAttack;
    private float _nextImpactTime;
    private float _nextDrainTime;
    private float _nextAbsorbTime;
    private float _lifestealRate;
    private float _lifestealCap;   // 이번 광폭화에서 회복할 수 있는 최대량 (최대 체력 × LifestealCap)
    private float _healed;
    private IStatusReceiver _status;

    private bool _isLarge;
    private bool _buffed;
    private bool _exhausted;
    private float _damageBonus;
    private float _buffEndTime;
    private float _extended;
    private float _baseMaxHp;
    // 광폭화로 올려 둔 최대 체력. 끝날 때 그대로면 _baseMaxHp로 되돌리고, 그사이 다른 쪽(레벨업)이 바꿨으면 그 값을 둔다
    private float _buffedMaxHp;
    private float _capsuleRadius;
    private float _capsuleHeight;
    private Vector3 _capsuleCenter;

    /// <summary>변신 중이거나(지속·축소) 탈진 중이면 다시 쓸 수 없다.</summary>
    public override bool CanExecute => base.CanExecute && _state == null;

    // 탈진 중에도 회피를 막는다. PlayerAnimator를 끄는 것만으로는 T 전환이 다시 켜면 풀리므로 회피 코드가 묻는 이 값으로도 막는다
    public override bool BlocksDodge => base.BlocksDodge || _exhausted;

    protected override void Awake()
    {
        base.Awake();
        _aim = GetComponent<PlayerAim>();
        _playerAnimator = GetComponent<PlayerAnimator>();
        _capsule = GetComponent<CapsuleCollider>();
        _status = GetComponent<IStatusReceiver>();
        // 광폭화 전용 공격은 광폭화 동안에만 켠다
        if (_berserkAttack != null)
        {
            _berserkAttack.enabled = false;
        }

        _animator = _model != null ? _model.GetComponent<Animator>() : GetComponentInChildren<Animator>();
        if (_animator == null)
        {
            return;
        }

        _model = _animator.transform;
        _normalController = _animator.runtimeAnimatorController;
        foreach (Transform child in _model)
        {
            _normalParts.Add(child.gameObject);
        }

        AttachLargeModel();
    }

    private void OnEnable()
    {
        if (CombatEvents != null)
        {
            CombatEvents.HitLanded += OnHitLanded;
        }

        if (Health != null)
        {
            Health.Died += OnDied;
        }

        if (Movement != null)
        {
            Movement.LeapFinished += OnLeapFinished;
        }
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        if (CombatEvents != null)
        {
            CombatEvents.HitLanded -= OnHitLanded;
        }

        if (Health != null)
        {
            Health.Died -= OnDied;
        }

        if (Movement != null)
        {
            Movement.LeapFinished -= OnLeapFinished;
        }

        EndImmediately();
    }

    // 모션은 커지는 시간 전체에 맞춘다
    protected override float GetMotionDuration(in SkillCastContext context)
    {
        return StepSeconds(context) * (GrowSteps.Length + 1);
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        if (_animator == null || _largeParts.Count == 0)
        {
            yield break;
        }

        SetMoveSpeedScale(0f);
        float step = StepSeconds(context);

        foreach (float scale in GrowSteps)
        {
            yield return new WaitForSeconds(step);
            SetModelScale(scale);
        }

        yield return new WaitForSeconds(step);
        SetLarge(true);
        LockSkills(gameObject);   // 변신부터 탈진 끝까지 Q·E·R을 막는다 (평타·강공격만)
        ApplyBuffs(context);
        _state = StartCoroutine(RunState(context, step));
    }

    // 커지는 도중 회피로 끊기면 변신하지 않고 원래 크기로 돌아간다 (쿨타임은 이미 흐른다)
    protected override void OnFinished()
    {
        if (_state == null && !_isLarge && _model != null)
        {
            _model.localScale = Vector3.one;
        }
    }

    private IEnumerator RunState(SkillCastContext context, float step)
    {
        // 특성(피의 갈증)이 Extend로 끝나는 시각을 늦출 수 있어서 시각을 기다린다
        _buffEndTime = Time.time + context.Value(SkillKeys.Duration);
        _extended = 0f;
        while (Time.time < _buffEndTime)
        {
            yield return null;
        }

        BeginExhaustion();
        foreach (float scale in ShrinkSteps)
        {
            SetModelScale(scale);
            yield return new WaitForSeconds(step);
        }

        SetLarge(false);
        RemoveBuffs();

        if (_stunPrefab != null)
        {
            _stunEffect = Instantiate(_stunPrefab, transform);
            _stunEffect.transform.localPosition = Vector3.up * _stunEffectHeight;
        }

        yield return new WaitForSeconds(context.Value(SkillKeys.StunTime));

        EndExhaustion();
        UnlockSkills(gameObject);
        _state = null;
    }

    /// <summary>광폭화 중인지 (변신을 마치고 버프가 걸린 동안). 탈진 중은 아니다.</summary>
    public bool IsBerserk => _buffed;

    /// <summary>
    /// 지금 평타가 맞으면 광폭화 피흡이 흡혈 연출을 띄우는지 (회복 상한이 남은 광폭화 중).
    /// 평타 회복 특성(전투 문양)은 이때 자기 회복 연출을 띄우지 않아, 한 타격에 흡혈 줄기가 두 번 겹치지 않게 한다.
    /// </summary>
    public bool ShowsLifesteal => _buffed && !_exhausted && _lifestealRate > 0f && _healed < _lifestealCap;

    /// <summary>광폭화 중에는 어떤 상태 이상도 받지 않는다 (StatusReceiver가 Apply 때 묻는다). 탈진 중에는 다시 받는다.</summary>
    public bool Filter(in StatusEffect effect, ref float duration)
    {
        return !_buffed || _exhausted;
    }

    /// <summary>
    /// 광폭화 유지 시간을 seconds만큼 늘린다. 한 번의 광폭화에서 늘린 합이 maxTotal을 넘지 않는다. 실제로 늘린 초를 돌려준다.
    /// 광폭화 중이 아니면 0.
    /// </summary>
    public float Extend(float seconds, float maxTotal)
    {
        if (!_buffed || seconds <= 0f)
        {
            return 0f;
        }

        float amount = Mathf.Min(seconds, maxTotal - _extended);
        if (amount <= 0f)
        {
            return 0f;
        }

        _extended += amount;
        _buffEndTime += amount;
        if (_sigil != null)
        {
            _sigil.SetEndTime(_buffEndTime);
        }

        return amount;
    }

    // ---------------------------------------------------------------- 모델

    // 큰 모델 프리팹의 내용물(리그·몸·장식)을 모델 루트 아래로 옮긴다: 컨트롤러의 클립 경로(Rig_Large/...)가 Animator 기준으로 맞아야 한다
    private void AttachLargeModel()
    {
        if (_largeModelPrefab == null || _largeController == null)
        {
            return;
        }

        GameObject instance = Instantiate(_largeModelPrefab);
        var children = new List<Transform>();
        foreach (Transform child in instance.transform)
        {
            children.Add(child);
        }

        foreach (Transform child in children)
        {
            child.SetParent(_model, false);
            child.gameObject.SetActive(false);
            _largeParts.Add(child.gameObject);
        }

        Destroy(instance);
    }

    private void SetModelScale(float scale)
    {
        _model.localScale = Vector3.one * scale;
        AfterimageVfx.Spawn(_model, _afterimageMaterial, AfterimageSeconds);
    }

    private void SetLarge(bool large, bool effects = true)
    {
        if (effects)
        {
            AfterimageVfx.Spawn(_model, _afterimageMaterial, AfterimageSeconds);
        }

        _isLarge = large;
        foreach (GameObject part in _normalParts)
        {
            part.SetActive(!large);
        }

        foreach (GameObject part in _largeParts)
        {
            part.SetActive(large);
        }

        _model.localScale = Vector3.one;
        _animator.runtimeAnimatorController = large ? _largeController : _normalController;
        _animator.Rebind();
        _animator.Update(0f);

        if (effects && _burstPrefab != null)
        {
            Instantiate(_burstPrefab, transform.position, Quaternion.identity);
        }

        // 변신하는 순간에만 카메라가 낮게 울린다 (복귀 때는 흔들지 않는다)
        if (effects && large)
        {
            CameraShake.Play(ShakeKind.BerserkBurst, gameObject, transform.position, Vector3.zero);
        }
    }

    // ---------------------------------------------------------------- 강화

    private void ApplyBuffs(in SkillCastContext context)
    {
        _buffed = true;
        _damageBonus = context.Value(SkillKeys.DamageBonus);
        ClearStatuses();
        // 버프 목록에 광폭화를 올린다 (수치·변신 연출은 이 스킬이 그대로 맡는다). 버프라 상태 이상 면역에 막히지 않는다
        if (_status != null && _berserkStatus != null)
        {
            _status.Apply(new StatusEffect(_berserkStatus, 0f, gameObject));
        }
        StartAura(Time.time + context.Value(SkillKeys.Duration));
        SwapAttacks(true);

        if (Movement != null && _capsule != null)
        {
            // owner를 캡슐로 건다: 시전이 끝날 때 SkillBehaviour가 this로 건 배율을 지우기 때문
            Movement.SetSpeedScale(_capsule, context.Value(SkillKeys.MoveSpeedMul, 1f));
        }

        if (Health != null)
        {
            _baseMaxHp = Health.Max;
            Health.SetMaxHp(_baseMaxHp * context.Value(SkillKeys.MaxHpMul, 1f));
            _buffedMaxHp = Health.Max;
        }

        _lifestealRate = context.Value(SkillKeys.LifestealRate);
        _lifestealCap = Health != null ? Health.Max * context.Value(SkillKeys.LifestealCap) : 0f;
        _healed = 0f;

        if (_capsule != null)
        {
            float hitbox = context.Value(SkillKeys.HitboxMul, 1f);
            _capsuleRadius = _capsule.radius;
            _capsuleHeight = _capsule.height;
            _capsuleCenter = _capsule.center;
            _capsule.radius = _capsuleRadius * hitbox;
            _capsule.height = _capsuleHeight * hitbox;
            _capsule.center = _capsuleCenter * hitbox;
        }
    }

    // 광폭화 동안은 기본 평타·우클릭(BerserkerAttack, 플레이어 파트)을 끄고 광폭화 전용 공격(BerserkAttack)을 켠다.
    // 둘은 서로 모르고 따로 돈다: 기본 공격은 꺼질 때 예약된 타격·감속을 스스로 정리한다
    private void SwapAttacks(bool berserk)
    {
        if (_berserkAttack == null)
        {
            return;
        }

        if (_baseAttack == null)
        {
            TryGetComponent(out _baseAttack);
        }

        if (_baseAttack != null)
        {
            _baseAttack.enabled = !berserk;
        }

        _berserkAttack.enabled = berserk;
    }

    private void RemoveBuffs()
    {
        if (!_buffed)
        {
            return;
        }

        _buffed = false;
        _damageBonus = 0f;
        _lifestealRate = 0f;
        _status?.Remove(_berserkStatus, gameObject);
        StopAura();
        SwapAttacks(false);

        // 광폭화 중에 레벨업이 최대 체력을 새로 정했으면(광폭화 배율이 빠진 새 기본값) 옛 값으로 덮어쓰지 않는다
        if (Health != null && _baseMaxHp > 0f && Mathf.Approximately(Health.Max, _buffedMaxHp))
        {
            Health.SetMaxHp(_baseMaxHp);
        }

        _baseMaxHp = 0f;
        _buffedMaxHp = 0f;

        if (_capsule != null)
        {
            _capsule.radius = _capsuleRadius;
            _capsule.height = _capsuleHeight;
            _capsule.center = _capsuleCenter;
            if (Movement != null && !_exhausted)
            {
                Movement.ClearSpeedScale(_capsule);
            }
        }
    }

    // 변신하는 순간 걸려 있던 상태 이상(둔화·경직·표식 등)을 모두 푼다
    private void ClearStatuses()
    {
        if (_status == null)
        {
            return;
        }

        foreach (StatusType type in AllStatusTypes)
        {
            _status.Remove(type);
        }
    }

    // 붉은 오라를 캐릭터 루트 아래에 붙여 함께 움직이게 한다 (크기는 프리팹이 큰 모델에 맞춰 둔다)
    // endTime: 광폭화가 끝날 것으로 보이는 시각 (피의 문양이 그때까지 서서히 타들어간다)
    private void StartAura(float endTime)
    {
        StopAura();
        if (_bodyAura != null)
        {
            _bodyAura.Show();
        }

        if (_auraPrefab == null)
        {
            return;
        }

        if (_sigilPrefab != null)
        {
            _sigil = Instantiate(_sigilPrefab, transform);
            _sigil.transform.localPosition = Vector3.zero;
            // 등 문양이면 지금 보이는(큰) 몸의 가슴 뼈에 붙인다
            SkinnedMeshRenderer back = _sigil.OnBack ? FindVisibleBody() : null;
            if (back != null)
            {
                _sigil.AttachToBack(back, transform);
            }

            _sigil.Play(endTime);
        }

        // 맨몸 문신: 지금 보이는(큰) 몸의 뼈마다 붙여 디졸브로 나타나게 한다
        if (_tattooPrefab != null)
        {
            SkinnedMeshRenderer body = FindVisibleBody();
            if (body != null)
            {
                _tattoo = Instantiate(_tattooPrefab, transform);
                _tattoo.Attach(body, transform);
                _tattoo.Play();
            }
        }

        if (_auraPrefab == null)
        {
            return;
        }

        _aura = Instantiate(_auraPrefab, transform);
        _aura.transform.localPosition = Vector3.zero;
        _aura.transform.localRotation = Quaternion.identity;
        // 몸 윤곽 오라는 지금 보이는(큰) 몸 메시 표면에서 입자를 뿜는다
        if (_aura.TryGetComponent(out BerserkMeshAura meshAura))
        {
            SkinnedMeshRenderer body = FindVisibleBody();
            if (body != null)
            {
                meshAura.Bind(body);
            }
        }
    }

    // 모델 아래에서 지금 켜져 있는 가장 큰(정점이 많은) 몸 메시
    private SkinnedMeshRenderer FindVisibleBody()
    {
        SkinnedMeshRenderer best = null;
        foreach (SkinnedMeshRenderer renderer in _model.GetComponentsInChildren<SkinnedMeshRenderer>(false))
        {
            if (renderer.sharedMesh != null && (best == null || renderer.sharedMesh.vertexCount > best.sharedMesh.vertexCount))
            {
                best = renderer;
            }
        }

        return best;
    }

    // 방출을 멈추고, 남은 불꽃이 사그라든 뒤 지운다. 피의 문양은 디졸브되며 사라진다
    private void StopAura()
    {
        if (_bodyAura != null)
        {
            _bodyAura.Hide(false);
        }

        if (_sigil != null)
        {
            _sigil.Hide();
            _sigil = null;
        }

        if (_tattoo != null)
        {
            _tattoo.Hide();
            _tattoo = null;
        }

        if (_aura == null)
        {
            return;
        }

        if (_aura.TryGetComponent(out BerserkMeshAura meshAura))
        {
            meshAura.Stop();
        }
        else
        {
            _aura.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(_aura.gameObject, _auraFadeSeconds);
        }

        _aura = null;
    }

    // 준 피해의 일부를 추가 타격으로 한 번 더 준다 (평타·강공격·스킬 모두). 추가 타격이 다시 추가 타격을 부르지 않게 막는다.
    private void OnHitLanded(HitReport report)
    {
        // 광폭화 중 내 공격이 맞은 자리마다 돌 부스러기가 튀고 카메라가 아주 약하게 흔들린다 (추가 타격은 같은 자리라 빼고)
        if (_buffed && !SkillDamage.IsDealingBonus && report.Result.FinalAmount > 0f)
        {
            Impact(report.Info.HitPoint);
        }

        // 추가 타격도 같은 이벤트로 들어오므로 피흡은 원래 타격·추가 타격 모두에서 받는다
        Lifesteal(report);

        if (_damageBonus <= 0f || SkillDamage.IsDealingBonus || report.Result.IsKilled || report.Result.FinalAmount <= 0f)
        {
            return;
        }

        bool hit = SkillDamage.DealBonus(CombatEvents, report, _damageBonus).Accepted;

        if (hit)
        {
            Vector3 strike = report.Info.HitPoint - transform.position;
            strike.y = 0f;
            CameraShake.Play(ShakeKind.BerserkBonusHit, gameObject, report.Info.HitPoint, strike);
        }
    }

    // 광폭화 중 준 피해의 일부를 회복한다 (이번 광폭화 회복 상한까지). 회복하면 흡혈 연출을 띄운다
    private void Lifesteal(in HitReport report)
    {
        if (!_buffed || _exhausted || Health == null || _lifestealRate <= 0f || report.Result.AppliedAmount <= 0f)
        {
            return;
        }

        float amount = Mathf.Min(report.Result.AppliedAmount * _lifestealRate, _lifestealCap - _healed);
        if (amount <= 0f)
        {
            return;
        }

        float healed = Health.Heal(amount);
        _healed += healed;
        // 추가 타격은 같은 대상·같은 자리라 연출은 원래 타격에만 띄운다.
        // E 소용돌이는 벤 적들에게서 마무리 때 한꺼번에 흡혈 줄기를 끌어오므로, 벨 때마다 따로 띄우지 않는다
        if (healed > 0f && !SkillDamage.IsDealingBonus && report.Info.Slot != SkillSlot.E)
        {
            PlayDrain(report.Target);
        }
    }

    // 맞은 적에게서 피가 빨려 오고, 조금 뒤 몸에서 흡혈 기운이 피어오른다 (E 소용돌이와 같은 연출). 너무 쌓이지 않게 간격을 둔다
    private void PlayDrain(IDamageable target)
    {
        if (Time.time < _nextDrainTime || target is not Component component || component == null)
        {
            return;
        }

        _nextDrainTime = Time.time + DrainInterval;
        if (_drainPrefab != null)
        {
            // 몸통 중심은 SkillTargeting이 정한 기준을 쓴다 (자식의 무기 콜라이더를 집지 않게)
            GameObject drain = Instantiate(_drainPrefab, SkillTargeting.GetCenter(target), Quaternion.identity);
            if (drain.TryGetComponent(out BloodDrainVfx vfx))
            {
                vfx.Play(transform);
            }
        }

        if (_absorbPrefab != null && Time.time >= _nextAbsorbTime)
        {
            _nextAbsorbTime = Time.time + AbsorbInterval;
            StartCoroutine(PlayAbsorbAfter(AbsorbDelaySeconds));
        }
    }

    private IEnumerator PlayAbsorbAfter(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        if (_buffed)
        {
            Instantiate(_absorbPrefab, transform.position, Quaternion.identity, transform);
        }
    }

    // 돌 부스러기 + 아주 약한 흔들림. 한꺼번에 여럿 맞아도 너무 많이 쌓이지 않게 간격을 둔다
    private void Impact(Vector3 point)
    {
        if (Time.time < _nextImpactTime)
        {
            return;
        }

        _nextImpactTime = Time.time + ImpactInterval;
        if (_impactDebrisPrefab != null)
        {
            var ground = new Vector3(point.x, transform.position.y, point.z);
            Instantiate(_impactDebrisPrefab, ground, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        }

        Vector3 push = point - transform.position;
        push.y = 0f;
        CameraShake.Play(ShakeKind.BerserkAction, gameObject, point, push);
    }

    // 광폭화 중 회피(도약)로 땅에 내려앉을 때도 발밑에서 부스러기가 튄다
    private void OnLeapFinished()
    {
        if (_buffed)
        {
            Impact(transform.position);
        }
    }

    // ---------------------------------------------------------------- 탈진

    // 축소 시작부터 탈진 끝까지: 이동·회전·평타(PlayerAim 정지), 회피(PlayerAnimator 끔)를 막는다 (스킬은 변신 때부터 잠겨 있다)
    private void BeginExhaustion()
    {
        _exhausted = true;
        // 광폭화가 끝나는 순간 오라가 사그라든다 (줄어드는 동안은 이미 지쳐 있다)
        StopAura();
        if (_aim != null)
        {
            _aim.Interrupt();
        }

        if (_playerAnimator != null)
        {
            _playerAnimator.enabled = false;
        }

        if (Movement != null && _capsule != null)
        {
            Movement.SetSpeedScale(_capsule, 0f);
        }

        _animator.SetBool(IsMovingHash, false);
    }

    private void EndExhaustion()
    {
        if (!_exhausted)
        {
            return;
        }

        _exhausted = false;
        if (_aim != null)
        {
            _aim.Resume();
        }

        // T 전환은 조작하지 않는 캐릭터의 PlayerAnimator를 꺼 둔다: 조작 중일 때만 다시 켠다 (PlayerSwitcher는 이동 컴포넌트로 조작 여부를 정한다)
        if (_playerAnimator != null)
        {
            _playerAnimator.enabled = Movement == null || Movement.enabled;
        }

        if (Movement != null && _capsule != null)
        {
            Movement.ClearSpeedScale(_capsule);
        }

        if (_stunEffect != null)
        {
            Destroy(_stunEffect);
            _stunEffect = null;
        }
    }

    private void OnDied()
    {
        EndImmediately();
    }

    // 사망·비활성화: 탈진 없이 원래 모습과 수치로 되돌린다
    private void EndImmediately()
    {
        if (_state != null)
        {
            StopCoroutine(_state);
            _state = null;
        }

        if (_isLarge && _animator != null)
        {
            SetLarge(false, false);
        }
        else if (_model != null)
        {
            _model.localScale = Vector3.one;
        }

        RemoveBuffs();
        EndExhaustion();
        UnlockSkills(gameObject);
    }

    private static float StepSeconds(in SkillCastContext context)
    {
        return Mathf.Max(0.02f, context.Value(SkillKeys.GrowStepTime));
    }
}
