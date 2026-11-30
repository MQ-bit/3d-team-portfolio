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
    // 베며 앞으로 디디는 거리 (SkillData 키. 없으면 0이라 디디지 않는다)
    private const string StepDistanceKey = "StepDistance";
    // 마무리 모션이 멈춘 자세에서 제 속도까지 오르는 시간, 정면으로 되감을 때 부드럽게 따라가는 시간 (연출 파라미터)
    private const float FinishRampSeconds = 0.1f;
    // 마무리에서 흡혈 줄기를 띄운 뒤 몸에서 흡혈 기운이 피어오르기까지 (줄기가 끌려오는 시간, 연출 파라미터)
    private const float AbsorbDelaySeconds = 0.32f;
    private const float SettleSmoothSeconds = 0.07f;
    // 다 돈 뒤 정면을 이만큼(도) 이내로 지나쳤으면 정면으로 다시 한 바퀴 돌지 않고 멈춘다 (연출 여유값)
    private const float SettleOvershootDegrees = 45f;
    // 베기 반경이 기본에서 바뀐 비율로 무기·궤적·회오리를 키울 때의 한계 (연출 파라미터)
    private const float MinRadiusScale = 0.5f;
    // 조준 지점이 이보다 가까우면(발밑) 방향이 불안정해 지금 방향 그대로 벤다 (판정 여유값)
    private const float MinAimSqrDistance = 0.01f;
    private const float MaxRadiusScale = 2f;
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
    [Tooltip("흡혈 줄기가 다 빨려 들 즈음 시전자 몸에서 피어오르는 흡혈 기운 (비우면 없다)")]
    [SerializeField] private GameObject _absorbPrefab;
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
    [Tooltip("베기(몸이 도는 구간)에 걸리는 시간(초). 이 짧은 시간 안에 단숨에 베고, 남은 시전 시간은 벤 자세로 버틴다")]
    [SerializeField, Min(0.02f)] private float _slashSeconds = 0.08f;
    [Tooltip("베기 끝에서 살짝 느려지는 속도 (최고 속도 대비). 그 직후 끊어지듯 멈춘다")]
    [SerializeField, Range(0.1f, 1f)] private float _slashEndSpeed = 0.55f;
    [Tooltip("준비 동작 동안 반대쪽으로 비트는 각도(도). 비틀었다가 단숨에 풀며 베어 낸다")]
    [SerializeField, Range(0f, 90f)] private float _windbackDegrees = 30f;
    [Tooltip("회전 모션 클립에서 준비 동작이 끝나 팔을 뻗고 도는 자세의 시각(초). 시전 중에는 이 자세로 멈춰 두고 몸 전체를 돌린다")]
    [SerializeField, Min(0f)] private float _spinPoseClipTime = 1.1f;
    [Tooltip("준비 동작(클립 처음 → 도는 자세)을 재생하는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _windupSeconds = 0.2f;
    [Tooltip("시전이 끝난 뒤 남은 클립(마무리 자세)을 재생하는 시간(초). 몸은 이 동안 남은 바퀴를 마저 돌아 정면에서 멈춘다")]
    [SerializeField, Min(0.01f)] private float _finishSeconds = 0.3f;
    [Tooltip("켜면 클립을 멈추지 않고 _clipSpeed배로 끝까지 틀고, 몸 회전을 클립 시간에 묶는다 (준비→베기→버티기→되감기가 한 시간축으로 이어진다)")]
    [SerializeField] private bool _clipDriven = true;
    [Tooltip("클립 재생 배속 (시작부터 끝까지 일정)")]
    [SerializeField, Min(0.1f)] private float _clipSpeed = 1.25f;
    [Tooltip("클립 시각(초): x 베기 시작, y 베기 끝(이어서 감속하며 따라 휘둘림), z 따라 휘둘림이 멈추고 정면으로 되감기 시작, w 되감기 끝")]
    [SerializeField] private Vector4 _clipMarks = new(0.38f, 0.48f, 0.53f, 1.0f);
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
    private readonly HashSet<IDamageable> _drainTargets = new();   // 이번 시전에서 벤 적 (마무리 때 흡혈 줄기를 끌어온다)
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
    private AxeBladeAfterimage _afterimage;
    private Quaternion _modelRotation;
    private bool _spinning;
    private PlayerMovement _movement;
    private PlayerAim _aim;
    private bool _stepped;
    private bool _clipSeen;
    private float _slashOpacity = 1f;   // 이번 시전 궤적의 진하기 (동료가 쓰면 옅게)
    private float _stepDistance;   // 이번 시전에서 베며 앞으로 디디는 거리(m, SkillData StepDistance)
    private float _radiusScale = 1f;   // 이번 시전의 베기 반경 ÷ 기본 반경 (무기·궤적·회오리 크기에 곱한다)
    private float _finishMotionSpeed;
    private float _finishMotionTarget;
    private float _settleVelocity;

    protected override void Awake()
    {
        base.Awake();
        _axeTrail = GetComponent<WhirlwindAxeTrail>();
        _slashTrail = GetComponent<CrescentSlashTrail>();
        _afterimage = GetComponent<AxeBladeAfterimage>();
        // 초승달 베기 궤적이 있으면 그것만 그린다 (회전 궤적은 쓰지 않는다)
        if (_slashTrail != null) _axeTrail = null;
        _animator = GetComponentInChildren<UnityEngine.Animator>();
        _movement = GetComponent<PlayerMovement>();
        _aim = GetComponent<PlayerAim>();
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
    // 클립 시간 하나에 묶인 몸 회전: 준비(비틀기) → 베기 → 버티기 → 정면으로 되감기. 클립을 멈추지 않고 일정한 배속으로 끝까지 틀어
    // 팔 모션과 몸 회전이 같은 시간축을 따라가므로 중간에 멈칫하거나 튀지 않는다
    private float ClipDrivenAngle(float t)
    {
        float s0 = _clipMarks.x, s1 = _clipMarks.y, r0 = _clipMarks.z, r1 = _clipMarks.w;
        float total = _spinTurns * 360f + _windbackDegrees;
        float end = total - _windbackDegrees;
        float facing = Mathf.Round(end / 360f) * 360f;
        if (t < s0)
        {
            return -_windbackDegrees * Mathf.SmoothStep(0f, 1f, t / s0);
        }

        if (t < s1)
        {
            float u = (t - s0) / (s1 - s0);
            return total * SpinProgress(u) / SpinProgress(1f) - _windbackDegrees;
        }

        // 베기 끝 속도를 그대로 이어받아 r0까지 고르게 줄이며 조금 더 돌고(따라 휘둘림), 멈춘 그 자리에서 바로 정면으로 되감는다.
        // 속도가 한 번도 뚝 끊기지 않아(멈춤 구간 없음) 베기→되감기가 한 동작으로 이어진다
        float follow = Mathf.Max(0.001f, r0 - s1);
        float v1 = total / SpinProgress(1f) * SpeedAt(1f) / (s1 - s0);
        float peak = end + v1 * follow * 0.5f;
        if (t < r0)
        {
            float f = (t - s1) / follow;
            return end + v1 * follow * (f - f * f * 0.5f);
        }

        return t < r1 ? Mathf.Lerp(peak, facing, Mathf.SmoothStep(0f, 1f, (t - r0) / (r1 - r0))) : facing;
    }

    private void UpdateClipDriven()
    {
        _spinElapsed += Time.deltaTime;
        float t = ClipTime();
        if (t > 0f)
        {
            _clipSeen = true;
        }

        // 베기가 시작되는 클립 시각: 앞발을 디디며 나가고 도끼날 잔상을 켠다. 베기가 끝나면 잔상을 끈다
        if (!_stepped && t >= _clipMarks.x)
        {
            _stepped = true;
            if (_afterimage != null)
            {
                _afterimage.SetEmitting(true);
            }

            // 궤적은 베기 시작부터 그린다 (준비 자세에서 도끼가 몸 가까이 있을 때부터 그리면 몸에서 뻗는 막대가 생긴다)
            if (_slashTrail != null)
            {
                _slashTrail.Begin(_slashOpacity);
            }

            if (_movement != null && _stepDistance > 0f)
            {
                _movement.Leap(transform.forward, _stepDistance, (_clipMarks.y - _clipMarks.x) / _clipSpeed);
            }
        }

        if (_stepped && t >= _clipMarks.y + 0.04f && _afterimage != null)
        {
            _afterimage.SetEmitting(false);
        }

        // 따라 휘둘림이 멈추고 되감기 시작하면 궤적을 끊는다 (되감는 동작이 궤적을 거꾸로 덧그리지 않게)
        if (t >= _clipMarks.z && _slashTrail != null)
        {
            _slashTrail.End();
        }

        _spinAngle = ClipDrivenAngle(t);
        ApplySpin();
    }

    private void UpdateSpin()
    {
        if (_clipDriven)
        {
            UpdateClipDriven();
            return;
        }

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
            // 베기 첫 프레임: 앞발을 디디며 앞으로 살짝 미끄러져 나간다
            if (!_stepped)
            {
                _stepped = true;
                if (_afterimage != null)
                {
                    _afterimage.SetEmitting(true);
                }
                if (_movement != null && _stepDistance > 0f)
                {
                    _movement.Leap(transform.forward, _stepDistance, Mathf.Max(0.02f, spinTime));
                }
            }

            // 베고 난 뒤에는 그 자리에서 멈춰 버틴다 (끊어지는 느낌)
            _spinAngle = _spinSpeed * spinTime * SpinProgress(Mathf.Clamp01(spun / spinTime)) - _windbackDegrees;
        }
        ApplySpin();
    }

    // 시전이 끝난 뒤: 끝 속도로 계속 돌다가 몸이 지금 캐릭터 정면과 맞는 순간 멈춘다
    // (돌던 중에 이동·조준으로 정면이 바뀌어도 그 정면에서 멈춘다)
    private void UpdateSettle()
    {
        if (_clipDriven)
        {
            // 클립이 끝나면(또는 E 모션을 벗어나면) 정면에 맞춰 마무리한다
            float t = ClipTime();
            if ((_clipSeen && t <= 0f) || t >= _clipLength - 0.02f || t >= _clipMarks.w + 0.05f)
            {
                EndSettle();
                return;
            }

            UpdateClipDriven();
            return;
        }

        // 한 바퀴를 다 돌지 않는 베기(_spinTurns < 1)는 가까운 쪽으로 되돌아와 정면에서 멈춘다 (되감기)
        // 마무리 모션은 멈춰 있던 클립을 갑자기 빠르게 틀지 않고 짧게 가속해 이어 재생한다
        _finishMotionSpeed = Mathf.MoveTowards(_finishMotionSpeed, _finishMotionTarget, _finishMotionTarget * Time.deltaTime / FinishRampSeconds);
        SetMotionSpeed(_finishMotionSpeed);

        float step = _settleSpeed * Time.deltaTime;
        float remaining = RemainingToFacing();
        if (remaining > 180f && _spinTurns < 1f)
        {
            // 되감기는 일정한 속도로 돌다 뚝 멈추지 않고, 부드럽게 가속했다가 정면에 다가갈수록 감속해 멈춘다
            float back = 360f - remaining;
            if (back <= 0.5f)
            {
                EndSettle();
                return;
            }

            float target = _spinAngle - back;
            _spinAngle = Mathf.SmoothDamp(_spinAngle, target, ref _settleVelocity, SettleSmoothSeconds, _settleSpeed);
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
    private float SpinTime => Mathf.Clamp(_slashSeconds, 0.01f, Mathf.Max(0.01f, _spinDuration - _windupSeconds));

    // 도는 시간 대비 진행(0~1) → 최고 속도로 돈 시간으로 환산한 진행 (마지막 구간은 _endSpeedRatio까지 느려진다)
    // 시간 비율 t(0~1)일 때의 도는 속도 (최고 속도 1 기준).
    // 거의 처음부터 최고 속도로 일정하게 베다가, 마지막 25%에서만 _slashEndSpeed까지 살짝 느려진다 (그 뒤 끊어지듯 멈춘다)
    private float SpeedAt(float t)
    {
        float start = Mathf.SmoothStep(0.3f, 1f, Mathf.Clamp01(t / 0.08f));
        float end = t < 0.75f ? 1f : Mathf.Lerp(1f, _slashEndSpeed, (t - 0.75f) / 0.25f);
        return start * end;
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
            if (_afterimage != null)
            {
                _afterimage.SetEmitting(false);
            }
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
        // 마우스(조준 지점) 쪽을 바라보고 벤다: 회전 시작 자세·디딤·베기 방향이 모두 그쪽이 되도록 먼저 몸을 돌린다
        FaceAimPoint(context.AimPoint, context.Value(SkillKeys.Duration));
        _healedThisCast = 0f;
        _stepDistance = context.Value(StepDistanceKey);
        // 특성(깊은 발도 등)으로 베기 반경이 바뀌면 무기·궤적·회오리를 같은 비율로 키워 보이는 범위를 판정에 맞춘다
        float baseRadius = context.Skill != null ? context.Skill.Get(SkillKeys.Radius, context.Rank) : 0f;
        _radiusScale = baseRadius > 0f ? Mathf.Clamp(context.Value(SkillKeys.Radius) / baseRadius, MinRadiusScale, MaxRadiusScale) : 1f;
        StartTornado();
        ApplyWeaponGlow();
        if (_axeTrail != null)
        {
            _axeTrail.Begin(IsCompanion() ? _companionTornadoOpacity : 1f);
        }

        _slashOpacity = IsCompanion() ? _companionTornadoOpacity : 1f;
        if (_slashTrail != null && !_clipDriven)
        {
            _slashTrail.Begin(_slashOpacity);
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
        _stepped = false;
        _clipSeen = false;
        _clipLength = GetSkillClipLength(SkillSlot.E);
        _skillLayer = _animator != null ? _animator.GetLayerIndex(SkillLayerName) : -1;
        if (_model != null)
        {
            _modelRotation = _model.localRotation;
            _spinStartRotation = _model.rotation;
        }

        _spinning = true;
        // 준비 동작(클립 처음 → 도는 자세)을 _windupSeconds 안에 재생한다
        SetMotionSpeed(_clipDriven ? _clipSpeed : _spinPoseClipTime / _windupSeconds);
    }

    // 시전 순간 몸을 조준 지점 쪽으로 바로 돌린다 (부드럽게 돌면 디딤이 돌기 전 방향으로 나간다). 시전 동안은 이동 입력으로 돌지 않게 그 방향을 붙든다.
    // 조준 지점이 발밑이면 지금 방향 그대로 쓴다. PlayerAim이 없는 몸(동료 등)은 몸만 돌린다
    private void FaceAimPoint(Vector3 aimPoint, float holdSeconds)
    {
        Vector3 direction = aimPoint - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < MinAimSqrDistance)
        {
            return;
        }

        var look = Quaternion.LookRotation(direction.normalized);
        if (Body != null)
        {
            Body.rotation = look;
        }

        transform.rotation = look;
        if (_aim != null)
        {
            _aim.Face(direction);
            _aim.Hold(holdSeconds);
        }
    }

    private void ApplyEndRotation()
    {
        if (_model != null)
        {
            _model.localRotation = _modelRotation;
        }
    }

    // 발도 준비 동작(_windupSeconds) 동안은 베지 않는다. 베기가 시작되는 순간부터 틱 피해가 들어간다
    protected override float FirstTickDelay(in SkillCastContext context)
    {
        return _clipDriven ? _clipMarks.x / _clipSpeed : _windupSeconds;
    }

    protected override void OnTick(in SkillCastContext context, int tickIndex)
    {
        float tickDamage = context.Value(SkillKeys.TickDamage);
        float appliedTotal = 0f;
        // 베기가 시작되는 첫 틱에 화면을 살짝 흔들어 발도의 무게를 준다 (조작 중인 캐릭터가 아니면 CameraShake가 약하게 한다)
        if (tickIndex == 0)
        {
            // 11/29 (송재현): 휘두르는 소리도 시전 시작이 아니라 실제로 베기 시작하는 이 순간에 낸다
            SoundManager.Play(SoundId.Skill_Whirlwind_Spin, transform.position, gameObject);
            CameraShake.Play(ShakeKind.BerserkSlash, gameObject, transform.position, transform.forward);
        }

        SkillTargeting.FindEnemies(gameObject, transform.position, context.Value(SkillKeys.Radius), _targets);
        int drains = 0;
        foreach (IDamageable target in _targets)
        {
            DamageResult result = SkillDamage.Deal(context, target, tickDamage, DamageKind.SkillTick);
            appliedTotal += result.AppliedAmount;
            // 벨 때는 피만 튀기고, 흡혈 줄기는 마무리 때 벤 적들에게서 한꺼번에 끌어온다 (적이 몰려 있어도 한 틱에 MaxDrainsPerTick명까지 표시)
            if (result.AppliedAmount > 0f && drains < MaxDrainsPerTick)
            {
                drains++;
                PlaySlashHit(target);
                _drainTargets.Add(target);
            }
        }

        Lifesteal(context, appliedTotal);
    }

    protected override void OnFinished()
    {
        // 다 베었으면(중간에 끊기지 않았으면) 벤 적들에게서 흡혈해 마무리한다
        if (_spinning && isActiveAndEnabled)
        {
            PlayDrains();
        }
        else
        {
            _drainTargets.Clear();
        }

        StopTornado();
        // 붙들어 둔 방향을 풀어, 끝난 뒤 이동·회피 방향으로 바로 돌 수 있게 한다
        if (_aim != null)
        {
            _aim.CancelFacing();
        }

        // 베기가 끝나면 초승달 궤적은 더 그리지 않는다 (정면으로 되감는 동작이 궤적을 한 번 더 남기지 않게)
        if (_slashTrail != null)
        {
            _slashTrail.End();
            if (_afterimage != null)
            {
                _afterimage.SetEmitting(false);
            }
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
        if (_clipDriven)
        {
            return;   // 클립은 같은 배속 그대로 끝까지 흐르고, 몸 회전도 클립 시간을 따라 되감긴다
        }

        // 끝 속도 그대로 이어 돈다 (정면이 바뀌어 남은 각도가 커져도 빨라지지 않게, 조금 더 돌고 멈춘다)
        // 정면으로 돌아오는 마무리는 늘어지지 않게 끝 속도(_endSpeedRatio)로 빠르게 돈다
        _settleSpeed = _spinSpeed * Mathf.Max(SpeedAt(1f), _endSpeedRatio);
        float clipLength = GetSkillClipLength(SkillSlot.E);
        _finishMotionTarget = clipLength > _spinPoseClipTime ? (clipLength - _spinPoseClipTime) / _finishSeconds : 1f;
        _finishMotionSpeed = 0f;
        _settleVelocity = 0f;
        SetMotionSpeed(0f);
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
        _tornado.transform.localScale *= _radiusScale;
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

    // 베는 순간: 피를 튀기고 궤적을 번쩍인다
    private void PlaySlashHit(IDamageable target)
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
    }

    // 마무리: 이번 시전에 벤 적들에게서 피 줄기를 시전자에게 끌어오고, 다 빨려 들 즈음 몸에서 흡혈 기운이 피어오른다
    private void PlayDrains()
    {
        int played = 0;
        foreach (IDamageable target in _drainTargets)
        {
            if (target is not Component component || component == null || played >= MaxDrainsPerTick * 2)
            {
                continue;
            }

            played++;
            if (_drainPrefab == null)
            {
                continue;
            }

            // 몸통 중심은 SkillTargeting이 정한 기준을 쓴다 (자식의 무기 콜라이더를 집지 않게)
            GameObject drain = Instantiate(_drainPrefab, SkillTargeting.GetCenter(target), Quaternion.identity);
            if (drain.TryGetComponent(out BloodDrainVfx vfx))
            {
                vfx.Play(transform);
            }
        }

        _drainTargets.Clear();
        if (played > 0 && _absorbPrefab != null)
        {
            StartCoroutine(PlayAbsorbAfter(AbsorbDelaySeconds));
        }
    }

    private System.Collections.IEnumerator PlayAbsorbAfter(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        Instantiate(_absorbPrefab, transform.position, Quaternion.identity, transform);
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
        float scale = Mathf.Lerp(1f, _weaponScale * _radiusScale, _weaponGrow);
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
