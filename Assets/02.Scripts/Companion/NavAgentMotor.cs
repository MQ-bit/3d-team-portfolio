using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>
    /// 프로토타입 동료 몸 (Proto_Companion 캡슐). NavMeshAgent로 걷고, 공격은 ICombatEvents.Deal로 피해를 넣는다
    /// (공통 인터페이스 4-4: 플레이어·동료 공격은 Deal로 넣어야 명중·처치 이벤트를 특성 등이 구독할 수 있다).
    /// 공격 순간에는 대상 쪽으로 돌고 짧은 선(공격 궤적)을 그린다. 범위 공격 직업은 대상 주변 적에게도 같은 피해를 준다.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(CombatEvents))]
    public class NavAgentMotor : MonoBehaviour, ICompanionMotor
    {
        private const float RepathInterval = 0.25f;
        private const float TracerSeconds = 0.08f;

        private NavMeshAgent _agent;
        private ICombatEvents _combat;
        private IStatusReceiver _status;
        private CompanionProfile _profile;
        private LineRenderer _tracer;
        private float _tracerHideAt;
        private Vector3 _lastDestination = Vector3.positiveInfinity;
        private float _nextRepathTime;

        public float AttackRange => _profile != null ? _profile.AttackRange : 0f;

        // 뇌의 Awake가 이 컴포넌트의 Awake보다 먼저 Apply를 부를 수 있어서 필요할 때 찾는다
        private NavMeshAgent Agent => _agent != null ? _agent : _agent = GetComponent<NavMeshAgent>();

        private void Awake()
        {
            _combat = GetComponent<ICombatEvents>();
            _status = GetComponent<IStatusReceiver>();
            CreateTracer();
        }

        private void Update()
        {
            if (_tracer.enabled && Time.time >= _tracerHideAt)
                _tracer.enabled = false;
        }

        /// <summary>핑 버프 이동속도 배율 (PingBuffs가 건다, 11/26). 다음 MoveTo부터 반영된다.</summary>
        public float BuffMultiplier { get; set; } = 1f;

        public void Apply(CompanionProfile profile)
        {
            _profile = profile;
            NavMeshAgent agent = Agent;
            agent.speed = profile.MoveSpeed;
            agent.angularSpeed = 720f;
            agent.acceleration = 24f;
            agent.stoppingDistance = 0.3f;
        }

        public void MoveTo(Vector3 destination, bool urgent)
        {
            NavMeshAgent agent = Agent;
            if (!agent.isOnNavMesh)
                return;

            agent.isStopped = false;
            agent.speed = _profile.MoveSpeed * (urgent ? _profile.UrgentSpeedMultiplier : 1f) * (_status != null ? _status.MoveSpeedMultiplier : 1f) * BuffMultiplier;
            if (!urgent && Time.time < _nextRepathTime && CombatRegistry.FlatSqr(destination - _lastDestination) < 0.25f)
                return;

            _nextRepathTime = Time.time + RepathInterval;
            _lastDestination = destination;
            if (NavMesh.SamplePosition(destination, out NavMeshHit hit, 2f, NavMesh.AllAreas))
                agent.SetDestination(hit.position);
        }

        public void Stop()
        {
            NavMeshAgent agent = Agent;
            if (agent != null && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }

            _lastDestination = Vector3.positiveInfinity;
        }

        public bool TryBasic(ICompanionThreat target)
        {
            Vector3 me = transform.position;
            Vector3 pos = target.PingTransform.position;
            Vector3 face = pos - me;
            face.y = 0f;
            if (face.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(face);

            int castId = AttackIds.Next();
            Deal(target, pos, castId);
            if (_profile.SplashRadius > 0f)
            {
                foreach (ICompanionThreat other in CombatRegistry.Threats)
                {
                    if (other != target && CombatRegistry.IsAlive(other)
                        && CombatRegistry.FlatSqr(other.PingTransform.position - pos) <= _profile.SplashRadius * _profile.SplashRadius)
                    {
                        Deal(other, other.PingTransform.position, castId);
                    }
                }
            }

            ShowTracer(me + Vector3.up * 1.2f, pos + Vector3.up * 1f);
            return true;
        }

        // 캡슐 몸에는 강공격·회피가 없다. 뇌는 false를 받으면 쿨타임을 쓰지 않는다
        public bool TryHeavy(ICompanionThreat target)
        {
            return false;
        }

        public bool TryDodge()
        {
            return false;
        }

        private void Deal(ICompanionThreat target, Vector3 point, int castId)
        {
            var info = new DamageInfo(_profile.AttackDamage, gameObject, Team.Player, point,
                DamageKind.Basic, SkillSlot.Basic, AttackIds.Next(), castId);
            _combat.Deal(target.Health, in info);
        }

        private void CreateTracer()
        {
            var go = new GameObject("Tracer");
            go.transform.SetParent(transform, false);
            _tracer = go.AddComponent<LineRenderer>();
            var shader = Shader.Find("Sprites/Default");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Unlit");

            _tracer.sharedMaterial = new Material(shader);
            _tracer.positionCount = 2;
            _tracer.widthMultiplier = 0.06f;
            _tracer.useWorldSpace = true;
            _tracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _tracer.enabled = false;
        }

        private void ShowTracer(Vector3 from, Vector3 to)
        {
            Color color = _profile.Tint;
            _tracer.startColor = color;
            _tracer.endColor = color;
            _tracer.SetPosition(0, from);
            _tracer.SetPosition(1, to);
            _tracer.enabled = true;
            _tracerHideAt = Time.time + TracerSeconds;
        }
    }
}
