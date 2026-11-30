using UnityEngine;

/// <summary>
/// 양손 사격 클립이 팔을 바깥으로 벌려 총구가 정면에서 비껴 있을 때, 두 팔(어깨)을 안쪽으로 돌려 정면을 겨누게 한다.
/// 쏠 때마다(Kick) 몸 전체에 반동을 얹는다: 쏜 팔이 튀고 손목이 뒤늦게 꺾이며, 반대 팔은 살짝 처지고,
/// 상체가 비틀리고 기울며, 가슴이 젖혀지고, 머리는 시선을 지킨다. 쉬는 동안에는 숨 쉬듯 미세하게 흔들린다.
/// 애니메이션이 끝난 뒤(LateUpdate) 몸 축으로만 돌리므로 하체와 이동 방향은 그대로다.
/// 회피처럼 전신 모션 중에는 보정을 풀어서 클립 본래 모습을 해치지 않는다.
/// </summary>
public class RogueMotionBake : MonoBehaviour
{
    // 보정을 걸고 푸는 데 걸리는 시간(초)
    private const float BlendSeconds = 0.1f;

    // 반동 시간 중 올라가는 데 쓰는 비율 (0.35초면 약 0.14초). 작을수록 타격감이 날카롭고, 클수록 부드럽다.
    private const float RiseFraction = 0.4f;

    // 숨쉬기 한 주기(초)
    public const float BreathSeconds = 3.2f;

    public const int Right = 0;
    public const int Left = 1;

    [SerializeField] private Transform _spine;
    [SerializeField] private Transform _chest;
    [SerializeField] private Transform _head;
    [SerializeField] private Transform _rightArm;
    [SerializeField] private Transform _leftArm;
    [SerializeField] private Transform _rightHand;
    [SerializeField] private Transform _leftHand;

    [Header("조준 자세 보정")]
    [Tooltip("두 팔을 안쪽(정면 쪽)으로 모으는 각도. 클립은 총구가 49° 벌어져 있다. 줄이면 팔이 더 벌어진다.")]
    [SerializeField] private float _inwardYaw = 30f;
    [Tooltip("두 팔을 아래로 내리는 각도. 총구가 수평에서 위로 올라간 만큼 준다.")]
    [SerializeField] private float _downPitch = 22f;

    [Header("쏠 때 반동")]
    [Tooltip("쏜 팔이 위로 튀는 각도")]
    [SerializeField] private float _kickPitch = 18f;
    [Tooltip("쏜 팔이 바깥으로 흔들리는 각도")]
    [SerializeField] private float _kickYaw = 12f;
    [Tooltip("쏜 손목이 위로 꺾이는 각도. 팔보다 늦게 따라온다(여운).")]
    [SerializeField] private float _wristFlick = 14f;
    [Tooltip("손목이 팔보다 늦게 움직이는 시간(초)")]
    [SerializeField] private float _wristDelay = 0.05f;
    [Tooltip("반대쪽 팔이 쏜 팔을 따라 살짝 처지는 각도")]
    [SerializeField] private float _offhandDrop = 5f;
    [Tooltip("쏜 쪽 어깨가 뒤로 빠지도록 상체를 비트는 각도")]
    [SerializeField] private float _torsoTwist = 14f;
    [Tooltip("쏜 쪽으로 상체가 기우는 각도 (체중 이동)")]
    [SerializeField] private float _torsoRoll = 6f;
    [Tooltip("쏠 때 가슴이 뒤로 젖혀지는 각도")]
    [SerializeField] private float _chestLean = 7f;
    [Tooltip("상체가 비틀린 만큼 머리를 반대로 돌려 시선을 지키는 비율 (1이면 완전히 정면 유지)")]
    [SerializeField, Range(0f, 1f)] private float _headCounter = 0.7f;
    [Tooltip("반동이 사라지는 데 걸리는 시간(초). 평타 간격에 가깝게 두면 연사 때 몸이 끊기지 않고 이어서 흔들린다. 공속이 빠르면 그만큼 짧아진다.")]
    [SerializeField] private float _kickSeconds = 0.35f;

    [Header("우클릭 부채꼴 사격")]
    [Tooltip("준비 시간(초). 이 시점이 발사(판정)이고 두 팔이 가장 넓게 벌어진다. 기획서: 0.18초")]
    [SerializeField] private float _fanWindup = 0.18f;
    [Tooltip("발사 뒤 원래 자세로 돌아오는 시간(초). 기획서: 0.22초")]
    [SerializeField] private float _fanRecover = 0.22f;
    [Tooltip("준비 중에 두 팔이 가슴 앞으로 안쪽으로 모이는 각도 (벌리기 직전 X자로 감기)")]
    [SerializeField] private float _fanCross = 26f;
    [Tooltip("발사 순간 팔이 바깥으로 더 벌어지는 각도. 기본 조준 자세(총구 약 ±18°)에 더해져 부채꼴 끝(±50°)을 향한다.")]
    [SerializeField] private float _fanOpen = 32f;
    [Tooltip("부채꼴 사격에서 가슴이 더 젖혀지는 각도 (평타 반동에 더해진다)")]
    [SerializeField] private float _fanLean = 6f;

    [Header("쉬는 동안")]
    [Tooltip("숨 쉬듯 가슴·팔이 흔들리는 각도")]
    [SerializeField] private float _breathDegrees = 1.2f;

    private readonly float[] _kickStart = { -10f, -10f };
    private readonly float[] _kickLength = { 0.35f, 0.35f };
    private static readonly int DeathTagHash = Animator.StringToHash("Death");
    private static readonly int ReviveTagHash = Animator.StringToHash("Revive");

    private PlayerAnimator _animator;
    private Animator _model;
    private int _fullBodyLayer = -1;
    private float _weight = 1f;
    private float _fanStart = -100f;

    /// <summary>부채꼴 사격 모션 전체 길이(준비 + 복귀). 굽기 도구가 클립 길이로 쓴다.</summary>
    public float FanSeconds => _fanWindup + _fanRecover;

    /// <summary>우클릭 부채꼴 사격을 time 시각에 시작한다. 준비가 끝나는 시점에 양손이 동시에 쏘며 반동이 터진다.</summary>
    public void StartFan(float time)
    {
        _fanStart = time;
        for (int side = Right; side <= Left; side++)
        {
            _kickStart[side] = time + _fanWindup;
            _kickLength[side] = _fanRecover;
        }
    }

    /// <summary>side(Right 또는 Left) 팔로 방금 쐈다. 반동을 시작한다. speedScale이 크면(공속이 빠르면) 반동도 그만큼 빨리 끝난다.</summary>
    public void Kick(int side, float speedScale = 1f)
    {
        _kickStart[side] = Time.time;
        _kickLength[side] = _kickSeconds / Mathf.Max(speedScale, 0.1f);
    }

    private void Awake()
    {
        _animator = GetComponent<PlayerAnimator>();
        _model = GetComponentInChildren<Animator>();
        if (_model != null)
            _fullBodyLayer = _model.GetLayerIndex("FullBody");
    }

    private void LateUpdate()
    {
        // 피격·사망·부활: FullBody 모션이 이미 자세를 통째로 바꿔 놓았으니 보정을 바로 끈다(서서히 빼면 그 자세 위에 보정이 한동안 얹힌다)
        if (_animator.IsDead || _animator.IsHitReacting || IsDeathOrReviveMotion())
            _weight = 0f;
        else
            _weight = Mathf.MoveTowards(_weight, _animator.IsDodging ? 0f : 1f, Time.deltaTime / BlendSeconds);

        Apply(Time.time);
    }

    // 쓰러지는 중·누워 있는 중·일어나는 중(태그 Death·Revive). Revive는 PlayerAnimator가 노출하지 않아 FullBody 레이어를 직접 본다.
    // 되살아난 직후 한 프레임은 IsDead가 이미 false인데 상태 정보가 아직 Death라서 이 검사가 그 틈을 메운다.
    private bool IsDeathOrReviveMotion()
    {
        if (_fullBodyLayer < 0)
            return false;

        int current = _model.GetCurrentAnimatorStateInfo(_fullBodyLayer).tagHash;
        if (current == DeathTagHash || current == ReviveTagHash)
            return true;

        if (!_model.IsInTransition(_fullBodyLayer))
            return false;

        int next = _model.GetNextAnimatorStateInfo(_fullBodyLayer).tagHash;
        return next == DeathTagHash || next == ReviveTagHash;
    }

    /// <summary>time 시각의 반동과 숨쉬기를 지금 애니메이션 포즈 위에 얹는다. LateUpdate와 굽기 도구(RogueShootBaker)가 같이 쓴다.</summary>
    public void Apply(float time)
    {
        float kickRight = KickAmount(Right, 0f, time) * _weight;
        float kickLeft = KickAmount(Left, 0f, time) * _weight;
        float side = kickLeft - kickRight;            // 오른손이 쏘면 -1, 왼손이 쏘면 +1
        float any = Mathf.Max(kickRight, kickLeft);   // 어느 손이든 쏘면 1

        // 쉬는 동안만 숨쉬기: 쏘면 반동이 이어받도록 줄인다
        float breath = Mathf.Sin(time * Mathf.PI * 2f / BreathSeconds) * _breathDegrees * (1f - any) * _weight;

        // 위에서 아래로: 상체를 비틀고 기울인 뒤(팔과 머리는 그 자식이라 따라간다), 가슴을 젖히고, 머리를 되돌리고, 팔과 손목을 얹는다
        _spine.rotation = Quaternion.AngleAxis(_torsoTwist * side, Vector3.up) * Quaternion.AngleAxis(_torsoRoll * side, transform.forward) * _spine.rotation;
        float lean = _chestLean + (IsFanning(time) ? _fanLean : 0f);
        _chest.rotation = Quaternion.AngleAxis(breath - lean * any, transform.right) * _chest.rotation;
        _head.rotation = Quaternion.AngleAxis(-_torsoTwist * side * _headCounter, Vector3.up) * _head.rotation;

        float yaw = _inwardYaw * _weight;
        float pitch = _downPitch * _weight;
        float sweep = FanSweep(time) * _weight;   // 부채꼴 사격: 오른팔은 바깥(+), 왼팔은 반대(-)로 벌어진다
        _rightArm.rotation = ArmOffset(-yaw + _kickYaw * kickRight + sweep, pitch - _kickPitch * kickRight + _offhandDrop * kickLeft - breath) * _rightArm.rotation;
        _leftArm.rotation = ArmOffset(yaw - _kickYaw * kickLeft - sweep, pitch - _kickPitch * kickLeft + _offhandDrop * kickRight - breath) * _leftArm.rotation;

        // 손목은 팔보다 늦게 꺾여서 반동이 채찍처럼 이어지는 여운을 만든다
        float flickRight = KickAmount(Right, _wristDelay, time) * _weight;
        float flickLeft = KickAmount(Left, _wristDelay, time) * _weight;
        _rightHand.rotation = Quaternion.AngleAxis(-_wristFlick * flickRight, transform.right) * _rightHand.rotation;
        _leftHand.rotation = Quaternion.AngleAxis(-_wristFlick * flickLeft, transform.right) * _leftHand.rotation;
    }

    private bool IsFanning(float time)
    {
        float t = time - _fanStart;
        return t >= 0f && t < FanSeconds;
    }

    // 부채꼴 사격에서 팔이 바깥으로 벌어진 각도(도). 준비 중에는 안쪽으로 모였다가(X자 감기) 발사 순간 가장 넓게 벌어지고,
    // 이후 코사인으로 원래 자세로 돌아온다. 시작과 끝은 0이고 기울기도 0이라 포즈가 점프하지 않는다.
    private float FanSweep(float time)
    {
        float t = time - _fanStart;
        if (t < 0f || t >= FanSeconds)
            return 0f;

        if (t < _fanWindup)
        {
            float x = t / _fanWindup;
            float open = x * x * (3f - 2f * x);
            return _fanOpen * open - _fanCross * Mathf.Sin(Mathf.PI * x);
        }

        float y = (t - _fanWindup) / _fanRecover;
        return _fanOpen * 0.5f * (1f + Mathf.Cos(Mathf.PI * y));
    }

    // 오른쪽으로 yawDegrees 돌린 뒤, 몸의 오른쪽 축으로 pitchDegrees 아래로 내린다
    private Quaternion ArmOffset(float yawDegrees, float pitchDegrees)
    {
        return Quaternion.AngleAxis(pitchDegrees, transform.right) * Quaternion.AngleAxis(yawDegrees, Vector3.up);
    }

    // 반동 세기 0~1. 쏜 직후 짧게 부드럽게 올라가 정점에 닿고(smoothstep), 이어서 코사인으로 부드럽게 가라앉는다.
    // 시작과 끝에서 기울기가 0이라 포즈가 한 프레임에 점프하지 않는다. delay만큼 늦게 시작한다(손목 여운).
    private float KickAmount(int side, float delay, float time)
    {
        float t = (time - _kickStart[side] - delay) / _kickLength[side];
        if (t <= 0f || t >= 1f)
            return 0f;

        if (t < RiseFraction)
        {
            float x = t / RiseFraction;
            return x * x * (3f - 2f * x);
        }

        float fall = (t - RiseFraction) / (1f - RiseFraction);
        return 0.5f * (1f + Mathf.Cos(fall * Mathf.PI));
    }
}
