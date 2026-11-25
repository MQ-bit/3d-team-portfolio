using UnityEngine;

/// <summary>
/// 난사 중 두 팔을 원하는 방향으로 겨누게 하는 IK 보정. 애니메이션이 끝난 뒤(LateUpdate) 팔마다 다음 순서로 자세를 고친다.
/// 1) 팔꿈치를 편다(Straighten 비율만큼). 2) 위팔을 돌려 아래팔(팔꿈치→손, 석궁이 놓인 축)이 조준 방향을 향하게 한다.
/// 3) 아래팔 축을 중심으로 위팔을 비틀어 팔꿈치가 아래·바깥을 보게 한다(팔꿈치가 위로 들리지 않게).
/// 조준은 몸 기준 각도(yaw: 오른쪽이 +, pitch: 위가 +)로 받고, 바뀌면 BlendSeconds 동안 따라간다.
/// 쏠 때(Recoil) 그 팔이 위로 튀었다가 돌아온다. 난사는 캐릭터만 실제 시간으로 움직이므로 시간은 모두 실제 시간이다.
/// Begin과 End 사이에만 보정하고, End 뒤에는 서서히 클립 자세로 돌아간다.
/// </summary>
[DefaultExecutionOrder(200)]
public class StrafeArmAim : MonoBehaviour
{
    public const int Right = 0;
    public const int Left = 1;

    // 팔꿈치가 거의 펴졌을 때 각도가 0이 되면 굽힘 축을 구할 수 없으므로 이보다 펴지 않는다 (판정 여유값)
    private const float MinBendDegrees = 4f;

    [SerializeField] private Transform _rightUpperArm;
    [SerializeField] private Transform _rightLowerArm;
    [SerializeField] private Transform _rightHand;
    [SerializeField] private Transform _leftUpperArm;
    [SerializeField] private Transform _leftLowerArm;
    [SerializeField] private Transform _leftHand;

    [Header("연출")]
    [Tooltip("새 조준 방향으로 넘어가는 시간(실제 시간 초). 짧을수록 팔이 휙 꺾인다")]
    [SerializeField] private float _blendSeconds = 0.035f;
    [Tooltip("보정을 켜고 끄는 시간(실제 시간 초)")]
    [SerializeField] private float _fadeSeconds = 0.12f;
    [Tooltip("Straighten이 1일 때 팔꿈치 각도(도). 0이면 일자로 편다")]
    [SerializeField] private float _straightBend = 18f;
    [Tooltip("쏠 때 팔이 위로 튀는 각도(도)")]
    [SerializeField] private float _recoilDegrees = 14f;
    [Tooltip("반동이 가라앉는 시간(실제 시간 초)")]
    [SerializeField] private float _recoilSeconds = 0.12f;
    [Tooltip("팔꿈치를 아래·바깥으로 돌리는 세기 (0이면 클립의 팔꿈치 방향을 그대로 둔다)")]
    [SerializeField, Range(0f, 1f)] private float _elbowDown = 0.7f;
    [Tooltip("어깨에서 석궁 끝까지의 대략적인 거리(m). 화살이 나가는 위치를 정한다")]
    [SerializeField] private float _muzzleReach = 0.7f;

    private readonly Arm[] _arms = new Arm[2];
    private float _weight;
    private bool _active;

    private struct Arm
    {
        public Transform Upper;
        public Transform Lower;
        public Transform Hand;
        public float Yaw;
        public float Pitch;
        public float Straighten;
        public float TargetYaw;
        public float TargetPitch;
        public float TargetStraighten;
        public float RecoilTime;
    }

    private void Awake()
    {
        _arms[Right] = new Arm { Upper = _rightUpperArm, Lower = _rightLowerArm, Hand = _rightHand, RecoilTime = float.NegativeInfinity };
        _arms[Left] = new Arm { Upper = _leftUpperArm, Lower = _leftLowerArm, Hand = _leftHand, RecoilTime = float.NegativeInfinity };
    }

    /// <summary>보정을 켠다. 두 팔은 지금 정한 조준에서 시작한다.</summary>
    public void Begin()
    {
        _active = true;
    }

    /// <summary>보정을 끈다. FadeSeconds 동안 클립 자세로 돌아간다.</summary>
    public void End()
    {
        _active = false;
    }

    /// <summary>side 팔의 조준(몸 기준 각도). snap이면 따라가지 않고 바로 그 자세가 된다.</summary>
    public void SetAim(int side, float yaw, float pitch, float straighten, bool snap = false)
    {
        ref Arm arm = ref _arms[side];
        arm.TargetYaw = yaw;
        arm.TargetPitch = pitch;
        arm.TargetStraighten = Mathf.Clamp01(straighten);
        if (snap)
        {
            arm.Yaw = yaw;
            arm.Pitch = pitch;
            arm.Straighten = arm.TargetStraighten;
        }
    }

    /// <summary>side 팔로 방금 쐈다. 팔이 위로 튄다.</summary>
    public void Recoil(int side)
    {
        _arms[side].RecoilTime = Time.unscaledTime;
    }

    /// <summary>side 팔이 겨누는(또는 겨누려는) 월드 방향.</summary>
    public Vector3 AimDirection(int side)
    {
        return transform.rotation * LocalDirection(_arms[side].TargetYaw, _arms[side].TargetPitch);
    }

    /// <summary>side 팔의 위팔 본이 연결되어 있는지. 없으면 Muzzle을 쓸 수 없다.</summary>
    public bool HasArm(int side)
    {
        return _arms[side].Upper != null;
    }

    /// <summary>가슴 중심의 월드 위치 (양쪽 위팔 본의 가운데). 양팔이 다 연결되어 있을 때만 부른다.</summary>
    public Vector3 Chest()
    {
        return (_arms[Right].Upper.position + _arms[Left].Upper.position) * 0.5f;
    }

    /// <summary>side 팔의 석궁 끝 근처 월드 위치. 화살이 여기서 나간다. HasArm이 false면 부르지 않는다.</summary>
    public Vector3 Muzzle(int side)
    {
        Transform upper = _arms[side].Upper;
        return upper.position + AimDirection(side) * _muzzleReach;
    }

    private void LateUpdate()
    {
        if (Time.timeScale <= 0f)
        {
            Apply();
            return;
        }

        float dt = Time.unscaledDeltaTime;
        _weight = Mathf.MoveTowards(_weight, _active ? 1f : 0f, _fadeSeconds > 0f ? dt / _fadeSeconds : 1f);
        float follow = _blendSeconds > 0f ? 1f - Mathf.Exp(-dt / _blendSeconds) : 1f;
        for (int side = Right; side <= Left; side++)
        {
            ref Arm arm = ref _arms[side];
            arm.Yaw = Mathf.LerpAngle(arm.Yaw, arm.TargetYaw, follow);
            arm.Pitch = Mathf.Lerp(arm.Pitch, arm.TargetPitch, follow);
            arm.Straighten = Mathf.Lerp(arm.Straighten, arm.TargetStraighten, follow);
        }

        Apply();
    }

    private void Apply()
    {
        if (_weight <= 0f)
        {
            return;
        }

        for (int side = Right; side <= Left; side++)
        {
            ref Arm arm = ref _arms[side];
            if (arm.Upper == null || arm.Lower == null || arm.Hand == null)
            {
                continue;
            }

            float pitch = arm.Pitch + _recoilDegrees * RecoilAmount(arm.RecoilTime);
            Vector3 desired = transform.rotation * LocalDirection(arm.Yaw, pitch);
            Straighten(arm, arm.Straighten * _weight);
            AimForearm(arm, desired, _weight);
            TurnElbow(arm, desired, side == Right ? transform.right : -transform.right, _elbowDown * _weight);
        }
    }

    // 몸 기준 yaw(오른쪽 +), pitch(위 +)를 몸 공간 방향으로 바꾼다
    private static Vector3 LocalDirection(float yaw, float pitch)
    {
        return Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitch, Vector3.right) * Vector3.forward;
    }

    // 팔꿈치 각도를 amount만큼 StraightBend 쪽으로 편다
    private void Straighten(in Arm arm, float amount)
    {
        if (amount <= 0f)
        {
            return;
        }

        Vector3 upper = arm.Lower.position - arm.Upper.position;
        Vector3 forearm = arm.Hand.position - arm.Lower.position;
        float bend = Vector3.Angle(upper, forearm);
        float target = Mathf.Lerp(bend, Mathf.Max(_straightBend, MinBendDegrees), amount);
        var axis = Vector3.Cross(upper, forearm);
        if (bend <= MinBendDegrees || axis.sqrMagnitude < 1e-8f)
        {
            return;
        }

        // 축 cross(upper, forearm)를 중심으로 양의 각도는 upper에서 forearm 쪽으로 돈다. 아래팔을 위팔 쪽으로 되돌려 편다
        arm.Lower.rotation = Quaternion.AngleAxis(-(bend - target), axis.normalized) * arm.Lower.rotation;
    }

    // 위팔을 돌려 아래팔이 desired를 향하게 한다 (팔꿈치 각도는 그대로)
    private static void AimForearm(in Arm arm, Vector3 desired, float weight)
    {
        Vector3 forearm = arm.Hand.position - arm.Lower.position;
        if (forearm.sqrMagnitude < 1e-8f)
        {
            return;
        }

        var turn = Quaternion.FromToRotation(forearm, desired);
        arm.Upper.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * arm.Upper.rotation;
    }

    // 아래팔 축(=조준 방향)을 중심으로 위팔을 비틀어 팔꿈치가 아래·바깥을 보게 한다. 이 축으로 돌리면 조준 방향은 바뀌지 않는다
    private static void TurnElbow(in Arm arm, Vector3 desired, Vector3 outward, float strength)
    {
        if (strength <= 0f)
        {
            return;
        }

        Vector3 axis = desired.normalized;
        var elbow = Vector3.ProjectOnPlane(arm.Lower.position - arm.Upper.position, axis);
        var pole = Vector3.ProjectOnPlane(Vector3.down + outward * 0.6f, axis);
        if (elbow.sqrMagnitude < 1e-8f || pole.sqrMagnitude < 1e-8f)
        {
            return;
        }

        float angle = Vector3.SignedAngle(elbow, pole, axis) * strength;
        arm.Upper.rotation = Quaternion.AngleAxis(angle, axis) * arm.Upper.rotation;
    }

    // 반동 세기 0~1: 쏜 직후 바로 최대였다가 코사인으로 가라앉는다
    private float RecoilAmount(float start)
    {
        float t = (Time.unscaledTime - start) / Mathf.Max(_recoilSeconds, 0.01f);
        return t < 0f || t >= 1f ? 0f : 0.5f * (1f + Mathf.Cos(t * Mathf.PI));
    }
}
