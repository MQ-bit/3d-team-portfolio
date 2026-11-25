using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 E 소용돌이: Duration 동안 TickInterval마다 주변 Radius 안의 적에게 틱 피해를 주며 이동할 수 있다 (MoveSpeedMul).
/// 준 피해의 LifestealRate만큼 회복하고, 시전 한 번의 회복량은 최대 체력 × LifestealCap까지다.
/// 연출: 캐릭터 발밑에 붙는 이펙트(먼지 분진·핏방울), 몸(Model)을 빠르게 회전, 도끼 궤적(WhirlwindAxeTrail),
/// 무기는 _weaponScale배로 커지고(끝나면 원래 크기로), 원래 색 위에 붉은빛을 더하는 발광 머티리얼을 덧씌우고 붉은 조명을 켠다.
/// 몸은 바꾸지 않는다 (캐릭터가 그대로 보이게).
/// 피해를 준 적마다 피가 튀고(BloodSpray·BloodMist) 캐릭터에게 빨려 오는 흡혈 이펙트와 도는 핏방울(BloodSwirl)을 더한다.
/// </summary>
public class WhirlwindSkill : ChannelSkillBehaviour
{
    // 끝난 회오리가 남은 입자를 흩뿌리며 사라질 시간
    private const float TornadoFadeSeconds = 1f;
    // 다 돈 뒤 정면을 이만큼(도) 이내로 지나쳤으면 정면으로 다시 한 바퀴 돌지 않고 멈춘다 (연출 여유값)
    private const float SettleOvershootDegrees = 45f;
    private const string BloodSwirlName = "BloodSwirl";
    private const string BloodSprayName = "BloodSpray";
    private const string BloodMistName = "BloodMist";
    // 벤 적에게서 튀는 피: 도는 방향(접선)·바깥·위로 나가는 속도 (연출 파라미터)
    private const float SprayTangentSpeed = 6f;
    private const float SprayOutwardSpeed = 2.5f;
    private const float SprayUpSpeed = 2f;
    private const int SprayPerHit = 10;
    // 한 틱에 만드는 흡혈 이펙트 수 상한 (연출 파라미터)
    private const int MaxDrainsPerTick = 4;
    // PlayerAnimator가 스킬 모션 재생 속도로 쓰는 Animator 파라미터
    private static readonly int SkillSpeedId = UnityEngine.Animator.StringToHash("SkillSpeed");
    // 스킬 모션이 도는 Animator 레이어와 E 모션 상태 이름 (플레이어 Animator Controller)
    private const string SkillLayerName = "Skill";
    private static readonly int SkillEStateId = UnityEngine.Animator.StringToHash("SkillE");

    [Tooltip("시전 내내 캐릭터 발밑에 붙어 재생하는 이펙트 (먼지·핏방울)")]
    [SerializeField] private GameObject _tornadoPrefab;
    [Tooltip("피해를 준 적에게서 피가 캐릭터로 빨려 오는 이펙트 (BloodDrainVfx)")]
    [SerializeField] private GameObject _drainPrefab;
    [Tooltip("시전 중 키우고 빛나게 할 무기 렌더러")]
    [SerializeField] private Renderer[] _weapons;
    [Tooltip("시전 중 무기 원래 머티리얼 위에 덧씌우는 발광 머티리얼 (가산: 원래 색에 붉은빛을 더한다. 비우면 빛나지 않는다)")]
    [SerializeField] private Material _weaponGlowMaterial;
    [Tooltip("시전 중 무기 크기 배율 (끝나면 원래 크기)")]
    [SerializeField, Min(0.01f)] private float _weaponScale = 1.5f;
    [Tooltip("무기가 커지고 작아지는 데 걸리는 시간(초)")]
    [SerializeField, Min(0f)] private float _weaponScaleSeconds = 0.12f;
    [Tooltip("시전 중 무기에서 나는 붉은 조명 (강도 0이면 켜지 않는다)")]
    [SerializeField] private Color _weaponLightColor = new(0.85f, 0.12f, 0.3f, 1f);
    [SerializeField, Min(0f)] private float _weaponLightIntensity = 4f;
    [SerializeField, Min(0f)] private float _weaponLightRange = 3.5f;
    [Header("회전·모션 (연출)")]
    [Tooltip("시전(Duration) 동안 몸이 도는 바퀴 수. 도는 속도는 Duration에 맞춰 정한다")]
    [SerializeField, Min(0f)] private float _spinTurns = 1.5f;
    [Tooltip("다 돈 뒤 정면으로 돌아오는 마무리 속도 (최고 속도 대비 비율)")]
    [SerializeField, Range(0.1f, 1f)] private float _endSpeedRatio = 0.8f;
    [Tooltip("베기 시작 순간의 폭발적인 가속 뒤 느려지는 세기. 3.5면 처음 속도가 평균의 약 3.6배, 5면 약 5배")]
    [SerializeField, Range(0.5f, 8f)] private float _burstDecay = 3.5f;
    [Tooltip("준비 동작 동안 반대쪽으로 비트는 각도(도). 비틀었다가 단숨에 풀며 베어 낸다")]
    [SerializeField, Range(0f, 90f)] private float _windbackDegrees = 30f;
    [Tooltip("회전 모션 클립에서 준비 동작이 끝나 팔을 뻗고 도는 자세의 시각(초). 시전 중에는 이 자세로 멈춰 두고 몸 전체를 돌린다")]
    [SerializeField, Min(0f)] private float _spinPoseClipTime = 1.1f;
    [Tooltip("준비 동작(클립 처음 → 도는 자세)을 재생하는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _windupSeconds = 0.2f;
    [Tooltip("시전이 끝난 뒤 남은 클립(마무리 자세)을 재생하는 시간(초). 몸은 이 동안 남은 바퀴를 마저 돌아 정면에서 멈춘다")]
    [SerializeField, Min(0.01f)] private float _finishSeconds = 0.3f;
    // 시전 시작 때 바퀴 수와 Duration으로 정한 최고 속도(도/초). 양수 = 위에서 볼 때 시계 방향
    private float _spinSpeed;
    private float _spinDuration;
    private float _spinElapsed;
    // 지금까지 돈 각도(도)
    private float _spinAngle;
    // 시전이 끝난 뒤 남은 바퀴를 마저 돌며 마무리하는 중
    private bool _settling;
    // 시작할 때의 몸 방향(월드). 몸은 이 방향에서 _spinAngle만큼 돈다
    private Quaternion _spinStartRotation;
    private float _settleSpeed;
    private bool _windupDone;
    private UnityEngine.Animator _animator;
    private int _skillLayer = -1;
    private float _clipLength;
    [Tooltip("적 하나를 벨 때마다 회오리에 더하는 핏방울 수")]
    [SerializeField] private int _bloodPerHit = 6;
    [Tooltip("돌릴 모델 (비우면 Animator가 붙은 자식)")]
    [SerializeField] private Transform _model;
    [Tooltip("동료가 쓸 때 회오리 진하기 배율 (0~1). 플레이어 회오리를 가리지 않게 옅게 한다")]
    [SerializeField, Range(0f, 1f)] private float _companionTornadoOpacity = 0.35f;

    private readonly List<IDamageable> _targets = new();
    // 발광 머티리얼을 덧씌운 무기와 원래 머티리얼, 원래 크기
    private readonly List<Renderer> _glowingWeapons = new();
    private readonly List<Material[]> _weaponMaterials = new();
    private Vector3[] _weaponScales;
    // 무기 크기 진행 (0 = 원래 크기, 1 = _weaponScale배)
    private float _weaponGrow;
    // true면 무기 크기를 서서히가 아니라 바로 바꾼다
    private bool _snapWeaponScale;
    private Light _weaponLight;
    private float _healedThisCast;
    private GameObject _tornado;
    private ParticleSystem _bloodSwirl;
    private ParticleSystem _bloodSpray;
    private ParticleSystem _bloodMist;
    private WhirlwindAxeTrail _axeTrail;
    private CrescentSlashTrail _slashTrail;
    private Quaternion _modelRotation;
    private bool _spinning;

    protected override void Awake()
    {
        base.Awake();
        _axeTrail = GetComponent<WhirlwindAxeTrail>();
        _slashTrail = GetComponent<CrescentSlashTrail>();
        // 초승달 베기 궤적이 있으면 그것만 그린다 (회전 궤적은 쓰지 않는다)
        if (_slashTrail != null) _axeTrail = null;
        _animator = GetComponentInChildren<UnityEngine.Animator>();
        if (_model == null)
        {
            _model = _animator != null && _animator.transform != transform ? _animator.transform : null;
        }
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        EndSettle();
    }

    protected override void Update()
    {
        base.Update();
        if (_spinning)
        {
            UpdateSpin();
        }
        else if (_settling)
        {
            UpdateSettle();
        }

        UpdateWeaponScale();
    }

    // 시전 중: 준비 동작을 빠르게 재생한 뒤 도는 자세로 멈춰 두고, 몸 전체를 속도 곡선대로 돌린다
    private void UpdateSpin()
    {
        _spinElapsed += Time.deltaTime;
        // 클립이 실제로 도는 자세에 닿으면 멈춰 둔다 (전이가 늦게 시작해도 자세가 맞게).
        // 끝내 닿지 못하면(모션이 끊김 등) 준비 시간의 두 배가 지난 뒤 그 자리에서 멈춘다
        if (!_windupDone && (ClipTime() >= _spinPoseClipTime || _spinElapsed >= _windupSeconds * 2f))
        {
            _windupDone = true;
            SetMotionSpeed(0f);
        }

        // 준비 동작이 끝난 뒤부터 돈다. 시전 시간을 넘긴 프레임(시전이 끝나기 직전)은 끝 속도로 이어 돌아 속도가 끊기지 않게 한다
        // 준비 동작 동안은 반대쪽으로 비틀어 두고(_windbackDegrees), 베기 시작하면 그만큼 더 돌아 _spinTurns바퀴 지점에 닿는다
        float spinTime = SpinTime;
        float spun = _spinElapsed - _windupSeconds;
        if (spun < 0f)
        {
            _spinAngle = -_windbackDegrees * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_spinElapsed / _windupSeconds));
        }
        else
        {
            _spinAngle = (spun <= spinTime
                ? _spinSpeed * spinTime * SpinProgress(Mathf.Clamp01(spun / spinTime))
                : _spinSpeed * (spinTime * SpinProgress(1f) + (spun - spinTime) * SpeedAt(1f))) - _windbackDegrees;
        }
        ApplySpin();
    }

    // 시전이 끝난 뒤: 끝 속도로 계속 돌다가 몸이 지금 캐릭터 정면과 맞는 순간 멈춘다
    // (돌던 중에 이동·조준으로 정면이 바뀌어도 그 정면에서 멈춘다)
    private void UpdateSettle()
    {
        // 한 바퀴를 다 돌지 않는 베기(_spinTurns < 1)는 가까운 쪽으로 되돌아와 정면에서 멈춘다 (되감기)
        float step = _settleSpeed * Time.deltaTime;
        float remaining = RemainingToFacing();
        if (remaining > 180f && _spinTurns < 1f)
        {
            float back = 360f - remaining;
            if (back <= step)
            {
                EndSettle();
                return;
            }

            _spinAngle -= step;
            ApplySpin();
            return;
        }

        // 정면을 막 지나쳤으면(남은 각도가 한 바퀴 가까이) 한 바퀴를 더 돌지 않고 그 자리에서 멈춘다
        if (remaining <= step || remaining >= 360f - SettleOvershootDegrees)
        {
            EndSettle();
            return;
        }

        _spinAngle += step;
        ApplySpin();
    }

    // 지금 몸 방향에서 캐릭터 정면까지 도는 방향(시계 방향)으로 남은 각도 (0~360)
    private float RemainingToFacing()
    {
        Quaternion facing = transform.rotation * _modelRotation;
        Quaternion body = SpinRotation();
        return Mathf.Repeat(facing.eulerAngles.y - body.eulerAngles.y, 360f);
    }

    // 시작할 때의 몸 방향(월드)에서 _spinAngle만큼 돈 월드 방향
    private Quaternion SpinRotation()
    {
        return _spinStartRotation * Quaternion.Euler(0f, _spinAngle, 0f);
    }

    // 준비 동작을 뺀, 실제로 도는 시간(초)
    private float SpinTime => Mathf.Max(0.01f, _spinDuration - _windupSeconds);

    // 도는 시간 대비 진행(0~1) → 최고 속도로 돈 시간으로 환산한 진행 (마지막 구간은 _endSpeedRatio까지 느려진다)
    // 시간 비율 t(0~1)일 때의 도는 속도 (최고 속도 1 기준).
    // 베기 시작하는 순간 단숨에 최고 속도로 터졌다가(평균의 약 3~5배, _burstDecay가 클수록 더 세게) 점점 느려지며 베어 낸다
    private float SpeedAt(float t)
    {
        float burst = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.04f));
        return burst * Mathf.Exp(-_burstDecay * t) + 0.03f;
    }

    // 0~t 동안 속도(SpeedAt)를 적분한 값. 최고 속도로 t만큼 돌았을 때를 t로 본다
    private float SpinProgress(float t)
    {
        const int steps = 48;
        float dt = t / steps;
        float sum = 0f;
        for (int i = 0; i < steps; i++)
        {
            sum += SpeedAt((i + 0.5f) * dt) * dt;
        }

        return sum;
    }

    // 몸 회전은 월드 기준으로 준다: 캐릭터 정면(루트)이 이동·조준으로 돌아도 도는 속도가 흔들리지 않는다.
    // 루트에 붙여 돌리면 루트가 물리 프레임마다 계단식으로 도는 만큼 몸이 거꾸로 튀어 멈칫거린다
    private void ApplySpin()
    {
        if (_model != null)
        {
            _model.rotation = SpinRotation();
        }
    }

    // 스킬 레이어에서 E 모션이 재생된 시각(초). E 모션이 아니면 0
    private float ClipTime()
    {
        if (_animator == null || _skillLayer < 0)
        {
            return 0f;
        }

        AnimatorStateInfo state = _animator.IsInTransition(_skillLayer)
            ? _animator.GetNextAnimatorStateInfo(_skillLayer)
            : _animator.GetCurrentAnimatorStateInfo(_skillLayer);
        return state.shortNameHash == SkillEStateId ? state.normalizedTime * _clipLength : 0f;
    }

    private void SetMotionSpeed(float speed)
    {
        if (_animator != null)
        {
            _animator.SetFloat(SkillSpeedId, speed);
        }
    }

    // 마무리를 끝낸다 (끊기거나 꺼졌을 때도 부른다): 몸을 원래 방향으로, 무기와 궤적을 되돌린다
    private void EndSettle()
    {
        bool wasSettling = _settling;
        _settling = false;
        if (_model != null && (wasSettling || _spinning))
        {
            _model.localRotation = _modelRotation;
        }

        _spinning = false;
        RestoreWeaponGlow();
        if (_axeTrail != null)
        {
            _axeTrail.End();
        }

        if (_slashTrail != null)
        {
            _slashTrail.End();
        }

        // 꺼진 채로 끝나면(사망 등) Update가 돌지 않으므로 무기 크기를 바로 되돌린다
        if (!isActiveAndEnabled)
        {
            _snapWeaponScale = true;
            UpdateWeaponScale();
            _snapWeaponScale = false;
        }
    }

    protected override void OnChannelStarted(in SkillCastContext context)
    {
        _healedThisCast = 0f;
        StartTornado();
        ApplyWeaponGlow();
        if (_axeTrail != null)
        {
            _axeTrail.Begin(IsCompanion() ? _companionTornadoOpacity : 1f);
        }

        if (_slashTrail != null)
        {
            _slashTrail.Begin(IsCompanion() ? _companionTornadoOpacity : 1f);
        }

        // 마무리 중에 다시 쓰면 마무리를 끝내고 정면에서 새로 시작한다
        if (_settling)
        {
            _settling = false;
            ApplyEndRotation();
        }

        _spinDuration = Mathf.Max(0.01f, context.Value(SkillKeys.Duration));
        // 최고 속도: 준비 동작 뒤 남은 시간 동안(느려지는 구간 포함) 정확히 _spinTurns바퀴를 돈다
        _spinSpeed = (_spinTurns * 360f + _windbackDegrees) / (SpinTime * SpinProgress(1f));
        _spinElapsed = 0f;
        _spinAngle = 0f;
        _windupDone = false;
        _clipLength = GetSkillClipLength(SkillSlot.E);
        _skillLayer = _animator != null ? _animator.GetLayerIndex(SkillLayerName) : -1;
        if (_model != null)
        {
            _modelRotation = _model.localRotation;
            _spinStartRotation = _model.rotation;
        }

        _spinning = true;
        // 준비 동작(클립 처음 → 도는 자세)을 _windupSeconds 안에 재생한다
        SetMotionSpeed(_spinPoseClipTime / _windupSeconds);
    }

    private void ApplyEndRotation()
    {
        if (_model != null)
        {
            _model.localRotation = _modelRotation;
        }
    }

    protected override void OnTick(in SkillCastContext context, int tickIndex)
    {
        float tickDamage = context.Value(SkillKeys.TickDamage);
        float appliedTotal = 0f;

        SkillTargeting.FindEnemies(gameObject, transform.position, context.Value(SkillKeys.Radius), _targets);
        int drains = 0;
        foreach (IDamageable target in _targets)
        {
            DamageResult result = SkillDamage.Deal(context, target, tickDamage, DamageKind.SkillTick);
            appliedTotal += result.AppliedAmount;
            // 적이 몰려 있어도 흡혈 이펙트는 한 틱에 MaxDrainsPerTick개까지만 만든다 (피해·흡혈은 모두에게 들어간다)
            if (result.AppliedAmount > 0f && drains < MaxDrainsPerTick)
            {
                drains++;
                PlayDrain(target);
            }
        }

        Lifesteal(context, appliedTotal);
    }

    protected override void OnFinished()
    {
        StopTornado();
        // 베기가 끝나면 초승달 궤적은 더 그리지 않는다 (정면으로 되감는 동작이 궤적을 한 번 더 남기지 않게)
        if (_slashTrail != null)
        {
            _slashTrail.End();
        }

        // 끝까지 돌았으면 남은 클립을 빠르게 재생하며 남은 바퀴를 마저 돌아 정면에서 멈춘다.
        // 중간에 끊겼으면(회피·피격·사망) 바로 원래대로 돌린다 (모션은 SkillBehaviour가 끊는다)
        bool completed = _spinning && _spinElapsed >= _spinDuration * 0.9f && isActiveAndEnabled;
        if (!completed)
        {
            EndSettle();
            return;
        }

        _spinning = false;
        _settling = true;
        // 끝 속도 그대로 이어 돈다 (정면이 바뀌어 남은 각도가 커져도 빨라지지 않게, 조금 더 돌고 멈춘다)
        // 정면으로 돌아오는 마무리는 늘어지지 않게 끝 속도(_endSpeedRatio)로 빠르게 돈다
        _settleSpeed = _spinSpeed * Mathf.Max(SpeedAt(1f), _endSpeedRatio);
        float clipLength = GetSkillClipLength(SkillSlot.E);
        SetMotionSpeed(clipLength > _spinPoseClipTime ? (clipLength - _spinPoseClipTime) / _finishSeconds : 1f);
    }

    private bool IsCompanion()
    {
        return TryGetComponent(out PlayerSkill caster) && !caster.IsControlled;
    }

    private void Lifesteal(in SkillCastContext context, float appliedDamage)
    {
        if (Health == null || appliedDamage <= 0f)
        {
            return;
        }

        float cap = Health.Max * context.Value(SkillKeys.LifestealCap);
        float amount = Mathf.Min(appliedDamage * context.Value(SkillKeys.LifestealRate), cap - _healedThisCast);
        if (amount > 0f)
        {
            _healedThisCast += Health.Heal(amount);
        }
    }

    private void StartTornado()
    {
        if (_tornadoPrefab == null)
        {
            return;
        }

        _tornado = Instantiate(_tornadoPrefab, transform);
        _tornado.transform.localPosition = Vector3.zero;
        _tornado.transform.localRotation = Quaternion.identity;
        _bloodSwirl = null;
        _bloodSpray = null;
        _bloodMist = null;
        foreach (ParticleSystem system in _tornado.GetComponentsInChildren<ParticleSystem>())
        {
            switch (system.name)
            {
                case BloodSwirlName:
                    _bloodSwirl = system;
                    break;
                case BloodSprayName:
                    _bloodSpray = system;
                    break;
                case BloodMistName:
                    _bloodMist = system;
                    break;
            }
        }

        // 동료가 쓴 회오리는 반투명하게 (시전 순간에 정하고, 도중에 조작을 바꿔도 그대로 둔다)
        if (IsCompanion() && _companionTornadoOpacity < 1f)
        {
            SetTornadoOpacity(_tornado, _companionTornadoOpacity);
        }
    }

    // 메시 층은 _Fade에 배율을 곱하고, 입자는 시작 색의 알파에 곱한다 (생성한 복제본만 바꾼다)
    private static void SetTornadoOpacity(GameObject tornado, float opacity)
    {
        foreach (TornadoMeshVfx layer in tornado.GetComponentsInChildren<TornadoMeshVfx>())
        {
            layer.SetOpacity(opacity);
        }

        foreach (ParticleSystem system in tornado.GetComponentsInChildren<ParticleSystem>())
        {
            ParticleSystem.MainModule main = system.main;
            main.startColor = ScaleAlpha(main.startColor, opacity);
        }
    }

    private static ParticleSystem.MinMaxGradient ScaleAlpha(ParticleSystem.MinMaxGradient color, float opacity)
    {
        switch (color.mode)
        {
            case ParticleSystemGradientMode.Color:
                return new ParticleSystem.MinMaxGradient(ScaleAlpha(color.color, opacity));
            case ParticleSystemGradientMode.TwoColors:
                return new ParticleSystem.MinMaxGradient(ScaleAlpha(color.colorMin, opacity), ScaleAlpha(color.colorMax, opacity));
            case ParticleSystemGradientMode.Gradient:
                return new ParticleSystem.MinMaxGradient(ScaleAlpha(color.gradient, opacity));
            case ParticleSystemGradientMode.TwoGradients:
                return new ParticleSystem.MinMaxGradient(ScaleAlpha(color.gradientMin, opacity), ScaleAlpha(color.gradientMax, opacity));
            case ParticleSystemGradientMode.RandomColor:
                var random = new ParticleSystem.MinMaxGradient(ScaleAlpha(color.gradient, opacity));
                random.mode = ParticleSystemGradientMode.RandomColor;
                return random;
            default:
                return color;
        }
    }

    private static Color ScaleAlpha(Color color, float opacity)
    {
        color.a *= opacity;
        return color;
    }

    private static Gradient ScaleAlpha(Gradient gradient, float opacity)
    {
        GradientAlphaKey[] alphas = gradient.alphaKeys;
        for (int i = 0; i < alphas.Length; i++)
        {
            alphas[i].alpha *= opacity;
        }

        var scaled = new Gradient { mode = gradient.mode };
        scaled.SetKeys(gradient.colorKeys, alphas);
        return scaled;
    }

    // 바로 지우지 않고 방출만 멈춰, 남은 입자가 흩어지며 사라지게 한다
    private void StopTornado()
    {
        if (_tornado == null)
        {
            return;
        }

        _tornado.transform.SetParent(null, true);
        foreach (ParticleSystem system in _tornado.GetComponentsInChildren<ParticleSystem>())
        {
            system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        foreach (TornadoMeshVfx layer in _tornado.GetComponentsInChildren<TornadoMeshVfx>())
        {
            layer.FadeOut(TornadoFadeSeconds * 0.6f);
        }

        Destroy(_tornado, TornadoFadeSeconds);
        _tornado = null;
        _bloodSwirl = null;
        _bloodSpray = null;
        _bloodMist = null;
    }

    private void PlayDrain(IDamageable target)
    {
        if (_bloodSwirl != null)
        {
            _bloodSwirl.Emit(_bloodPerHit);
        }

        if (_axeTrail != null)
        {
            _axeTrail.AddBlood();
        }

        if (_slashTrail != null)
        {
            _slashTrail.AddBlood();
        }

        SprayBlood(SkillTargeting.GetCenter(target));

        if (_drainPrefab == null)
        {
            return;
        }

        // 몸통 중심은 SkillTargeting이 정한 기준을 쓴다 (자식의 무기 콜라이더를 집지 않게)
        GameObject drain = Instantiate(_drainPrefab, SkillTargeting.GetCenter(target), Quaternion.identity);
        if (drain.TryGetComponent(out BloodDrainVfx vfx))
        {
            vfx.Play(transform);
        }
    }

    // 벤 자리에서 피가 도끼가 도는 방향으로 튀고, 핏빛 안개가 잠깐 핀다 (입자는 월드 공간이라 그 자리에 남는다)
    private void SprayBlood(Vector3 point)
    {
        if (_bloodMist != null)
        {
            var mist = new ParticleSystem.EmitParams { position = point, applyShapeToPosition = true };
            _bloodMist.Emit(mist, 1);
        }

        if (_bloodSpray == null)
        {
            return;
        }

        Vector3 outward = point - transform.position;
        outward.y = 0f;
        outward = outward.sqrMagnitude > 0.0001f ? outward.normalized : transform.forward;
        // 몸은 위에서 볼 때 시계 방향(+Y 회전)으로 돈다: 접선 = 위 × 바깥
        float spin = Mathf.Sign(_spinSpeed);
        Vector3 tangent = Vector3.Cross(Vector3.up, outward) * spin;

        var emit = new ParticleSystem.EmitParams { position = point, applyShapeToPosition = true };
        for (int i = 0; i < SprayPerHit; i++)
        {
            float speed = UnityEngine.Random.Range(0.6f, 1.2f);
            emit.velocity = (tangent * SprayTangentSpeed + outward * SprayOutwardSpeed + Vector3.up * SprayUpSpeed) * speed
                            + UnityEngine.Random.insideUnitSphere * 1.5f;
            _bloodSpray.Emit(emit, 1);
        }
    }

    // 무기 원래 머티리얼 뒤에 발광 머티리얼을 하나 더 붙인다: 같은 메시를 한 번 더 가산으로 그려 원래 색 위에 붉은빛이 더해진다.
    // 무기에서 붉은 조명도 켠다. 크기는 UpdateWeaponScale이 서서히 키운다
    private void ApplyWeaponGlow()
    {
        if (_weapons == null)
        {
            return;
        }

        if (_weaponScales == null || _weaponScales.Length != _weapons.Length)
        {
            _weaponScales = new Vector3[_weapons.Length];
            for (int i = 0; i < _weapons.Length; i++)
            {
                _weaponScales[i] = _weapons[i] != null ? _weapons[i].transform.localScale : Vector3.one;
            }
        }

        if (_weaponGlowMaterial != null && _glowingWeapons.Count == 0)
        {
            foreach (Renderer weapon in _weapons)
            {
                if (weapon == null)
                {
                    continue;
                }

                Material[] originals = weapon.sharedMaterials;
                var glowing = new Material[originals.Length + 1];
                originals.CopyTo(glowing, 0);
                glowing[originals.Length] = _weaponGlowMaterial;
                _glowingWeapons.Add(weapon);
                _weaponMaterials.Add(originals);
                weapon.sharedMaterials = glowing;
            }
        }

        SetWeaponLight(true);
    }

    private void RestoreWeaponGlow()
    {
        for (int i = 0; i < _glowingWeapons.Count; i++)
        {
            if (_glowingWeapons[i] != null)
            {
                _glowingWeapons[i].sharedMaterials = _weaponMaterials[i];
            }
        }

        _glowingWeapons.Clear();
        _weaponMaterials.Clear();
        SetWeaponLight(false);
    }

    // 시전 중에는 _weaponScale배로, 끝나면 원래 크기로 _weaponScaleSeconds 동안 바꾼다
    private void UpdateWeaponScale()
    {
        if (_weaponScales == null)
        {
            return;
        }

        float target = _spinning || _settling ? 1f : 0f;
        if (Mathf.Approximately(_weaponGrow, target))
        {
            return;
        }

        _weaponGrow = _weaponScaleSeconds > 0f && !_snapWeaponScale
            ? Mathf.MoveTowards(_weaponGrow, target, Time.deltaTime / _weaponScaleSeconds)
            : target;
        float scale = Mathf.Lerp(1f, _weaponScale, _weaponGrow);
        for (int i = 0; i < _weapons.Length; i++)
        {
            if (_weapons[i] != null)
            {
                _weapons[i].transform.localScale = _weaponScales[i] * scale;
            }
        }
    }

    private void SetWeaponLight(bool on)
    {
        if (on && _weaponLight == null && _weaponLightIntensity > 0f && _weapons != null && _weapons.Length > 0 && _weapons[0] != null)
        {
            var holder = new GameObject("WhirlwindWeaponLight");
            holder.transform.SetParent(_weapons[0].transform, false);
            holder.transform.localPosition = _weapons[0].localBounds.center;
            _weaponLight = holder.AddComponent<Light>();
            _weaponLight.type = LightType.Point;
            _weaponLight.shadows = LightShadows.None;
        }

        if (_weaponLight == null)
        {
            return;
        }

        _weaponLight.color = _weaponLightColor;
        _weaponLight.intensity = _weaponLightIntensity;
        _weaponLight.range = _weaponLightRange;
        _weaponLight.enabled = on;
    }
}
