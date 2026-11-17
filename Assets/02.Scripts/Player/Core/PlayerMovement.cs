using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// 플레이어 몸의 이동 전부: 입력 이동, 속도 배율, 도약이동(Leap), 순간이동(Teleport).
/// 입력은 Update에서 읽고 속도는 FixedUpdate에서 Rigidbody에 적용한다. 거리·시간 같은 수치는 부르는 쪽(스킬 데이터)이 정한다.
[DefaultExecutionOrder(ControlOrder.Movement)]
[RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider), typeof(CharacterControl))]
public class PlayerMovement : MonoBehaviour, IInterruptible, IDisplaceable
{
    private static readonly List<PlayerMovement> Enabled = new();

    // 이번 밀림(같은 프레임)에서 이미 밀린 캐릭터. 아군이 한 번의 돌진에 두 번 밀리지 않게 한다
    private static readonly HashSet<PlayerMovement> Displaced = new();
    private static int _displacedFrame = -1;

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

    // 이 값 미만이면 평지가 아니라 경사로 본다 (이음새 같은 평지 법선 오차에는 경사 처리를 하지 않는다)
    private const float FlatGroundNormalY = 0.999f;

    // 기본 이동 속도·가속도·감속도는 직업 데이터에서 읽는다
    [SerializeField] private ClassStatsData _classStats;
    [Tooltip("밀려날 때의 연쇄 규칙. 비우면 아군에게 막혀도 그 아군을 밀지 않는다")]
    [SerializeField] private DisplaceRulesData _displaceRules;

    private readonly List<(Object owner, float scale)> _speedScales = new();

    public ClassStatsData ClassStats => _classStats;

    private Rigidbody _body;
    private CapsuleCollider _capsule;
    private PlayerBodySweep _sweep;
    private CharacterControl _control;
    private IStatusReceiver _status;
    private Vector3 _leapVelocity;
    private float _leapRemaining;

    // ---------------------------------------------------------------- 상태와 이벤트

    /// <summary>지금 입력이 가리키는 수평 방향 (입력이 없으면 0). 바라보는 방향(PlayerAim)과 회피 방향 계산에 쓴다.</summary>
    public Vector3 MoveDirection { get; private set; }

    /// <summary>이동 입력이 있는가: 이 프레임의 입력 벡터가 0이 아니다 (요구사항의 "이동 방향" 정의).</summary>
    public bool HasMoveInput => MoveDirection.sqrMagnitude > 0.0001f;

    public bool IsLeaping { get; private set; }

    /// <summary>도약이 끝났을 때(중단 포함) 한 번 호출된다.</summary>
    public event System.Action LeapFinished;

    // ---------------------------------------------------------------- Unity 생명주기

    private void Awake()
    {
        _body = GetComponent<Rigidbody>();
        _capsule = GetComponent<CapsuleCollider>();
        _sweep = new PlayerBodySweep(_body, _capsule, transform);
        _control = GetComponent<CharacterControl>();
        _status = GetComponent<IStatusReceiver>();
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
        if (IsLeaping)
        {
            _body.useGravity = true;
            StepLeap();
            return;
        }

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
    }

    private void OnEnable()
    {
        Enabled.Add(this);
    }

    private void OnDisable()
    {
        Enabled.Remove(this);
        CancelLeap();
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

    /// <summary>붙잡힘·사망처럼 밖에서 도약을 끊어야 할 때 부른다.</summary>
    public void CancelLeap()
    {
        if (IsLeaping)
            EndLeap();
    }

    /// <summary>
    /// 밖에서 밀려난다(Brute 돌진 등). 도약이동으로 옮기므로 입력이 막혀 있어도 움직이고, 벽에 막히면 그 앞에서 멈춘다.
    /// 진행 중인 도약(회피)은 끊고 시작한다. Leap은 이미 도약 중이면 0을 돌려주기 때문이다.
    /// </summary>
    public void Displace(Vector3 direction, float distance, float duration)
    {
        if (duration <= 0f || distance <= 0f)
            return;

        // 이번 밀림에서 밀린 캐릭터 목록: 같은 프레임(Brute 돌진이 여럿을 맞힌 경우 포함)에는 한 목록을 쓴다. 맞은 쪽이 먼저 들어간다
        if (_displacedFrame != Time.frameCount)
        {
            Displaced.Clear();
            _displacedFrame = Time.frameCount;
        }

        Displaced.Add(this);
        Vector3 origin = transform.position;
        float moved = StartDisplace(direction, distance, duration);

        // 아군이 같이 밀리는 것은 Brute 돌진에만 적용한다: 돌진은 항상 넘어짐을 건 직후에 민다. 다른 밀림(회피 등)에는 영향이 없다
        if (_displaceRules == null || _status == null || !_status.Has(StatusType.Knockdown))
            return;

        PushBlockedAlly(direction, distance, duration, moved);
        PushNearAllies(origin, direction, distance, duration);
    }

    // 도약이동으로 옮긴다. 진행 중인 도약(회피)은 끊고 시작한다 (Leap은 이미 도약 중이면 0을 돌려준다)
    private float StartDisplace(Vector3 direction, float distance, float duration)
    {
        CancelLeap();
        return Leap(direction, distance, duration);
    }

    // 연쇄로 밀려나는 쪽: 이번 밀림에서 이미 밀린 캐릭터는 다시 밀지 않는다. 주변 밀림은 다시 쓰지 않고 부딪힌 아군만 이어서 민다
    private void DisplaceChained(Vector3 direction, float distance, float duration)
    {
        if (duration <= 0f || distance <= 0f || !Displaced.Add(this))
            return;

        PushBlockedAlly(direction, distance, duration, StartDisplace(direction, distance, duration));
    }

    // 밀리다 아군(동료·플레이어) 몸에 막혔으면, 막힌 뒤 남은 거리의 일부만큼 그 아군도 같은 방향으로 민다.
    // 비율을 곱해 가므로 연쇄는 짧아지다 최소 거리에서 멈춘다. 벽·소품에 막힌 것은 밀지 않는다.
    // shortcut: 닿는 순간이 아니라 밀기 시작할 때 한꺼번에 민다. 부딪히는 순간에 맞추려면 도약 단계마다 접촉을 검사해야 한다.
    private void PushBlockedAlly(Vector3 direction, float distance, float duration, float moved)
    {
        if (_displaceRules == null)
            return;

        float remaining = (distance - moved) * _displaceRules.ChainRatio;
        if (remaining <= 0f || remaining < _displaceRules.MinChainDistance)
            return;

        Collider blocker = _sweep.LastBlocker;
        PlayerMovement ally = blocker != null ? blocker.GetComponentInParent<PlayerMovement>() : null;
        if (ally == null || ally == this)
            return;

        // 속도는 그대로 두고 거리만 줄인다
        ally.DisplaceChained(direction, remaining, duration * remaining / distance);
    }

    // 맞은 캐릭터 주변 반경 안의 아군을 맞은 캐릭터에서 바깥쪽으로 짧게 민다. 이미 밀린 아군(경로에서 부딪힌 쪽)은 건너뛴다.
    // 아군 목록은 Party를 돈다 (물리 쿼리가 필요 없다). 죽은 아군은 밀지 않는다
    private void PushNearAllies(Vector3 origin, Vector3 direction, float distance, float duration)
    {
        float radius = _displaceRules.NearRadius;
        float pushed = distance * _displaceRules.NearRatio;
        if (radius <= 0f || pushed <= 0f || pushed < _displaceRules.MinChainDistance)
            return;

        foreach (PartyMember member in Party.Members)
        {
            if (member.Object == null || member.Object == gameObject || (member.Health != null && !member.Health.IsAlive))
                continue;

            if (!member.Object.TryGetComponent(out PlayerMovement ally) || Displaced.Contains(ally))
                continue;

            Vector3 away = member.Object.transform.position - origin;
            away.y = 0f;
            if (away.magnitude > radius)
                continue;

            // 겹쳐 서 있어서 바깥 방향을 알 수 없으면 맞은 방향으로 민다
            Vector3 pushDirection = away.sqrMagnitude > 0.0001f ? away.normalized : direction;
            ally.DisplaceChained(pushDirection, pushed, duration * pushed / distance);
        }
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
            EndLeap();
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

    private void EndLeap()
    {
        IsLeaping = false;
        _leapRemaining = 0f;
        _sweep.RestoreEnemyCollisions();
        // 경사를 따라 오르던 위쪽 속도가 남아 도약이 끝나는 순간 몸이 튀어 오르지 않게 한다
        _body.linearVelocity = new Vector3(0f, Mathf.Min(_body.linearVelocity.y, 0f), 0f);
        LeapFinished?.Invoke();
    }
}
