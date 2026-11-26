using BoneBreaker;
using UnityEngine;

/// <summary>
/// 경사·계단에서 몸이 지형에 맞게 보이도록 하체와 상체를 코드로 보정한다. Generic 리그라 Animator IK를 못 써서 직접 푼다.
/// 하체: 애니메이션이 만든 발 위치에 "발 밑 지형 높이 − 몸 밑 지형 높이"를 더해 목표로 삼고, 허벅지·종아리 두 본 IK로 맞춘다.
///   걷는 중 발이 들리는 동작은 그대로 두고 지형 기울기만 따라간다. 골반은 더 낮은(높은) 쪽 발만큼 내려서(올려서) 다리가 펴지지 않게 하고, 발바닥은 지면 법선에 맞춘다.
/// 상체: 커서 쪽 지면이 높거나 낮으면(PlayerAim.AimPitch) 척추를 그 각도의 일부만큼 들거나 숙여서 석궁이 볼트가 날아가는 쪽을 향하게 한다.
/// 하체 비틀기 (11/26): 공격·스킬 중에는 몸이 조준 쪽을 보는데 다리는 이동 방향으로 걷는 모션이라 어긋나 보였다.
///   이동 방향이 몸 방향과 다르면 골반을 이동 쪽으로 최대 MaxTwist도 돌리고 척추를 그만큼 되돌려, 다리는 가는 쪽·상체는 조준 쪽을 본다.
///   뒤로 걷는 경우(차이가 BackwardAngle도 넘음)는 비틀어도 어색해서 돌리지 않는다.
/// 애니메이션이 끝난 뒤(LateUpdate) 본을 돌리므로 구운 클립과 충돌하지 않는다. 회피·도약처럼 전신 모션 중에는 보정을 풀어 클립 본래 모습을 지킨다.
/// </summary>
[RequireComponent(typeof(PlayerAnimator), typeof(PlayerMovement))]
public class BodyIK : MonoBehaviour
{
    // 보정을 걸고 푸는 데 걸리는 시간(초)
    private const float BlendSeconds = 0.1f;

    // 상체가 들거나 숙이는 최대 각도(도): 이보다 더 기울면 허리가 꺾여 보인다
    // 하체 비틀기 (연출 값): 골반을 이동 쪽으로 돌리는 최대 각도, 이보다 뒤쪽 이동은 돌리지 않는 각도, 따라가는 부드러움(초)
    private const float MaxTwist = 70f;
    private const float BackwardAngle = 110f;
    private const float TwistSmoothSeconds = 0.08f;
    private const float MaxSpinePitch = 25f;

    // 땅 탐색: 발 위 이만큼에서 아래로 쏜다
    private const float RayUp = 0.5f;
    private const float RayLength = 1.5f;

    // shortcut: 발 아래 짧은 레이(RayLength)라 8개를 넘길 일이 없다고 본다. 넘치면 가장 가까운 면이 빠질 수 있다.
    private const int MaxHits = 8;
    private static readonly RaycastHit[] Hits = new RaycastHit[MaxHits];

    [System.Serializable]
    private class Leg
    {
        public Transform UpperLeg;
        public Transform LowerLeg;
        public Transform Foot;

        [System.NonSerialized] public Vector3 AnimFoot;
        [System.NonSerialized] public Quaternion AnimFootRotation;
        [System.NonSerialized] public float Delta;
        [System.NonSerialized] public float Velocity;
        [System.NonSerialized] public Vector3 Normal = Vector3.up;
    }

    [SerializeField] private Transform _hips;
    [SerializeField] private Leg _right = new();
    [SerializeField] private Leg _left = new();

    [Tooltip("몸 밑 지형보다 이만큼(m) 넘게 높거나 낮은 곳은 발이 따라가지 않는다 (상자·테이블 모서리에 발이 올라타는 것을 막는다)")]
    [SerializeField] private float _maxStep = 0.35f;
    [Tooltip("지형 높이 변화를 따라가는 부드러움(초). 작을수록 빠르다")]
    [SerializeField] private float _smoothSeconds = 0.06f;
    [Tooltip("발바닥이 지면에 맞춰 기우는 최대 각도")]
    [SerializeField] private float _maxTilt = 35f;

    [Header("상체 조준 기울기")]
    [SerializeField] private Transform _spine;
    [Tooltip("조준 각도(커서 쪽 경사)의 몇 배만큼 상체를 들거나 숙일지. 0이면 상체는 건드리지 않는다 (근접 직업은 0).")]
    [SerializeField, Range(0f, 1f)] private float _aimPitchFactor = 0.6f;
    [Tooltip("상체가 조준 각도를 따라가는 부드러움(초)")]
    [SerializeField] private float _aimSmoothSeconds = 0.08f;

    private PlayerAnimator _animator;
    private PlayerMovement _movement;
    private PlayerAim _aim;
    private Leg[] _legs;
    private float _weight = 1f;
    private float _spinePitch;
    private float _spinePitchVelocity;
    private float _twist;
    private float _twistVelocity;

    private void Awake()
    {
        _animator = GetComponent<PlayerAnimator>();
        _movement = GetComponent<PlayerMovement>();
        _aim = GetComponent<PlayerAim>();   // 없으면 상체 기울기만 빠진다
        _legs = new[] { _right, _left };
    }

    private void LateUpdate()
    {
        Apply(Time.deltaTime);
    }

    /// <summary>지금 애니메이션 포즈 위에 다리 보정을 얹는다. deltaTime이 크면 부드러움 없이 목표에 바로 닿는다(시험용).</summary>
    public void Apply(float deltaTime)
    {
        // 회피·도약처럼 몸 전체 모션을 쓰는 동안(피격·쓰러짐·일어남 포함) 발·골반·척추 보정을 푼다
        bool fullBody = _animator.IsDodging || _movement.IsLeaping || _animator.IsReacting;
        _weight = Mathf.MoveTowards(_weight, fullBody ? 0f : 1f, deltaTime / BlendSeconds);
        if (_weight <= 0f || !TryGround(transform.position, out float rootGround, out _))
            return;

        // 0) 하체 비틀기: 다리는 이동 방향, 상체는 몸(조준) 방향. 발 위치를 읽기 전에 돌려 다리 보정이 돌린 다리에 맞춰진다
        Twist(deltaTime);

        // 1) 애니메이션이 만든 발 위치를 먼저 읽고, 발마다 지형 높이 차이를 구한다
        float smooth = Mathf.Max(_smoothSeconds, 0.0001f);
        float follow = 1f - Mathf.Exp(-deltaTime / smooth);
        foreach (Leg leg in _legs)
        {
            leg.AnimFoot = leg.Foot.position;
            leg.AnimFootRotation = leg.Foot.rotation;

            float target = 0f;
            Vector3 normal = Vector3.up;
            if (TryGround(leg.AnimFoot, out float groundY, out Vector3 groundNormal) && Mathf.Abs(groundY - rootGround) <= _maxStep)
            {
                target = groundY - rootGround;
                normal = groundNormal;
            }

            leg.Delta = Mathf.SmoothDamp(leg.Delta, target, ref leg.Velocity, smooth, Mathf.Infinity, Mathf.Max(deltaTime, 0.0001f));
            leg.Normal = Vector3.Slerp(leg.Normal, normal, follow);
        }

        // 2) 골반을 더 낮은 쪽 발만큼 옮긴다 (두 발이 모두 높으면 올라가고, 한쪽이 낮으면 그쪽에 맞춰 내려간다)
        _hips.position += Vector3.up * (Mathf.Min(_right.Delta, _left.Delta) * _weight);

        // 3) 다리를 목표 발 위치에 맞춘다
        Solve(_right);
        Solve(_left);

        // 4) 상체를 조준 각도 쪽으로 든다. 위아래만 기울고 좌우는 건드리지 않아 마우스 쪽을 보는 몸 방향은 그대로다.
        if (_spine != null && _aim != null && _aimPitchFactor > 0f)
        {
            float targetPitch = _aim.HasAimInput ? Mathf.Clamp(_aim.AimPitch * _aimPitchFactor, -MaxSpinePitch, MaxSpinePitch) : 0f;
            _spinePitch = Mathf.SmoothDamp(_spinePitch, targetPitch, ref _spinePitchVelocity, Mathf.Max(_aimSmoothSeconds, 0.0001f), Mathf.Infinity, Mathf.Max(deltaTime, 0.0001f));
            _spine.rotation = Quaternion.AngleAxis(-_spinePitch * _weight, transform.right) * _spine.rotation;
        }
    }

    private void Twist(float deltaTime)
    {
        float target = 0f;
        if (_spine != null && _movement.HasMoveInput)
        {
            Vector3 move = _movement.MoveDirection;
            move.y = 0f;
            Vector3 facing = transform.forward;
            facing.y = 0f;
            if (move.sqrMagnitude > 0.0001f && facing.sqrMagnitude > 0.0001f)
            {
                float angle = Vector3.SignedAngle(facing, move, Vector3.up);
                if (Mathf.Abs(angle) <= BackwardAngle)
                {
                    target = Mathf.Clamp(angle, -MaxTwist, MaxTwist);
                }
            }
        }

        _twist = Mathf.SmoothDamp(_twist, target, ref _twistVelocity, TwistSmoothSeconds, Mathf.Infinity, Mathf.Max(deltaTime, 0.0001f));
        float twist = _twist * _weight;
        if (Mathf.Abs(twist) < 0.01f)
        {
            return;
        }

        _hips.rotation = Quaternion.AngleAxis(twist, Vector3.up) * _hips.rotation;
        _spine.rotation = Quaternion.AngleAxis(-twist, Vector3.up) * _spine.rotation;
    }

    private void Solve(Leg leg)
    {
        Vector3 target = leg.AnimFoot + Vector3.up * (leg.Delta * _weight);
        Vector3 hip = leg.UpperLeg.position;
        Vector3 knee = leg.LowerLeg.position;
        Vector3 foot = leg.Foot.position;
        float upperLength = (knee - hip).magnitude;
        float lowerLength = (foot - knee).magnitude;

        // 닿을 수 있는 거리 안으로 제한한 뒤 코사인 법칙으로 무릎 위치를 구한다. 무릎이 굽는 방향은 애니메이션의 무릎 방향을 따른다.
        Vector3 toTarget = target - hip;
        float distance = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(upperLength - lowerLength) + 0.001f, upperLength + lowerLength - 0.001f);
        Vector3 direction = toTarget.normalized;
        float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2f * distance);
        float height = Mathf.Sqrt(Mathf.Max(upperLength * upperLength - along * along, 0f));
        var pole = Vector3.ProjectOnPlane(knee - hip, direction);
        if (pole.sqrMagnitude < 1e-6f)
            pole = Vector3.ProjectOnPlane(transform.forward, direction);   // 다리가 거의 펴졌을 때는 정면으로 굽힌다

        Vector3 newKnee = hip + direction * along + pole.normalized * height;
        leg.UpperLeg.rotation = Quaternion.FromToRotation(knee - hip, newKnee - hip) * leg.UpperLeg.rotation;

        Vector3 kneeNow = leg.LowerLeg.position;
        Vector3 reachedFoot = hip + direction * distance;
        leg.LowerLeg.rotation = Quaternion.FromToRotation(leg.Foot.position - kneeNow, reachedFoot - kneeNow) * leg.LowerLeg.rotation;

        // 발은 애니메이션이 만든 방향을 지키고, 그 위에 지면 기울기만 더한다
        var tilt = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, leg.Normal), _maxTilt);
        leg.Foot.rotation = Quaternion.Slerp(Quaternion.identity, tilt, _weight) * leg.AnimFootRotation;
    }

    // 발·몸 밑의 땅을 찾는다. 캐릭터·적처럼 피해를 받는 대상이나 움직이는 물체는 땅으로 보지 않는다.
    private bool TryGround(Vector3 position, out float y, out Vector3 normal)
    {
        y = 0f;
        normal = Vector3.up;
        int count = Physics.RaycastNonAlloc(position + Vector3.up * RayUp, Vector3.down, Hits, RayLength, GameLayers.TerrainMask, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            Collider collider = Hits[i].collider;
            if (Hits[i].distance >= nearest || collider.transform.IsChildOf(transform) || collider.attachedRigidbody != null
                || collider.GetComponentInParent<IDamageable>() != null)
            {
                continue;
            }

            nearest = Hits[i].distance;
            y = Hits[i].point.y;
            normal = Hits[i].normal;
            found = true;
        }

        return found;
    }
}
