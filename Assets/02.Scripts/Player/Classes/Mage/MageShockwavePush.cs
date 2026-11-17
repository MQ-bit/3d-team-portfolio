using BoneBreaker.Enemy;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>공통 Displace 구현 전 충격파 전용 이동. 피격 대상에서 실행하므로 시전자 회피로 끊기지 않는다.</summary>
    [DefaultExecutionOrder(100)]
    public sealed class MageShockwavePush : MonoBehaviour
    {
        // shortcut: 한 스텝에 부딪힌 콜라이더가 16개를 넘으면 나머지는 벽으로 세지 않는다. 좁은 곳에서 뚫리면 늘린다.
        private static readonly RaycastHit[] StepHits = new RaycastHit[16];

        private EnemyController _enemy;
        private NavMeshAgent _agent;
        private Rigidbody _body;
        private IHealth _health;
        private IEnemyState _state;
        private Vector3 _direction;
        private float _distance;
        private float _duration;
        private float _elapsed;
        private float _previousScale;
        private bool _wasStopped;
        private bool _running;
        private RigidbodyInterpolation _previousInterpolation;

        public static void Begin(Component victim, Vector3 direction, float distance, float duration)
        {
            EnemyController enemy = victim.GetComponentInParent<EnemyController>();
            Rigidbody body = enemy == null ? victim.GetComponentInParent<Rigidbody>() : null;
            NavMeshAgent agent = enemy != null ? enemy.GetComponent<NavMeshAgent>() : null;
            if (enemy != null)
            {
                if (enemy.Data == null || enemy.Data.KnockbackImmune || enemy.CurrentState == null ||
                    !enemy.CurrentState.CanDisplace || agent == null || !agent.enabled || !agent.isOnNavMesh)
                {
                    return;
                }
            }
            else if (body == null || body.isKinematic)
            {
                return;
            }

            GameObject host = enemy != null ? enemy.gameObject : body.gameObject;
            if (!host.TryGetComponent(out MageShockwavePush push))
                push = host.AddComponent<MageShockwavePush>();
            push.Finish();
            push._enemy = enemy;
            push._agent = agent;
            push._body = body;
            push._health = host.GetComponent<IHealth>();
            push._direction = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            push._distance = Mathf.Max(0f, distance);
            push._duration = Mathf.Max(0.02f, duration);
            push._elapsed = 0f;
            if (enemy != null)
            {
                push._state = enemy.CurrentState;
                push._previousScale = enemy.Motor.StateSpeedMultiplier;
                push._wasStopped = agent.isStopped;
                enemy.Motor.StateSpeedMultiplier = 0f;
                enemy.Motor.Stop();
            }
            else
            {
                push._previousInterpolation = body.interpolation;
                body.interpolation = RigidbodyInterpolation.Interpolate;
            }
            push._running = true;
            push.enabled = true;
        }

        private void FixedUpdate()
        {
            if (_enemy != null || !_running) return;
            if (_body == null || _body.isKinematic || (_health != null && !_health.IsAlive))
            {
                Finish();
                return;
            }
            float step = NextStep(Time.fixedDeltaTime);
            bool blocked = _body.SweepTest(_direction, out RaycastHit hit, step + 0.02f,
                QueryTriggerInteraction.Ignore);
            if (blocked) step = Mathf.Min(step, Mathf.Max(0f, hit.distance - 0.02f));
            _body.MovePosition(_body.position + _direction * step);
            if (blocked || _elapsed >= _duration) Finish();
        }

        private void LateUpdate()
        {
            if (_enemy == null || !_running) return;
            if (!_agent.enabled || !_agent.isOnNavMesh || (_health != null && !_health.IsAlive) ||
                _enemy.CurrentState != _state || !_state.CanDisplace)
            {
                Finish();
                return;
            }
            float step = NextStep(Time.deltaTime);
            Vector3 start = transform.position;
            Vector3 bottom = start + Vector3.up * (_agent.radius + 0.05f);
            Vector3 top = start + Vector3.up * Mathf.Max(_agent.radius + 0.05f, _agent.height - _agent.radius);
            bool blocked = false;
            int hitCount = Physics.CapsuleCastNonAlloc(bottom, top, _agent.radius, _direction, StepHits,
                step + 0.02f, GameLayers.TerrainMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = StepHits[i];
                if (hit.collider.transform.IsChildOf(transform) ||
                    hit.collider.GetComponentInParent<IDamageable>() != null || hit.normal.y >= 0.5f)
                {
                    continue;
                }

                step = Mathf.Min(step, Mathf.Max(0f, hit.distance - 0.02f));
                blocked = true;
            }
            Vector3 end = start + _direction * step;
            if (_agent.Raycast(end, out NavMeshHit edge))
            {
                end = Vector3.MoveTowards(edge.position, start, 0.02f);
                blocked = true;
            }
            if (NavMesh.SamplePosition(end, out NavMeshHit ground, 0.1f, _agent.areaMask))
                _enemy.Motor.Warp(ground.position);
            else
                blocked = true;
            _enemy.Motor.Stop();
            if (blocked || _elapsed >= _duration) Finish();
        }

        // 이차 감속 곡선: 처음에 세게 밀리고 끝으로 갈수록 속도가 줄어든다. 프레임 수와 무관하게 총 거리를 맞춘다.
        private float NextStep(float deltaTime)
        {
            float before = Mathf.Clamp01(_elapsed / _duration);
            _elapsed += deltaTime;
            float after = Mathf.Clamp01(_elapsed / _duration);
            return _distance * ((1f - before) * (1f - before) - (1f - after) * (1f - after));
        }

        private void Finish()
        {
            if (!_running) return;
            _running = false;
            if (_enemy != null && _enemy.CurrentState == _state)
            {
                _enemy.Motor.StateSpeedMultiplier = _previousScale;
                if (!_wasStopped && _agent.enabled && _agent.isOnNavMesh)
                    _enemy.Motor.Resume();
            }
            if (_body != null) _body.interpolation = _previousInterpolation;
            enabled = false;
        }

        private void OnDisable() => Finish();
    }
}
