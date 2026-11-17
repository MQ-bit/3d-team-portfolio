using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 밀려날 때(PlayerMovement.Displace) 아군이 같이 밀리는 규칙. 몸마다 하나이고 PlayerMovement가 만들어 쓴다(PlayerBodySweep과 같은 방식).
/// Brute 돌진에 맞은 캐릭터(넘어짐 상태)가 밀릴 때만 아군을 민다.
/// - 연쇄: 밀리다 아군 몸에 막히면 남은 거리의 일부만큼 그 아군도 같은 방향으로 민다. 부딪힌 아군(조종 중인 캐릭터 제외)은 짧게 넘어진다
/// - 주변: 맞은 캐릭터 주변 반경 안의 아군은 바깥쪽으로 짧게 민다. 더 좁은 반경 안의 아군은 밀리면서 짧게 넘어진다
/// 아군은 한 번의 밀림(같은 프레임)에 한 번만 밀리고 연쇄가 우선한다. 수치는 DisplaceRulesData에서 읽는다.
/// </summary>
public sealed class AllyDisplacement
{
    // 이번 밀림(같은 프레임)에서 이미 밀린 캐릭터. 아군이 한 번의 돌진에 두 번 밀리지 않게 한다
    private static readonly HashSet<PlayerMovement> Displaced = new();
    private static int _displacedFrame = -1;

    private readonly PlayerMovement _movement;
    private readonly PlayerBodySweep _sweep;
    private readonly IStatusReceiver _status;
    private readonly DisplaceRulesData _rules;

    public AllyDisplacement(PlayerMovement movement, PlayerBodySweep sweep, IStatusReceiver status, DisplaceRulesData rules)
    {
        _movement = movement;
        _sweep = sweep;
        _status = status;
        _rules = rules;
    }

    /// <summary>밖에서 밀려난다. 넘어짐 상태이고 규칙이 있으면 아군도 같이 민다.</summary>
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

        Displaced.Add(_movement);
        Vector3 origin = _movement.transform.position;
        float moved = StartDisplace(direction, distance, duration);

        // 아군이 같이 밀리는 것은 Brute 돌진에만 적용한다: 돌진은 항상 넘어짐을 건 직후에 민다. 다른 밀림(회피 등)에는 영향이 없다
        if (_rules == null || _status == null || !_status.Has(StatusType.Knockdown))
            return;

        PushBlockedAlly(direction, distance, duration, moved);
        PushNearAllies(origin, direction, distance, duration);
    }

    // 연쇄로 밀려나는 쪽: 이번 밀림에서 이미 밀린 캐릭터는 다시 밀지 않는다. 주변 밀림은 다시 쓰지 않고 부딪힌 아군만 이어서 민다.
    // pusher는 이 캐릭터를 민 쪽이다. 넘어짐을 거는 쪽(Source)으로 쓴다.
    // knockdownSeconds가 0보다 크면 넘어짐을 먼저 걸고 민다: Brute 돌진과 같은 순서다
    private void DisplaceChained(Vector3 direction, float distance, float duration, float knockdownSeconds, GameObject pusher)
    {
        if (duration <= 0f || distance <= 0f || !Displaced.Add(_movement))
            return;

        ApplyKnockdown(knockdownSeconds, pusher);
        PushBlockedAlly(direction, distance, duration, StartDisplace(direction, distance, duration));
    }

    // 밀리는 아군을 짧게 넘어뜨린다. 조종 중인 캐릭터는 AI 동료의 사정으로 조작이 막히지 않게 제외한다
    private void ApplyKnockdown(float seconds, GameObject pusher)
    {
        if (seconds <= 0f || _status == null)
            return;

        if (_movement.TryGetComponent(out CharacterControl control) && control.Mode == ControlMode.Player)
            return;

        _status.Apply(new StatusEffect(StatusType.Knockdown, seconds, 0f, pusher));
    }

    // 도약이동으로 옮긴다. 진행 중인 도약(회피)은 끊고 시작한다 (Leap은 이미 도약 중이면 0을 돌려준다)
    private float StartDisplace(Vector3 direction, float distance, float duration)
    {
        _movement.CancelLeap();
        return _movement.Leap(direction, distance, duration);
    }

    // 밀리다 아군(동료·플레이어) 몸에 막혔으면, 막힌 뒤 남은 거리의 일부만큼 그 아군도 같은 방향으로 민다.
    // 비율을 곱해 가므로 연쇄는 짧아지다 최소 거리에서 멈춘다. 벽·소품에 막힌 것은 밀지 않는다.
    // shortcut: 닿는 순간이 아니라 밀기 시작할 때 한꺼번에 민다. 부딪히는 순간에 맞추려면 도약 단계마다 접촉을 검사해야 한다.
    private void PushBlockedAlly(Vector3 direction, float distance, float duration, float moved)
    {
        if (_rules == null)
            return;

        float remaining = (distance - moved) * _rules.ChainRatio;
        if (remaining <= 0f || remaining < _rules.MinChainDistance)
            return;

        Collider blocker = _sweep.LastBlocker;
        PlayerMovement ally = blocker != null ? blocker.GetComponentInParent<PlayerMovement>() : null;
        if (ally == null || ally == _movement)
            return;

        // 시간은 맞은 캐릭터와 같게 두고 거리만 줄인다: 속도까지 그대로 두면 0.1~0.2초 만에 끝나 순간이동처럼 보인다
        ally.AllyDisplacement.DisplaceChained(direction, remaining, duration, _rules.ChainKnockdownSeconds, _movement.gameObject);
    }

    // 맞은 캐릭터 주변 반경 안의 아군을 맞은 캐릭터에서 바깥쪽으로 짧게 민다. 이미 밀린 아군(경로에서 부딪힌 쪽)은 건너뛴다.
    // 아군 목록은 Party를 돈다 (물리 쿼리가 필요 없다). 죽은 아군은 밀지 않는다
    private void PushNearAllies(Vector3 origin, Vector3 direction, float distance, float duration)
    {
        float radius = _rules.NearRadius;
        float pushed = distance * _rules.NearRatio;
        if (radius <= 0f || pushed <= 0f || pushed < _rules.MinChainDistance)
            return;

        foreach (PartyMember member in Party.Members)
        {
            if (member.Object == null || member.Object == _movement.gameObject || (member.Health != null && !member.Health.IsAlive))
                continue;

            if (!member.Object.TryGetComponent(out PlayerMovement ally) || Displaced.Contains(ally))
                continue;

            Vector3 away = member.Object.transform.position - origin;
            away.y = 0f;
            if (away.magnitude > radius)
                continue;

            // 겹쳐 서 있어서 바깥 방향을 알 수 없으면 맞은 방향으로 민다
            Vector3 pushDirection = away.sqrMagnitude > 0.0001f ? away.normalized : direction;

            // 넘어짐은 밀림보다 좁은 반경 안의 아군만 걸린다
            float knockdown = away.magnitude <= _rules.NearKnockdownRadius ? _rules.NearKnockdownSeconds : 0f;
            ally.AllyDisplacement.DisplaceChained(pushDirection, pushed, duration, knockdown, _movement.gameObject);
        }
    }
}
