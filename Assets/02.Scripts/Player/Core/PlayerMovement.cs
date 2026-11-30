using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// 플레이어 몸의 이동 전부: 입력 이동, 속도 배율, 도약이동(Leap), 포물선 도약(ArcLeap), 순간이동(Teleport).
/// 입력은 Update에서 읽고 속도는 FixedUpdate에서 Rigidbody에 적용한다. 거리·시간 같은 수치는 부르는 쪽(스킬 데이터)이 정한다.
[DefaultExecutionOrder(ControlOrder.Movement)]
[RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider), typeof(CharacterControl))]
public class PlayerMovement : MonoBehaviour, IInterruptible, IDisplaceable
{
    private static readonly List<PlayerMovement> Enabled = new();

    /// <summary>켜져 있는 모든 몸. 조종 캐릭터를 찾을 때 씬을 뒤지지 않고 이 목록을 돈다.</summary>
    public static IReadOnlyList<PlayerMovement> All => Enabled;

    /// <summary>
    /// 지금 조작 중인 몸. 파티의 조종 캐릭터를 먼저 쓰고, 파티가 없는 테스트 씬에서는 켜져 있는 몸(PlayerSwitcher가 조작하지 않는 몸은 끈다) 중 첫 번째를 쓴다.
    /// </summary>
    public static PlayerMovement FindControlled()
    {
        GameObject controlled = PartyControl.Controlled;
        if (controlled != null && controlled.TryGetComponent(out PlayerMovement movement))
            return movement;

        return Enabled.Count > 0 ? Enabled[0] : null;
    }

    // 도약 중에는 한 스텝이 최대 0.5m(25m/s)라 45도 경사에서 그만큼 오를 수 있어 더 높은 곳에서 땅을 찾는다
    private const float LeapProbeUp = 0.6f;

    // 서 있는 몸이 땅 위에 자연스럽게 남는 간격. 둥근 발이 45도 경사에 서면 원점이 면 위 약 0.2m에 떠 있다 (접촉 여유 포함). 이보다 많이 떠 있는 것은 공중으로 본다
    private const float MaxRestOffset = 0.25f;

    // 서 있는 몸이 정상 간격(RestGap + 경사에 따른 둥근 발 간격)보다 SettleGap(m) 넘게 떠 있으면 정상 간격까지 내려앉힌다 (MaxSettleSpeed m/s 이하로)
    private const float SettleGap = 0.03f;
    private const float RestGap = 0.03f;
    private const float MaxSettleSpeed = 8f;

    // 묻혔을 때 올라갈 지면을 찾는 위쪽 탐색 거리(m)
    private const float BuriedRecoverProbeUp = 7f;

    // 포물선 도약 착지 지점 찾기 (판정 여유값): 못 찾으면 이 간격(m)으로 시작 쪽으로 당겨 오며 다시 찾고,
    // 시작 높이 아래로는 던전 두 단(4m)보다 깊게, 위로는 정점 높이까지(정점이 낮아도 LandingProbeUpMin까지) 찾는다
    private const float LandingSearchStep = 0.5f;
    private const float LandingProbeDown = 6f;
    private const float LandingProbeUpMin = 1f;

    // 발소리 한 번이 나는 이동 거리(m). 연출 파라미터라 코드에 둔다
    private const float FootstepStride = 1.4f;
    private float _strideTravelled;

    // 이 값 미만이면 평지가 아니라 경사로 본다 (이음새 같은 평지 법선 오차에는 경사 처리를 하지 않는다)
    private const float FlatGroundNormalY = 0.999f;

    // 기본 이동 속도·가속도·감속도는 직업 데이터에서 읽는다
    [SerializeField] private ClassStatsData _classStats;
    [Tooltip("밀려날 때의 연쇄 규칙. 비우면 아군에게 막혀도 그 아군을 밀지 않는다")]
    [SerializeField] private DisplaceRulesData _displaceRules;

    private readonly List<(Object owner, float scale)> _speedScales = new();

    public ClassStatsData ClassStats => _classStats;

    /// <summary>SetSpeedScale로 건 배율의 곱(공격 중 감속, 특성 등). 확인 화면에서 읽는다.</summary>
    public float SpeedScale => CurrentSpeedScale();

    /// <summary>밀릴 때 아군이 같이 밀리는 규칙. 다른 몸이 연쇄로 이 몸을 밀 때 쓴다.</summary>
    internal AllyDisplacement AllyDisplacement { get; private set; }

    private Rigidbody _body;
    private CapsuleCollider _capsule;
    private PlayerBodySweep _sweep;
    private CharacterControl _control;
    private IStatusReceiver _status;
    // 붙잡힌 동안 위치 고정을 켰는지와, 그때 새로 켠 고정 축 (11/30). 풀리면 내가 켠 축만 끈다
    private bool _pinnedByGrab;
    private RigidbodyConstraints _grabAddedConstraints;
    private Vector3 _leapVelocity;
    private float _leapRemaining;
    private Vector3 _arcStart;
    private Vector3 _arcEnd;
    private float _arcHeight;
    private float _arcApex;
    private float _arcDuration;
    private float _arcElapsed;

    // ---------------------------------------------------------------- 상태와 이벤트

    /// <summary>지금 입력이 가리키는 수평 방향 (입력이 없으면 0). 바라보는 방향(PlayerAim)과 회피 방향 계산에 쓴다.</summary>
    public Vector3 MoveDirection { get; private set; }

    /// <summary>이동 입력이 있는가: 이 프레임의 입력 벡터가 0이 아니다 (요구사항의 "이동 방향" 정의).</summary>
    public bool HasMoveInput => MoveDirection.sqrMagnitude > 0.0001f;

    public bool IsLeaping { get; private set; }

    /// <summary>도약이 끝났을 때(중단 포함) 한 번 호출된다.</summary>
    public event System.Action LeapFinished;
    internal event System.Action<bool> LeapEnded;

    // ---------------------------------------------------------------- Unity 생명주기

    private void Awake()
    {
        _body = GetComponent<Rigidbody>();
        _capsule = GetComponent<CapsuleCollider>();
        _sweep = new PlayerBodySweep(_body, _capsule, transform);
        _control = GetComponent<CharacterControl>();
        _status = GetComponent<IStatusReceiver>();
        AllyDisplacement = new AllyDisplacement(this, _sweep, _status, _displaceRules);
        // 조종 전환이 없는 몸(테스트 더미)은 플레이어 레이어에 둔다. 있으면 CharacterControl이 모드에 맞춰 바꾼다
        if (_control == null)
            gameObject.layer = GameLayers.Player;
    }

    private void Update()
    {
        MoveDirection = ReadMoveDirection();
    }

    private void FixedUpdate()
    {
        // 로그에게 붙잡힌 동안은 부딪힘·밀기로 움직이지 않는다 (11/30). 로그가 몸 위에 올라타 있어서 밀리면 자세가 깨진다
        if (UpdateGrabPin())
            return;

        if (IsArcLeaping)
        {
            StepArcLeap();
            return;
        }

        if (IsLeaping)
        {
            _body.useGravity = true;
            StepLeap();
            return;
        }

        // 스킬이 몸을 직접 옮겨 경사 위에 내려놓은 경우처럼 지면 속에 묻혔으면, 서도 되는 가장 가까운 지면 위로 올린다
        if (RecoverFromBuried())
            return;

        // 입력이 없고 바닥에 서 있으면 중력을 끄고 멈춘다: 마찰 0인 캡슐은 경사에서 중력에 조금씩 밀려 내려온다
        bool grounded = _sweep.TryGetGroundNormal(out Vector3 ground);
        bool standing = !HasMoveInput && grounded;
        _body.useGravity = !standing;

        // 수평 속도는 목표 속도를 향해 가속·감속하며 따라간다 (입력이 바뀌어도 속도가 뚝 바뀌지 않는다)
        Vector3 target = MoveDirection * (_classStats.MoveSpeed * CurrentSpeedScale());
        Vector3 current = _body.linearVelocity;
        current.y = 0f;
        float rate = HasMoveInput ? _classStats.Acceleration : _classStats.Deceleration;
        var velocity = Vector3.MoveTowards(current, target, rate * Time.fixedDeltaTime);
        float feetY = _body.position.y;
        // 경사에서는 둥근 발 때문에 원점이 원래 면 위 radius*(1/cos-1)만큼 떠 있다. 그만큼은 정상이므로 공중으로 보지 않는다
        float restOffset = _capsule.radius * (1f / ground.y - 1f) + RestGap;
        if (standing && PlayerBodySweep.TrySweepGroundHeight(_body.position, feetY, PlayerBodySweep.SweepProbeUp, out float standY) && feetY - standY > restOffset + SettleGap)
        {
            // 서 있는데 땅에서 떠 있으면(0.2m 안이라 중력을 껐다) 그대로 얼어붙지 않고 땅으로 내려앉는다
            velocity.y = -Mathf.Min((feetY - standY - restOffset) / Time.fixedDeltaTime, MaxSettleSpeed);
        }
        else if (grounded && ground.y < FlatGroundNormalY)
        {
            // 경사 위에서는 면을 따라 오르내린다 (내리막에서 떠서 튀지 않고, 오르막이 벽처럼 막히지도 않는다)
            velocity.y = -(ground.x * velocity.x + ground.z * velocity.z) / ground.y;
        }
        else
        {
            // 경사 끝에서 남은 위쪽 속도로 위로 튀어 오르지 않도록 막는다. 점프는 없으므로 위로 가는 속도는 필요 없고, 낙하는 중력에 맡긴다
            velocity.y = standing ? 0f : Mathf.Min(_body.linearVelocity.y, 0f);
        }

        _body.linearVelocity = velocity;
        UpdateFootsteps(grounded, velocity);
    }

    // 지면 속에 묻힌 몸을 올린다. 묻힌 깊이는 사거리 안에서 오를 수 있는 경사 높이(약 45도, 몇 m)까지 본다. 서 있을 면이 없으면 물리에 맡긴다
    private bool RecoverFromBuried()
    {
        if (!_sweep.IsBuried() || !_sweep.TryFindGroundHeight(_body.position, out float groundY, BuriedRecoverProbeUp))
            return false;

        var target = new Vector3(_body.position.x, groundY, _body.position.z);
        _body.position = target;
        transform.position = target;   // 보간 중이던 이전 위치가 남지 않도록 같이 옮긴다
        if (_sweep.TryGetGroundNormal(out Vector3 normal))
        {
            // 경사에서는 둥근 발이 면에 닿는 만큼 더 띄운다(걸어서 서 있을 때와 같은 높이). 안 띄우면 계속 묻힘으로 판정돼 뒤로 밀린다
            target.y += _capsule.radius * (1f / normal.y - 1f) + RestGap;
            _body.position = target;
            transform.position = target;
        }

        _body.linearVelocity = Vector3.zero;   // 묻힌 몸을 물리가 밀어낸 속도가 남아 경사를 미끄러지지 않게 전부 지운다. 이동 입력이 있으면 다음 프레임에 다시 붙는다
        return true;
    }

    // shortcut: 걷기 클립의 발 닿는 프레임 대신 이동 거리로 걸음을 센다(클립에 이벤트를 넣지 않아도 된다). 발 닿는 순간에 정확히 맞추려면 클립에 애니메이션 이벤트를 넣는다.
    private void UpdateFootsteps(bool grounded, Vector3 velocity)
    {
        if (!grounded || !HasMoveInput)
        {
            _strideTravelled = 0f;
            return;
        }

        _strideTravelled += new Vector2(velocity.x, velocity.z).magnitude * Time.fixedDeltaTime;
        if (_strideTravelled < FootstepStride)
            return;

        _strideTravelled -= FootstepStride;
        SoundManager.Play(SoundId.Player_Footstep, transform.position, gameObject);   // 동료가 조종 중이 아니면 큐의 PlayerOnly로 매니저가 거른다
    }

    private void OnEnable()
    {
        Enabled.Add(this);
    }

    private void OnDisable()
    {
        Enabled.Remove(this);
        CancelLeap();
        SetGrabPin(false);
    }

    private bool IsGrabbed => _status != null && _status.Has(StatusType.Grabbed);

    // 붙잡혀 있으면 몸을 고정하고 true. 풀렸으면 고정을 되돌린다
    private bool UpdateGrabPin()
    {
        bool grabbed = IsGrabbed;
        SetGrabPin(grabbed);
        return grabbed;
    }

    // 위치를 고정한 몸은 다른 몸(적·동료·플레이어)과 부딪혀도 밀리지 않는다. 고정할 때 남은 속도를 지워 풀린 뒤 미끄러지지 않게 한다.
    // isKinematic은 감옥·부활(Companion, CompanionRevival)이 저장했다 되돌리므로 건드리지 않고 constraints만 쓴다
    private void SetGrabPin(bool pinned)
    {
        if (pinned == _pinnedByGrab || _body == null)
            return;

        if (pinned)
        {
            CancelLeap();
            _grabAddedConstraints = RigidbodyConstraints.FreezePosition & ~_body.constraints;
            _body.constraints |= _grabAddedConstraints;
            if (!_body.isKinematic)
                _body.linearVelocity = Vector3.zero;
        }
        else
        {
            _body.constraints &= ~_grabAddedConstraints;
            _grabAddedConstraints = RigidbodyConstraints.None;
        }

        _pinnedByGrab = pinned;
    }

    // ---------------------------------------------------------------- 공개 API: 속도 배율

    /// <summary>이동 속도에 배율을 건다 (감속은 1 미만, 패시브 보너스는 1 초과). 같은 owner가 다시 부르면 값만 바뀐다.</summary>
    public void SetSpeedScale(Object owner, float scale)
    {
        for (int i = 0; i < _speedScales.Count; i++)
        {
            if (_speedScales[i].owner == owner)
            {
                _speedScales[i] = (owner, scale);
                return;
            }
        }

        _speedScales.Add((owner, scale));
    }

    /// <summary>SetSpeedScale로 건 배율을 같은 owner로 푼다.</summary>
    public void ClearSpeedScale(Object owner)
    {
        for (int i = _speedScales.Count - 1; i >= 0; i--)
        {
            if (_speedScales[i].owner == owner)
                _speedScales.RemoveAt(i);
        }
    }

    // ---------------------------------------------------------------- 공개 API: 도약이동

    /// <summary>
    /// 도약이동: direction(수평)으로 distance를 duration초에 이동한다. 도약 중에는 입력 이동이 멈추고, 벽에 막히면 그 앞에서 멈춘다.
    /// 실제로 이동할 거리를 돌려주고, 0이면 시작하지 않은 것이다(이미 도약 중이거나 바로 앞이 벽).
    /// </summary>
    public float Leap(Vector3 direction, float distance, float duration)
    {
        // shortcut: 포물선 높이(도약 강타 연출)는 지원하지 않는다. 필요해지면 높이 곡선을 더한다.
        if (IsLeaping || duration <= 0f || distance <= 0f)
            return 0f;

        direction.y = 0f;
        float clear = _sweep.ClearDistance(direction, distance);
        if (clear <= 0.01f)
            return 0f;

        // 막혀서 거리가 줄면 속도는 그대로 두고 시간만 줄인다
        float speed = distance / duration;
        _leapVelocity = direction.normalized * speed;
        _leapRemaining = clear / speed;
        IsLeaping = true;
        return clear;
    }

    /// <summary>붙잡힘·사망·밀림처럼 밖에서 도약을 끊어야 할 때 부른다. 포물선 도약도 같이 끊는다.</summary>
    public void CancelLeap()
    {
        if (IsLeaping)
            EndLeap(completed: false);

        CancelArcLeap();
    }

    /// <summary>
    /// 밖에서 밀려난다(Brute 돌진 등). 도약이동으로 옮기므로 입력이 막혀 있어도 움직이고, 벽에 막히면 그 앞에서 멈춘다.
    /// 진행 중인 도약(회피)은 끊고 시작한다. Leap은 이미 도약 중이면 0을 돌려주기 때문이다.
    /// </summary>
    public void Displace(Vector3 direction, float distance, float duration)
    {
        // 붙잡힌 동안은 밀리지 않는다 (11/30). 돌진·끌어당기기·아군 연쇄 밀림 모두 여기로 들어온다
        if (IsGrabbed)
            return;

        AllyDisplacement.Displace(direction, distance, duration);
    }

    // ---------------------------------------------------------------- 공개 API: 포물선 도약

    /// <summary>
    /// 포물선 도약 중인가. 회피용 도약이동(IsLeaping)과 따로 둔다: 회피 잔상·회피 종료 처리가 붙지 않게.
    /// </summary>
    public bool IsArcLeaping { get; private set; }

    /// <summary>
    /// 포물선 도약(도약 강타): target 쪽으로 수평 maxDistance 안에서 duration초 동안 최고 height(m)까지 뛰어 착지한다.
    /// apexRatio(0~1) 시점에 정점에 닿는다 (0.5보다 크면 천천히 올라 빠르게 내리꽂는다).
    /// 착지 지점은 Ground 레이어의 걸을 수 있는 땅이고, 가는 길에 넘을 수 없는 벽이 없어야 한다 (PlayerBodySweep.HasWallBetween).
    /// 그런 곳이 없으면 target에서 시작 쪽으로 당겨 오며 찾고, 끝내 없으면 제자리에서 뛰었다 내린다.
    /// 착지 지점을 돌려준다. 이미 도약 중이면 시작하지 않고 지금 위치를 돌려준다.
    /// </summary>
    public Vector3 ArcLeap(Vector3 target, float maxDistance, float duration, float height, float apexRatio)
    {
        if (IsLeaping || IsArcLeaping || duration <= 0f)
            return _body.position;

        _arcStart = _body.position;
        _arcEnd = FindArcLanding(target, maxDistance, height);
        _arcHeight = height;
        _arcApex = Mathf.Clamp(apexRatio, 0.05f, 0.95f);
        _arcDuration = duration;
        _arcElapsed = 0f;
        IsArcLeaping = true;
        return _arcEnd;
    }

    /// <summary>사망·붙잡힘처럼 밖에서 포물선 도약을 끊을 때 부른다. 끊긴 자리에서 중력으로 떨어진다.</summary>
    public void CancelArcLeap()
    {
        if (IsArcLeaping)
            EndArcLeap();
    }

    // 조준 지점을 사거리로 자르고, 그 자리부터 시작 쪽으로 당겨 오며 "Ground 땅이 있고 가는 길에 벽이 없는" 첫 자리를 고른다
    private Vector3 FindArcLanding(Vector3 target, float maxDistance, float height)
    {
        Vector3 start = _body.position;
        Vector3 offset = target - start;
        offset.y = 0f;
        offset = Vector3.ClampMagnitude(offset, maxDistance);
        float probeUp = Mathf.Max(height, LandingProbeUpMin);

        // 발밑에도 Ground가 없으면(바닥 레이어를 배정하지 않은 테스트 씬) 땅·벽 검사 없이 시작 높이로 수평 이동한다
        if (!_sweep.TryFindLandingHeight(start, probeUp, LandingProbeDown, out float startGround))
            return start + offset;

        float distance = offset.magnitude;
        Vector3 direction = distance > 0f ? offset / distance : Vector3.zero;
        for (float d = distance; d > 0f; d -= LandingSearchStep)
        {
            Vector3 candidate = start + direction * d;
            if (_sweep.TryFindLandingHeight(candidate, probeUp, LandingProbeDown, out float groundY))
            {
                candidate.y = groundY;
                if (!PlayerBodySweep.HasWallBetween(start, candidate))
                    return candidate;
            }
        }

        return new Vector3(start.x, startGround, start.z);
    }

    // 시작·착지 지점을 잇는 직선에 포물선 높이를 더한 자리로 옮긴다. 직선이 볼록한 지형(내리막 모서리) 속을 지나면 그 땅 위로 올린다:
    // 얇은 경사 판 속으로 들어가면 물리가 판 아래로 밀어내 바닥 밑으로 떨어진다
    private void StepArcLeap()
    {
        _arcElapsed += Time.fixedDeltaTime;
        float t = Mathf.Clamp01(_arcElapsed / _arcDuration);
        Vector3 next = Vector3.Lerp(_arcStart, _arcEnd, t) + Vector3.up * (_arcHeight * ArcHeight(t, _arcApex));
        if (PlayerBodySweep.TrySweepGroundHeight(next, next.y, _capsule.height, out float groundY))
            next.y = Mathf.Max(next.y, groundY);

        _sweep.IgnoreEnemiesAhead(Vector3.Distance(_body.position, next));
        _body.linearVelocity = Vector3.zero;   // 중력 속도가 쌓여 경로를 끌어내리거나 착지 후 튀지 않게
        if (t < 1f)
        {
            _body.MovePosition(next);
            return;
        }

        // 착지: 바로 옮기고, 경사에 내려 둥근 발이 묻혔으면 물리가 밀어내기 전에 지면 위로 올린다
        _body.position = next;
        transform.position = next;
        EndArcLeap();
        RecoverFromBuried();
    }

    private void EndArcLeap()
    {
        IsArcLeaping = false;
        _sweep.RestoreEnemyCollisions();
        _body.linearVelocity = Vector3.zero;
    }

    // 0~1 높이 비율. apex 시점에 정점에 닿는 두 포물선을 잇는다: 오를 때는 점점 느려지고, 떨어질 때는 정점에서부터 가속한다
    private static float ArcHeight(float t, float apex)
    {
        if (t < apex)
        {
            float rise = 1f - t / apex;
            return 1f - rise * rise;
        }

        float fall = (t - apex) / (1f - apex);
        return 1f - fall * fall;
    }

    // ---------------------------------------------------------------- 공개 API: 순간이동

    /// <summary>
    /// 순간이동: direction(수평)으로 즉시 이동한다. 벽이 있으면 갈 수 있는 가장 먼 지점으로 가고, 실제 이동 거리를 돌려준다.
    /// 적은 지나가지만 적 위에 겹쳐 서지는 않는다(도착 지점에 적이 있으면 그 앞으로 줄인다).
    /// 0이면 이동하지 않은 것이므로 부르는 쪽이 시전을 취소(쿨타임 시작 안 함)한다.
    /// </summary>
    public float Teleport(Vector3 direction, float maxDistance)
    {
        direction.y = 0f;
        float clear = _sweep.ClearDistance(direction, maxDistance);
        Vector3 target;
        bool snapped;
        while (true)
        {
            if (clear <= 0.01f)
                return 0f;

            target = _body.position + direction.normalized * clear;
            // 경사나 턱 위로 옮겨도 땅에 파묻히거나 허공에 뜨지 않도록 도착 지점의 땅 높이에 맞춘다
            snapped = _sweep.TryFindGroundHeight(target, out float groundY);
            if (snapped)
                target.y = groundY;

            if (!_sweep.IsEnemyAt(target))
                break;

            clear -= PlayerBodySweep.SweepStep;
        }

        _body.position = target;
        transform.position = target;   // 보간 중이던 이전 위치가 남지 않도록 같이 옮긴다

        // 순간이동 전 속도를 이어받지 않는다: 이동 입력이 있으면 그 방향으로 계속 달리고, 없으면 선다
        Vector3 velocity = HasMoveInput ? MoveDirection * (_classStats.MoveSpeed * CurrentSpeedScale()) : Vector3.zero;
        velocity.y = snapped ? 0f : _body.linearVelocity.y;
        _body.linearVelocity = velocity;
        return clear;
    }

    // ---------------------------------------------------------------- 내부: 입력 이동과 속도 배율

    // 진행 중인 도약을 끊는다 (조종이 바뀔 때). 속도 배율은 건 쪽이 푼다.
    public void CancelActions()
    {
        CancelLeap();
    }

    private Vector3 ReadMoveDirection()
    {
        // 입력은 조종 의도(Intent)에서만 읽는다: 플레이어(PlayerControl)든 AI(AIControl)든 같은 경로
        return Vector3.ClampMagnitude(_control.Intent.Move, 1f);
    }

    // 파괴된 owner가 남기고 간 값은 여기서 걸러낸다 (Unity 객체는 파괴되면 == null)
    private float CurrentSpeedScale()
    {
        float scale = 1f;
        for (int i = _speedScales.Count - 1; i >= 0; i--)
        {
            if (_speedScales[i].owner == null)
                _speedScales.RemoveAt(i);
            else
                scale *= _speedScales[i].scale;
        }

        return Mathf.Max(scale, 0f);
    }

    // ---------------------------------------------------------------- 내부: 도약과 순간이동이 같이 쓰는 것

    private void StepLeap()
    {
        // 마지막 물리 스텝까지 속도를 적용한 뒤 다음 스텝에서 끝낸다 (바로 끝내면 마지막 스텝이 정지로 지나가 거리가 모자란다)
        if (_leapRemaining <= 0f)
        {
            EndLeap(completed: true);
            return;
        }

        _sweep.IgnoreEnemiesAhead(_leapVelocity.magnitude * Time.fixedDeltaTime);

        // 남은 시간이 한 스텝보다 짧으면 그만큼만 움직여서 정해진 거리에 맞춘다
        float step = Mathf.Min(Time.fixedDeltaTime, _leapRemaining);
        Vector3 velocity = _leapVelocity * (step / Time.fixedDeltaTime);
        float feetY = _body.position.y;
        Vector3 next = _body.position + velocity * Time.fixedDeltaTime;
        if (PlayerBodySweep.TrySweepGroundHeight(next, feetY, LeapProbeUp, out float nextGroundY))
        {
            // 이번 스텝이 닿을 지점의 땅 높이로 정확히 올라가거나 내려간다. 경사를 오를 때 위쪽 속도가 남아 램프 끝에서 몸이 뜨거나,
            // 위쪽 속도를 막아서 오르막이 벽처럼 막히는 일이 없다. 서 있을 때 땅 위에 남는 간격(몸 오프셋)은 그대로 유지한다.
            float offset = PlayerBodySweep.TrySweepGroundHeight(_body.position, feetY, LeapProbeUp, out float nowGroundY) ? Mathf.Clamp(feetY - nowGroundY, 0f, MaxRestOffset) : 0f;
            velocity.y = (nextGroundY + offset - feetY) / Time.fixedDeltaTime;
        }
        else
        {
            // 땅이 없으면(낭떠러지) 위로 튀지 않도록 위쪽 속도는 막고 낙하는 중력에 맡긴다
            velocity.y = Mathf.Min(_body.linearVelocity.y, 0f);
        }

        _body.linearVelocity = velocity;
        _leapRemaining -= step;
    }

    private void EndLeap(bool completed)
    {
        IsLeaping = false;
        _leapRemaining = 0f;
        _sweep.RestoreEnemyCollisions();
        // 경사를 따라 오르던 위쪽 속도가 남아 도약이 끝나는 순간 몸이 튀어 오르지 않게 한다
        _body.linearVelocity = new Vector3(0f, Mathf.Min(_body.linearVelocity.y, 0f), 0f);
        LeapEnded?.Invoke(completed);
        LeapFinished?.Invoke();
    }
}
