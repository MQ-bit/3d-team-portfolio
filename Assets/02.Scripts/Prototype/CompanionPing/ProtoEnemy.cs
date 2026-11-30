using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Prototype
{
    /// <summary>
    /// 동료 AI·핑 시험용 단순 적 (적 상세 기획서의 수치를 줄여 흉내 냄). 실제 적 AI(김호준)를 대신하지 않는다.
    /// Minion: 쫓아와 근접 공격. Brute: 0.8초 경고 후 직선 돌진, 맞으면 넘어짐. Rogue: 0.7초 경고 후 덮쳐 붙잡음.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(Health))]
    public class ProtoEnemy : MonoBehaviour, ICompanionThreat
    {
        private enum Phase { Chase, Windup, Special, Recover, Grabbing }

        // Brute 돌진: 적 상세 기획서는 경고 1초·방향 고정 0.4초·14m/s. 프로토타입 체감 테스트로 더 빠르게 둔다 (11/11 피드백)
        private const float ChargeWarning = 0.8f;
        private const float ChargeAimLock = 0.3f;
        private const float ChargeSpeed = 18f;

        [SerializeField] private PingTargetKind _kind = PingTargetKind.Minion;

        private NavMeshAgent _agent;
        private Health _health;
        private GameObject _target;
        private float _retargetTimer;
        private float _nextAttack;
        private float _nextSpecial;
        private Phase _phase;
        private float _phaseEnd;
        private DangerZone _zone;
        private Vector3 _chargeDir;
        private float _chargeTravelled;
        private Vector3 _leapFrom;
        private Vector3 _leapTo;
        private GameObject _grabbed;
        private float _grabTick;
        private Renderer _renderer;
        private Color _baseColor;

        public PingTargetKind PingKind => _kind;
        public string PingName => _kind == PingTargetKind.Minion ? "잡몹" : _kind.ToString();
        public bool IsPingAlive => _health != null && _health.IsAlive;
        public Transform PingTransform => transform;
        public IHealth Health => _health;
        public bool IsSpecial => _kind == PingTargetKind.Brute || _kind == PingTargetKind.Rogue;
        public GameObject CurrentTarget => _target;
        public GameObject GrabbedTarget => _grabbed;
        public float DamagePerSecond => _kind == PingTargetKind.Brute ? 13f : _kind == PingTargetKind.Rogue ? 10f : 6f;
        public string PhaseName => _phase.ToString();

        public static ProtoEnemy Spawn(PingTargetKind kind, Vector3 position)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "Proto_" + kind;
            float scale = kind == PingTargetKind.Brute ? 1.4f : kind == PingTargetKind.Rogue ? 0.95f : 0.8f;
            go.transform.localScale = Vector3.one * scale;
            go.transform.position = position + Vector3.up * scale;
            go.AddComponent<Health>();
            NavMeshAgent agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.4f;
            agent.height = 2f;
            agent.baseOffset = 1f;
            ProtoEnemy enemy = go.AddComponent<ProtoEnemy>();
            enemy._kind = kind;
            enemy.Configure();
            return enemy;
        }

        private void Awake()
        {
            gameObject.layer = GameLayers.Enemy;
            _agent = GetComponent<NavMeshAgent>();
            _health = GetComponent<Health>();
            _renderer = GetComponent<Renderer>();
        }

        private void Configure()
        {
            float hp = _kind == PingTargetKind.Brute ? 400f : _kind == PingTargetKind.Rogue ? 200f : 40f;
            _health.Init(hp);
            _agent.speed = _kind == PingTargetKind.Brute ? 3f : _kind == PingTargetKind.Rogue ? 6f : 3.5f;
            _agent.acceleration = 20f;
            _agent.angularSpeed = 540f;
            _agent.avoidancePriority = _kind == PingTargetKind.Brute ? 30 : _kind == PingTargetKind.Rogue ? 40 : 50;
            _baseColor = _kind == PingTargetKind.Brute ? new Color(0.75f, 0.45f, 0.2f)
                : _kind == PingTargetKind.Rogue ? new Color(0.35f, 0.15f, 0.45f) : new Color(0.85f, 0.85f, 0.8f);
            _renderer.material.color = _baseColor;
            _nextSpecial = Time.time + Random.Range(2f, 4f);
            NavMeshHit hit;
            if (NavMesh.SamplePosition(transform.position, out hit, 3f, NavMesh.AllAreas))
                _agent.Warp(hit.position);
        }

        private void OnEnable()
        {
            CombatRegistry.Register(this);
            if (_health != null)
            {
                _health.Died += OnDied;
                _health.Damaged += OnDamaged;
            }
        }

        private void OnDisable()
        {
            CombatRegistry.Unregister(this);
            if (_health != null)
            {
                _health.Died -= OnDied;
                _health.Damaged -= OnDamaged;
            }

            ClearZone();
            Release();
        }

        private void Update()
        {
            if (!_health.IsAlive)
                return;

            UpdateTarget();
            switch (_phase)
            {
                case Phase.Chase: Chase(); break;
                case Phase.Windup: Windup(); break;
                case Phase.Special: Special(); break;
                case Phase.Recover:
                    if (Time.time >= _phaseEnd)
                        SetPhase(Phase.Chase, 0f);
                    break;
                case Phase.Grabbing: Grabbing(); break;
            }
        }

        // ---------------------------------------------------------------- 대상

        private void UpdateTarget()
        {
            if (_phase != Phase.Chase)
                return;

            _retargetTimer -= Time.deltaTime;
            if (_target != null && IsValid(_target) && _retargetTimer > 0f)
                return;

            _retargetTimer = 0.5f;
            GameObject best = null;
            float bestSqr = float.MaxValue;
            foreach (PartyMember member in Party.Members)
            {
                if (member.Object == null || member.Health == null || !member.Health.IsAlive)
                    continue;

                float sqr = CombatRegistry.FlatSqr(member.Object.transform.position - transform.position);
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = member.Object;
                }
            }

            // 적 상세 기획서 5.2: 새 후보가 2m 이상 더 가까울 때만 대상을 바꾼다
            if (_target != null && IsValid(_target) && best != null)
            {
                float current = Mathf.Sqrt(CombatRegistry.FlatSqr(_target.transform.position - transform.position));
                if (Mathf.Sqrt(bestSqr) + 2f >= current)
                    return;
            }

            _target = best;
        }

        private static bool IsValid(GameObject target)
        {
            IHealth health = target.GetComponent<IHealth>();
            return health != null && health.IsAlive;
        }

        private static bool IsDisabled(GameObject target)
        {
            IStatusReceiver status = target.GetComponent<IStatusReceiver>();
            return status != null && (status.Has(StatusType.Knockdown) || status.Has(StatusType.Grabbed));
        }

        // ---------------------------------------------------------------- 쫓기와 기본 공격

        private void Chase()
        {
            if (_target == null || !_agent.isOnNavMesh)
                return;

            Vector3 targetPos = _target.transform.position;
            float dist = Mathf.Sqrt(CombatRegistry.FlatSqr(targetPos - transform.position));
            float range = _kind == PingTargetKind.Brute ? 2.2f : 1.6f;

            if (TryStartSpecial(dist))
                return;

            _agent.isStopped = dist <= range * 0.8f;
            if (!_agent.isStopped)
                _agent.SetDestination(targetPos);

            if (dist <= range && Time.time >= _nextAttack)
            {
                float damage = _kind == PingTargetKind.Brute ? 20f : _kind == PingTargetKind.Rogue ? 8f : 6f;
                float interval = _kind == PingTargetKind.Brute ? 1.5f : _kind == PingTargetKind.Rogue ? 0.8f : 1f;
                _nextAttack = Time.time + interval;
                Hit(_target, damage, DamageKind.Basic);
            }
        }

        private void Hit(GameObject target, float damage, DamageKind kind)
        {
            IDamageable damageable = target.GetComponent<IDamageable>();
            if (damageable == null)
                return;

            var info = new DamageInfo(damage, gameObject, Team.Enemy, target.transform.position, kind, SkillSlot.None,
                AttackIds.Next(), AttackIds.Next());
            damageable.TakeDamage(in info);
        }

        // ---------------------------------------------------------------- 특수 스킬

        private bool TryStartSpecial(float dist)
        {
            if (!IsSpecial || Time.time < _nextSpecial || IsDisabled(_target))
                return false;

            if (_kind == PingTargetKind.Brute && (dist < 3f || dist > 8f))
                return false;

            if (_kind == PingTargetKind.Rogue && dist > 4f)
                return false;

            _agent.isStopped = true;
            _agent.ResetPath();
            _zone = new DangerZone { Source = gameObject };
            if (_kind == PingTargetKind.Brute)
            {
                _zone.Length = 8f;
                _zone.HalfWidth = 0.7f;
                _zone.HitTime = Time.time + ChargeWarning;
                SetPhase(Phase.Windup, ChargeWarning);
            }
            else
            {
                _zone.Radius = 1.2f;
                _zone.HitTime = Time.time + 0.7f + 0.35f;
                SetPhase(Phase.Windup, 0.7f);
            }

            UpdateZoneAim(true);
            CombatRegistry.AddZone(_zone);
            _renderer.material.color = Color.red;
            return true;
        }

        private void Windup()
        {
            // 처음에는 대상을 따라 조준하고, 마지막 0.3초(Rogue 0.2초)는 방향·착지점을 고정한다
            float lockTime = _kind == PingTargetKind.Brute ? ChargeAimLock : 0.2f;
            if (_phaseEnd - Time.time > lockTime)
                UpdateZoneAim(false);

            if (Time.time < _phaseEnd)
                return;

            _renderer.material.color = _baseColor;
            if (_kind == PingTargetKind.Brute)
            {
                _chargeDir = _zone.Direction;
                _chargeTravelled = 0f;
                SetPhase(Phase.Special, 1f);
            }
            else
            {
                _leapFrom = transform.position;
                _leapTo = _zone.Origin;
                _agent.enabled = false;
                SetPhase(Phase.Special, 0.35f);
            }
        }

        private void UpdateZoneAim(bool first)
        {
            if (_target == null)
                return;

            Vector3 targetPos = _target.transform.position;
            if (_kind == PingTargetKind.Brute)
            {
                Vector3 dir = targetPos - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude < 0.01f)
                    dir = transform.forward;

                _zone.Origin = transform.position;
                _zone.Direction = dir.normalized;
                transform.rotation = Quaternion.LookRotation(_zone.Direction);
            }
            else
            {
                _zone.Origin = new Vector3(targetPos.x, 0f, targetPos.z);
            }
        }

        private void Special()
        {
            if (_kind == PingTargetKind.Brute)
                Charge();
            else
                Leap();
        }

        private void Charge()
        {
            const float speed = ChargeSpeed;
            Vector3 before = transform.position;
            _agent.Move(_chargeDir * speed * Time.deltaTime);
            float moved = Vector3.Distance(before, transform.position);
            _chargeTravelled += moved;

            foreach (PartyMember member in Party.Members)
            {
                if (member.Object == null || member.Health == null || !member.Health.IsAlive)
                    continue;

                if (CombatRegistry.FlatSqr(member.Object.transform.position - transform.position) > 1.1f * 1.1f)
                    continue;

                Hit(member.Object, 25f, DamageKind.Skill);
                member.Status?.Apply(new StatusEffect(StatusType.Knockdown, 0f, 0f, gameObject));
                EndCharge(0.8f);
                return;
            }

            bool wall = moved < speed * Time.deltaTime * 0.3f;
            if (wall)
            {
                // 벽에 부딪히면 스스로 기절 (반격 기회)
                EndCharge(1.5f);
                return;
            }

            if (_chargeTravelled >= 8f)
                EndCharge(0.8f);
        }

        private void EndCharge(float recover)
        {
            ClearZone();
            _nextSpecial = Time.time + 8f;
            SetPhase(Phase.Recover, recover);
        }

        private void Leap()
        {
            float t = 1f - Mathf.Clamp01((_phaseEnd - Time.time) / 0.35f);
            var pos = Vector3.Lerp(_leapFrom, _leapTo + Vector3.up * transform.localScale.y, t);
            pos.y += Mathf.Sin(t * Mathf.PI) * 1.5f;
            transform.position = pos;
            if (t < 1f)
                return;

            _agent.enabled = true;
            if (NavMesh.SamplePosition(_leapTo, out NavMeshHit hit, 2f, NavMesh.AllAreas))
                _agent.Warp(hit.position);

            ClearZone();
            if (_target != null && IsValid(_target) && CombatRegistry.FlatSqr(_target.transform.position - _leapTo) <= 1.2f * 1.2f)
            {
                _grabbed = _target;
                _grabTick = Time.time;
                IStatusReceiver status = _grabbed.GetComponent<IStatusReceiver>();
                status?.Apply(new StatusEffect(StatusType.Grabbed, 0f, 0f, gameObject));
                SetPhase(Phase.Grabbing, 0f);
            }
            else
            {
                _nextSpecial = Time.time + 10f;
                SetPhase(Phase.Recover, 1f);
            }
        }

        private void Grabbing()
        {
            if (_grabbed == null || !IsValid(_grabbed))
            {
                Release();
                SetPhase(Phase.Recover, 1f);
                return;
            }

            if (_agent.isOnNavMesh)
                _agent.Warp(_grabbed.transform.position + _grabbed.transform.forward * 0.6f);

            if (Time.time - _grabTick >= 1f)
            {
                _grabTick = Time.time;
                Hit(_grabbed, 8f, DamageKind.SkillTick);
            }
        }

        private void Release()
        {
            if (_grabbed == null)
                return;

            IStatusReceiver status = _grabbed.GetComponent<IStatusReceiver>();
            status?.Remove(StatusType.Grabbed);
            _grabbed = null;
            _nextSpecial = Time.time + 10f;
        }

        // 동료가 붙잡혔을 때는 플레이어의 공격이 맞아야 풀린다 (메모 9장)
        private void OnDamaged(DamageInfo info, DamageResult result)
        {
            if (_grabbed == null || !result.Accepted || !Party.HasPlayer || info.Attacker != Party.Player.Object)
                return;

            Release();
            if (_agent.isOnNavMesh)
            {
                Vector3 back = transform.position - Party.Player.Object.transform.position;
                back.y = 0f;
                _agent.Warp(transform.position + back.normalized * 2f);
            }

            SetPhase(Phase.Recover, 1f);
        }

        private void OnDied()
        {
            ClearZone();
            Release();
            CombatRegistry.Unregister(this);
            _renderer.material.color = Color.black;
            if (_agent.isOnNavMesh)
                _agent.isStopped = true;

            Destroy(gameObject, 0.6f);
        }

        private void ClearZone()
        {
            if (_zone == null)
                return;

            CombatRegistry.RemoveZone(_zone);
            _zone = null;
        }

        private void SetPhase(Phase phase, float seconds)
        {
            _phase = phase;
            _phaseEnd = Time.time + seconds;
            if (phase == Phase.Chase && _agent.enabled && _agent.isOnNavMesh)
                _agent.isStopped = false;
        }
    }
}
