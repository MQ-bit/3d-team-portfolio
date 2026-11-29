using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    public enum CompanionState
    {
        Active = 0,     // Utility가 행동을 고름
        CatchUp = 1,    // 너무 멀어져 플레이어에게 달려감
        Disabled = 2,   // 넘어짐·붙잡힘
        Downed = 3,     // 체력 0
    }

    public enum CompanionAction
    {
        Follow = 0,
        Attack = 1,
        MoveHold = 2,
        Guard = 3,
        Retreat = 4,
        Dodge = 5,
    }

    /// <summary>
    /// 동료 AI 프로토타입 (기획 정리 3·4장, 결정 Q1~Q8).
    /// 큰 상태는 FSM(CompanionState)이 맡고, Active 안에서는 0.2초마다 행동 후보에 점수를 매겨 가장 높은 것을 고른다(Utility).
    /// 핑은 후보 점수에 보너스(또는 감점)를 얹을 뿐이다. 판단 결과는 말풍선으로 플레이어에게 알린다.
    /// 걷기·공격 실행은 같은 오브젝트의 몸(ICompanionMotor)에 맡긴다. 뇌는 언제·어디로·누구를 칠지만 정한다.
    /// 수치는 GameConfig에서 읽는다: 거리 값은 CompanionData, 직업 수치는 ClassStatsData (CompanionProfile).
    /// 숫자 키 동료 지시(MG12)는 ICommandable로 받는다.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class CompanionBrain : MonoBehaviour, IPingTarget, ICommandable
    {
        // 말풍선 연출 값 (판단에는 쓰지 않는다). 판단 수치는 CompanionData에서 읽는다
        private const float AlertCooldown = 10f;
        private const float TiredAlertRange = 8f;      // 이 안에 적이 있을 때만 "버거워!"

        private static readonly List<CompanionBrain> Registered = new List<CompanionBrain>();
        private static readonly HashSet<ICompanionThreat> AnnouncedThreats = new HashSet<ICompanionThreat>();
        private static string _lastReply;
        private static float _lastReplyTime;

        [SerializeField] private ClassType _class = ClassType.Crossbow;
        [Tooltip("동료 거리 값(Companion)과 직업 수치(ClassStats)를 읽는다")]
        [SerializeField] private GameConfig _config;
        [Tooltip("끄면 몸의 색과 이름을 바꾸지 않는다. 자기 모델과 이름이 있는 직업 프리팹 몸용")]
        [SerializeField] private bool _paintBody = true;
        [Tooltip("핑이 없을 때 경고에 반응하는 시각. 판정 시각(돌진 시작·착지) 기준 초 (음수 = 판정 전). 대부분 늦어서 맞고 멀리 있으면 가끔 피한다 (Q6)")]
        [SerializeField] private Vector2 _lateReaction = new Vector2(-0.05f, 0.3f);

        private readonly List<string> _debugScores = new List<string>();
        private readonly Dictionary<DangerZone, float> _noticedZones = new Dictionary<DangerZone, float>();
        private readonly Dictionary<string, float> _alertTimes = new Dictionary<string, float>();

        private CompanionProfile _profile;
        private ICompanionMotor _motor;
        private Health _health;
        private IStatusReceiver _status;
        private ISkillCaster _caster;
        private CompanionSkillUser _skills;
        private Renderer _renderer;

        private CompanionState _state;
        private CompanionAction _action;
        private ICompanionThreat _attackTarget;
        private Vector3 _holdPoint;
        private float _holdLeash;
        private Transform _guardTarget;
        private DangerZone _dodgeZone;
        private bool _dodgeAlerted;
        private Vector3 _retreatPoint;
        private bool _retreatUrgent;
        private float _retreatRepickTime;
        private readonly List<(Vector3 center, float safeRadius)> _fleeFrom = new List<(Vector3, float)>();
        private float _thinkTimer;
        private float _committedAt;
        private float _nextAttackTime;
        private float _nextHeavyTime;
        private float _nextDodgeTime;
        private SkillData _heavySkill;  // 강공격(우클릭) 사거리·쿨타임. 직업 에셋에 없으면 null
        private SkillData _dodgeSkill;  // 회피(Space) 쿨타임. 직업 에셋에 없으면 null
        private Vector3 _firingSpot;
        private float _firingSpotTime;
        private Ping _pendingResume;
        private bool _isStayer;
        private bool _inDanger;

        public static IReadOnlyList<CompanionBrain> All => Registered;

        private float DetectRange => _config.Companion.DetectRange;
        private float FollowDistance => _config.Companion.FollowDistance;
        private float CatchUpDistance => _config.Companion.CatchUpDistance;
        private CompanionData Data => _config.Companion;

        public GameConfig Config => _config;
        public CompanionProfile Profile => _profile;
        public ClassType Class => _class;
        public CompanionState State => _state;
        public CompanionAction Action => _action;
        public ICompanionThreat AttackTarget => _attackTarget;
        public IReadOnlyList<string> DebugScores => _debugScores;
        public IHealth Health => _health;
        public Vector3 FiringSpot => _firingSpot;

        public bool IsAvailable => _health != null && _health.IsAlive && _state != CompanionState.Disabled;

        public PingTargetKind PingKind => PingTargetKind.Ally;
        public string PingName => _profile != null ? _profile.DisplayName : name;
        public bool IsPingAlive => _health != null && _health.IsAlive;
        public Transform PingTransform => transform;

        public void Setup(ClassType classType)
        {
            _class = classType;
            ApplyProfile();
        }

        /// <summary>
        /// 숫자 키 동료 궁극기 지시 (ICommandable, JH19-1~3). 입력 쪽은 CompanionCommands.TryCommand로 부른다.
        /// 쓸 스킬은 직업 에셋의 동료 스킬 슬롯(ClassStatsData.CompanionSkillSlot, 11/16 결정: 세 직업 모두 R)이다.
        /// 스킬이 있는 몸이면 CompanionSkillUser가 '자리 잡고 쓰기'와 거절 말풍선을 맡는다.
        /// 스킬이 없는 몸(NavAgentMotor 캡슐)이나 플레이어가 조종 중인 몸(뇌가 꺼져 있다)은 받지 않는다.
        /// </summary>
        public bool TryUseCompanionSkill()
        {
            if (_skills != null)
                return _skills.TryCommandUltimate();

            if (!enabled || !IsAvailable || _caster == null)
                return false;

            ClassStatsData stats = _config.GetClass(_class);
            if (stats == null)
                return false;

            ICompanionThreat target = CanSee(_attackTarget)
                ? _attackTarget
                : NearestThreat(transform.position, DetectRange, true);
            if (target == null)
                return false;

            SkillSlot slot = stats.CompanionSkillSlot;
            return _caster.CanCast(slot) && _caster.TryCast(slot, target.PingTransform.position);
        }

        /// <summary>궁극기 지시를 받아 아직 쓰기 전인지 (CompanionSkillUser가 자리 잡는 중·예약 중). 같은 지시를 여러 번 눌렀는지 가릴 때 쓴다.</summary>
        public bool IsUltimatePending => _skills != null && _skills.IsUltimatePending;

        [System.Obsolete("11/11 폐지. 핑을 쓴다")]
        public void SetTactic(Tactic tactic)
        {
        }

        // ---------------------------------------------------------------- Unity 생명주기

        private void Awake()
        {
            if (!TryGetComponent(out _motor))
            {
                Debug.LogError($"[CompanionBrain] {name}: 몸(ICompanionMotor, 예: NavAgentMotor)이 없어 동료 뇌를 끕니다.", this);
                enabled = false;
                return;
            }

            if (_config == null || _config.Companion == null)
            {
                Debug.LogError($"[CompanionBrain] {name}: GameConfig(동료 데이터 포함)가 연결되지 않아 동료 뇌를 끕니다.", this);
                enabled = false;
                return;
            }

            _health = GetComponent<Health>();
            _status = GetComponent<IStatusReceiver>();
            _caster = GetComponent<ISkillCaster>();
            // 스킬이 있는 몸(직업 프리팹)이면 동료 스킬 사용(JH19)을 붙인다. 프리팹을 고치지 않도록 여기서 붙인다
            if (_caster != null && !TryGetComponent(out _skills))
                _skills = gameObject.AddComponent<CompanionSkillUser>();

            // 몸이 붙인 공격 궤적 선(LineRenderer)이 아니라 몸 자체의 렌더러를 칠한다
            foreach (Renderer candidate in GetComponentsInChildren<Renderer>())
            {
                if (!(candidate is LineRenderer))
                {
                    _renderer = candidate;
                    break;
                }
            }

            ApplyProfile();
        }

        // 파티 등록과 최대 체력은 몸을 만드는 쪽(PartyFactory)이 한 곳에서 한다. 뇌는 켜져 있는 동안 생각만 한다
        private void OnEnable()
        {
            Registered.Add(this);
            PingBoard.Issued += OnPingIssued;
            PingBoard.Ended += OnPingEnded;
        }

        private void OnDisable()
        {
            Registered.Remove(this);
            PingBoard.Issued -= OnPingIssued;
            PingBoard.Ended -= OnPingEnded;
        }

        private void ApplyProfile()
        {
            if (_config == null)
                return;

            ClassStatsData stats = _config.GetClass(_class);
            _profile = CompanionProfile.Create(_class, _config.Companion, stats);
            _heavySkill = stats != null ? stats.GetSkill(SkillSlot.Heavy) : null;
            _dodgeSkill = stats != null ? stats.GetSkill(SkillSlot.Dodge) : null;
            if (_profile == null)
            {
                Debug.LogError($"[CompanionBrain] {name}: {_class} 동료 수치(CompanionData 직업별 성격 또는 ClassStats)가 없어 동료 뇌를 끕니다.", this);
                enabled = false;
                return;
            }

            _motor?.Apply(_profile);

            if (!_paintBody)
                return;

            if (_renderer != null)
                _renderer.material.color = _profile.Tint;

            name = "Companion_" + _profile.DisplayName;
        }

        // ---------------------------------------------------------------- 구출 직후 감옥에서 나오기 (11/24)

        private const float ExitArriveDistance = 0.8f;   // 이만큼 가까워지면 나온 것으로 본다 (판정 여유값)
        private Vector3 _exitPoint;
        private float _exitUntil = -1f;
        private bool _waitingInCell;
        private float _waitUntil;

        /// <summary>
        /// 구출 직후 감옥 밖 exitPoint까지 먼저 걸어 나온다 (Jail이 부른다). 주변에 적이 있어도 감옥 안에 머물지 않게 한다.
        /// 11/25: 무슨 일이 있어도 나오는 게 1순위다. 나오는 동안에는 공격·위험 피하기·지시를 하지 않고 문 밖으로만 간다
        /// (전에는 닿는 적을 때리거나 위험 경고를 피하느라 감옥 안에 머물렀다). seconds가 지나면 못 나왔어도 평소 판단으로 돌아간다.
        /// </summary>
        public void LeaveCell(Vector3 exitPoint, float seconds)
        {
            _waitingInCell = false;
            _exitPoint = exitPoint;
            _exitUntil = Time.time + seconds;
        }

        /// <summary>
        /// 구출됐지만 창살이 아직 올라가는 중이라 길이 없을 때 감옥 안에 가만히 서 있게 한다 (11/25, Jail이 부른다).
        /// 길이 열리면 Jail이 LeaveCell을 불러 나오게 한다. 길이 없는데 나오려다 감옥 안을 왔다 갔다 하지 않게 한다.
        /// maxSeconds가 지나도 LeaveCell이 오지 않으면(창살 연출이 끊긴 경우) 평소 판단으로 돌아간다.
        /// </summary>
        public void WaitInCell(float maxSeconds)
        {
            _waitingInCell = true;
            _waitUntil = Time.time + maxSeconds;
            _exitUntil = -1f;
        }

        private bool UpdateLeaveCell()
        {
            if (_waitingInCell)
            {
                if (Time.time > _waitUntil)
                {
                    _waitingInCell = false;
                    Think(true);
                    return false;
                }

                StopMoving();
                return true;
            }

            if (_exitUntil < 0f)
                return false;

            Vector3 me = transform.position;
            if (Time.time > _exitUntil || CombatRegistry.FlatSqr(me - _exitPoint) <= ExitArriveDistance * ExitArriveDistance)
            {
                _exitUntil = -1f;
                Think(true);
                return false;
            }

            MoveTo(_exitPoint, true);
            return true;
        }

        private void Update()
        {
            if (!UpdateState())
                return;

            UpdateDanger();
            UpdateAlerts();

            if (UpdateLeaveCell())
                return;

            _thinkTimer -= Time.deltaTime;
            if (_thinkTimer <= 0f)
                Think(false);

            Execute();
        }

        // ---------------------------------------------------------------- FSM (큰 상태)

        /// <returns>Active 또는 CatchUp이면 true (행동을 계속한다)</returns>
        private bool UpdateState()
        {
            if (!_health.IsAlive)
            {
                if (_state != CompanionState.Downed)
                {
                    _state = CompanionState.Downed;
                    StopMoving();
                    if (_paintBody && _renderer != null)
                        _renderer.material.color = Color.gray;
                }

                return false;
            }

            if (_status != null && (_status.Has(StatusType.Knockdown) || _status.Has(StatusType.Grabbed)))
            {
                if (_state != CompanionState.Disabled)
                {
                    _state = CompanionState.Disabled;
                    StopMoving();
                    Alert("help", "도와줘!");
                }

                return false;
            }

            if (_state == CompanionState.Disabled || _state == CompanionState.Downed)
            {
                _state = CompanionState.Active;
                Think(true);
            }

            float playerDistance = PlayerDistance();
            if (_state == CompanionState.Active && playerDistance > CatchUpDistance)
                _state = CompanionState.CatchUp;
            else if (_state == CompanionState.CatchUp && playerDistance < FollowDistance + Data.CatchUpStopMargin)
                _state = CompanionState.Active;

            return true;
        }

        // ---------------------------------------------------------------- 경고 읽기 (Q6)

        private void UpdateDanger()
        {
            _dodgeZone = null;
            float now = Time.time;
            foreach (DangerZone zone in CombatRegistry.Zones)
            {
                if (now > zone.HitTime || !zone.Contains(transform.position, 0.6f))
                    continue;

                // 회피 핑이 그 몬스터에 붙어 있으면 즉시(경고 중에 찍어도 그때부터 바로), 아니면 판정 직전·직후에야 알아챈다
                bool alerted = IsAlerted(zone.Source) || CautionStrength(now) > 0f;
                if (!_noticedZones.TryGetValue(zone, out float reactAt))
                {
                    reactAt = alerted ? now : zone.HitTime + Random.Range(_lateReaction.x, _lateReaction.y);
                    _noticedZones[zone] = reactAt;
                }
                else if (alerted && reactAt > now)
                {
                    reactAt = now;
                    _noticedZones[zone] = reactAt;
                }

                if (now >= reactAt)
                {
                    _dodgeZone = zone;
                    _dodgeAlerted = alerted;
                    break;
                }
            }

            if (_noticedZones.Count > 8)
                _noticedZones.Clear();
        }

        private static bool IsAlerted(GameObject source)
        {
            foreach (Ping ping in PingBoard.Active)
            {
                if (ping.Rule.Alert && ping.HasTarget && ping.Target.PingTransform.gameObject == source)
                    return true;
            }

            return false;
        }

        // ---------------------------------------------------------------- 상황 알림

        private void UpdateAlerts()
        {
            // 적이 없으면 체력이 낮아도 조용히 있는다
            if (_health.Ratio < _profile.RetreatHpRatio && CombatRegistry.CountNear(transform.position, TiredAlertRange, true) > 0)
                Alert("tired", "버거워!");

            foreach (ICompanionThreat threat in CombatRegistry.Threats)
            {
                if (!threat.IsSpecial || AnnouncedThreats.Contains(threat) || !CombatRegistry.IsNoticed(threat))
                    continue;

                if (CombatRegistry.FlatSqr(threat.PingTransform.position - transform.position) > 14f * 14f)
                    continue;

                AnnouncedThreats.Add(threat);
                string line = threat.PingKind == PingTargetKind.Brute ? "Brute 온다!" : "Rogue다!";
                Alert("see" + threat.GetHashCode(), line);
            }
        }

        private void Alert(string key, string line)
        {
            float now = Time.unscaledTime;
            if (_alertTimes.TryGetValue(key, out float last) && now - last < AlertCooldown)
                return;

            _alertTimes[key] = now;
            SpeechBubbles.Say(transform, line, SpeechKind.Alert);
        }

        // ---------------------------------------------------------------- Utility 판단

        private struct Candidate
        {
            public CompanionAction Action;
            public float Score;
            public ICompanionThreat Threat;
            public Vector3 Point;
            public float Leash;
            public Transform GuardTarget;
            public string Label;
        }

        private readonly List<Candidate> _candidates = new List<Candidate>();

        private void Think(bool force)
        {
            _thinkTimer = Data.ThinkInterval;
            if (_state == CompanionState.CatchUp)
            {
                SetAction(CompanionAction.Follow, null);
                return;
            }

            if (_dodgeZone != null)
            {
                SetAction(CompanionAction.Dodge, null);
                return;
            }

            float now = Time.time;
            Vector3 me = transform.position;
            float hp = _health.Ratio;
            int enemiesNearMe = CombatRegistry.CountNear(me, Data.NearEnemyRadius, true);
            Transform player = Party.HasPlayer ? Party.Player.Object.transform : null;
            Vector3 playerPos = player != null ? player.position : me;
            ICompanionThreat playerTarget = CombatRegistry.PlayerTarget(Data);
            _isStayer = ShouldStayWithPlayer(playerPos);

            _candidates.Clear();

            // 따라가기
            float followScore = 0.15f + 0.6f * Mathf.Clamp01((PlayerDistance() - FollowDistance) / 9f)
                + (CombatRegistry.CountNear(me, Data.CalmRadius, true) == 0 ? 0.25f : 0f);
            _candidates.Add(new Candidate { Action = CompanionAction.Follow, Score = followScore, Label = "따라가기" });

            // 물러나기 (생존 우선, Q1): 기준 체력 아래에서 적에게 둘러싸이면 핑 보너스를 1/5로 줄이고 물러나기가 이긴다
            // "조심해" 핑을 받으면 물러나는 체력 기준이 20%p 올라가고, 적에게 붙으면 미리 거리를 벌린다
            float caution = CautionStrength(now);
            float retreatHp = _profile.RetreatHpRatio + (caution > 0f ? Data.CautionRetreatHpBonus : 0f);
            _inDanger = hp < retreatHp && enemiesNearMe >= Data.RetreatMinEnemies;
            float retreat = _inDanger ? 1.2f : 0.35f * (1f - hp) * Mathf.Min(1f, enemiesNearMe / 4f);
            retreat += caution * 0.6f * Mathf.Clamp01(enemiesNearMe / 2f);
            // 회피 핑: 반경 안이면 거의 무조건 빠지고, 반경 바깥 AvoidBuffer 안에서도 미리 거리를 벌린다.
            // 경계에서 들어갔다 나왔다 떨지 않도록, 새로 물러나기 시작하는 건 버퍼의 안쪽 절반부터, 이미 물러나는 중이면 버퍼 끝까지 계속한다
            bool retreating = _action == CompanionAction.Retreat;
            float avoidBuffer = Data.AvoidBuffer;
            float startBand = retreating ? avoidBuffer : avoidBuffer * 0.5f;
            foreach (Ping ping in PingBoard.Active)
            {
                if (ping.Rule.AvoidRadius <= 0f || !RespondsTo(ping))
                    continue;

                float gap = Mathf.Sqrt(CombatRegistry.FlatSqr(me - ping.Position)) - ping.Rule.AvoidRadius;
                if (gap < startBand)
                    retreat += PingStrength(ping, now) * Mathf.Lerp(1.3f, 0.6f, Mathf.Clamp01(gap / avoidBuffer));
            }

            _candidates.Add(new Candidate { Action = CompanionAction.Retreat, Score = retreat, Label = "물러나기" });

            // 공격 후보
            foreach (ICompanionThreat threat in CombatRegistry.Threats)
            {
                if (!CanSee(threat))
                    continue;

                Vector3 pos = threat.PingTransform.position;
                float dist = Mathf.Sqrt(CombatRegistry.FlatSqr(pos - me));
                bool pinged = IsPingedThreat(threat);
                if (dist > DetectRange && CombatRegistry.FlatSqr(pos - playerPos) > DetectRange * DetectRange && !pinged)
                    continue;

                float score = 0.5f * (1f - Mathf.Clamp01(dist / 10f));
                if (threat.IsSpecial)
                    score += 0.15f;
                if (threat.GrabbedTarget != null)
                    score += 0.6f;
                if (threat.CurrentTarget == gameObject && dist < Data.TargetedByRange)
                    score += 0.15f;
                if (threat == playerTarget && (threat.IsSpecial || threat.Health.Ratio < Data.ComboTargetHpRatio))
                    score += 0.2f;   // 가끔 알아서 연계 (Q7)

                score = ApplyPingsToAttack(threat, pos, score, playerTarget, now);

                // "조심해"의 대가: 조심하는 동안은 덜 덤빈다 (최대 35% 감소)
                score *= 1f - 0.35f * Mathf.Min(1f, caution);
                _candidates.Add(new Candidate
                {
                    Action = CompanionAction.Attack,
                    Score = score,
                    Threat = threat,
                    Label = "공격 " + threat.PingName,
                });
            }

            // 핑이 만드는 자리 지키기·보호 후보
            foreach (Ping ping in PingBoard.Active)
            {
                if (!RespondsTo(ping))
                    continue;

                float strength = PingStrength(ping, now);
                PingRule rule = ping.Rule;
                if (rule.Anchor != PingAnchor.None && rule.AnchorBonus > 0f)
                {
                    Vector3 anchor = AnchorPoint(ping, playerPos);
                    float risk = _profile.EntersCrowd ? CombatRegistry.Risk(anchor, _health.Current, Data) * _profile.RiskScale : 0f;
                    float score = rule.AnchorBonus * strength * (1f - 0.8f * Mathf.Min(1f, risk));
                    if (_isStayer)
                        score *= 0.5f;

                    if (_inDanger)
                        score *= 0.2f;

                    _candidates.Add(new Candidate
                    {
                        Action = CompanionAction.MoveHold,
                        Score = score,
                        Point = anchor,
                        Leash = rule.Leash,
                        Label = "자리 " + PingNames.Of(ping.Type),
                    });
                }

                if (rule.GuardBonus > 0f && ping.HasTarget)
                {
                    _candidates.Add(new Candidate
                    {
                        Action = CompanionAction.Guard,
                        Score = 0.2f + rule.GuardBonus * strength,
                        GuardTarget = ping.Target.PingTransform,
                        Label = "보호 " + ping.TargetName,
                    });
                }
            }

            // 핑이 없어도: 붙잡히거나 넘어진 아군은 지킨다, 플레이어가 위험하면 한 명은 곁에 남는다 (Q5)
            foreach (PartyMember member in Party.Members)
            {
                if (member.Object == gameObject || member.Health == null || !member.Health.IsAlive || member.Status == null)
                    continue;

                if (member.Status.Has(StatusType.Grabbed) || member.Status.Has(StatusType.Knockdown))
                {
                    _candidates.Add(new Candidate
                    {
                        Action = CompanionAction.Guard,
                        Score = 0.6f,
                        GuardTarget = member.Object.transform,
                        Label = "보호 (구출 대기)",
                    });
                }
            }

            if (_isStayer && player != null)
            {
                _candidates.Add(new Candidate
                {
                    Action = CompanionAction.Guard,
                    Score = 0.95f,
                    GuardTarget = player,
                    Label = "곁에 남기",
                });
            }

            Choose(force, now);
        }

        private float ApplyPingsToAttack(ICompanionThreat threat, Vector3 pos, float score, ICompanionThreat playerTarget, float now)
        {
            float bonus = 0f;
            float suppress = 1f;
            bool focused = false;
            foreach (Ping ping in PingBoard.Active)
            {
                if (!RespondsTo(ping))
                    continue;

                PingRule rule = ping.Rule;
                float strength = PingStrength(ping, now);
                bool isTarget = ping.HasTarget && ping.Target == threat;

                if (rule.ExcludeTarget && isTarget)
                    return score * 0.05f;

                // 회피 구역 안의 적: 근접은 들어가야 하므로 크게 감점, 원거리는 밖에서 쏠 수 있어 조금만
                if (rule.AvoidRadius > 0f && InsideAvoid(ping, pos, 0f))
                    score *= 1f - (_profile.IsRanged ? 0.3f : 0.9f) * strength;

                bool hit = false;
                switch (rule.Focus)
                {
                    case PingFocus.Single:
                        hit = isTarget;
                        break;
                    case PingFocus.Area:
                        hit = CombatRegistry.FlatSqr(pos - ping.Position) <= rule.AreaRadius * rule.AreaRadius;
                        break;
                    case PingFocus.PlayerTarget:
                        hit = threat == playerTarget;
                        break;
                    case PingFocus.AllyTarget:
                        var ally = ping.Target as CompanionBrain;
                        hit = ally != null && ally.AttackTarget == threat;
                        break;
                }

                if (hit)
                {
                    focused = true;
                    // 근접은 적진이면 끌어당기는 힘이 줄고(광전사는 k=0.4라 대부분 들어감), 원거리는 사격 위치로 바꿔 그대로 따른다
                    float risk = _profile.EntersCrowd ? CombatRegistry.Risk(pos, _health.Current, Data) * _profile.RiskScale : 0f;
                    bonus += rule.FocusBonus * strength * (1f - 0.8f * Mathf.Min(1f, risk));
                }

                if (rule.SuppressOthers < 1f)
                    suppress = Mathf.Min(suppress, Mathf.Lerp(1f, rule.SuppressOthers, strength));
            }

            if (!focused)
                score *= suppress;

            if (_isStayer)
                bonus *= 0.5f;

            if (_inDanger)
            {
                bonus *= 0.2f;
                score *= 0.6f;
            }

            return score + Mathf.Min(bonus, 1f);
        }

        private void Choose(bool force, float now)
        {
            int bestIndex = -1;
            float bestScore = float.MinValue;
            for (int i = 0; i < _candidates.Count; i++)
            {
                Candidate c = _candidates[i];
                float score = c.Score;
                if (!force && IsCurrent(c))
                    score += c.Action == CompanionAction.Retreat ? Data.RetreatInertia : Data.ActionInertia;   // 물러나기는 한번 시작하면 조금 더 끝까지

                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = i;
                }
            }

            _debugScores.Clear();
            var sorted = new List<Candidate>(_candidates);
            sorted.Sort((a, b) => b.Score.CompareTo(a.Score));
            for (int i = 0; i < sorted.Count && i < 5; i++)
                _debugScores.Add($"{sorted[i].Label} {sorted[i].Score:F2}");

            if (bestIndex < 0)
                return;

            Candidate best = _candidates[bestIndex];
            bool changing = !IsCurrent(best);
            // 피하는 행동으로 바꿀 때는 최소 유지 시간을 기다리지 않는다
            if (changing && !force && now - _committedAt < Data.MinCommitSeconds && _action != CompanionAction.Dodge && best.Action != CompanionAction.Retreat)
                return;

            SetAction(best.Action, best.Threat);
            _holdPoint = best.Point;
            _holdLeash = best.Leash;
            _guardTarget = best.GuardTarget;

            // 보류했던 핑을 다시 따르기 시작하면 알린다
            if (_pendingResume != null && best.Action != CompanionAction.Retreat)
            {
                if (IsActive(_pendingResume))
                    SpeechBubbles.Say(transform, "다시 간다!", SpeechKind.Accept);

                _pendingResume = null;
            }
        }

        private bool IsCurrent(Candidate c)
        {
            if (c.Action != _action)
                return false;

            switch (c.Action)
            {
                case CompanionAction.Attack: return c.Threat == _attackTarget;
                case CompanionAction.Guard: return c.GuardTarget == _guardTarget;
                default: return true;
            }
        }

        private void SetAction(CompanionAction action, ICompanionThreat threat)
        {
            if (action != _action || threat != _attackTarget)
                _committedAt = Time.time;

            if (action == CompanionAction.Retreat && _action != CompanionAction.Retreat)
                _retreatRepickTime = 0f;   // 물러나기 시작하면 바로 지점을 고른다

            _action = action;
            _attackTarget = threat;
        }

        // ---------------------------------------------------------------- 핑 해석 도우미

        /// <summary>이 핑에 반응하나. '동료 지켜' 같은 핑은 찍힌 동료 자신은 반응하지 않는다.</summary>
        public bool RespondsTo(Ping ping)
        {
            bool isMe = ping.HasTarget && ping.Target == (IPingTarget)this;
            if (ping.Rule.SelfOnly)
                return isMe;

            return !(ping.Rule.OthersOnly && isMe);
        }

        /// <summary>나에게 찍힌 "조심해" 핑의 힘 (없으면 0).</summary>
        private float CautionStrength(float now)
        {
            float strength = 0f;
            foreach (Ping ping in PingBoard.Active)
            {
                if (ping.Rule.Caution && RespondsTo(ping))
                    strength = Mathf.Max(strength, PingStrength(ping, now));
            }

            return strength;
        }

        /// <summary>조심하는 중인지 (머리 위 표시용).</summary>
        public bool IsCautious => CautionStrength(Time.time) > 0f;

        /// <summary>나에게 반응하는 '경고 즉시 반응' 핑(회피 → 특수 몬스터)의 힘. 경계하느라 공격이 느려지는 대가에 쓴다.</summary>
        private float AlertStrength(float now)
        {
            float strength = 0f;
            foreach (Ping ping in PingBoard.Active)
            {
                if (ping.Rule.Alert && RespondsTo(ping))
                    strength = Mathf.Max(strength, ping.Strength(now));
            }

            return strength;
        }

        /// <summary>"조심해"를 받은 원거리 동료는 CautionBackoff만큼 더 떨어져서 싸운다 (대가가 눈에 보이게).</summary>
        private float CautionBackoff()
        {
            return _profile.IsRanged ? Data.CautionBackoff * Mathf.Min(1f, CautionStrength(Time.time)) : 0f;
        }

        private float EngageDistance()
        {
            return _profile.EngageDistance + CautionBackoff();
        }

        private float PingStrength(Ping ping, float now)
        {
            return ping.Strength(now) * _profile.PingMultiplier(ping.Type);
        }

        /// <summary>
        /// 노릴 수 있는 적인지: 알아챌 수 있거나(CombatRegistry.IsNoticed), 은신 중이어도 플레이어가 그 적에게 직접 핑을 찍었다 (11/27).
        /// 핑은 플레이어가 위치를 알려 준 것이라 그 적만은 숨어 있어도 친다. 범위 핑은 숨은 적을 알려 주지 않는다.
        /// </summary>
        private static bool CanSee(ICompanionThreat threat)
        {
            if (CombatRegistry.IsNoticed(threat))
                return true;
            if (!CombatRegistry.IsAlive(threat))
                return false;

            foreach (Ping ping in PingBoard.Active)
            {
                if (ping.HasTarget && ping.Target == threat)
                    return true;
            }

            return false;
        }

        private bool IsPingedThreat(ICompanionThreat threat)
        {
            foreach (Ping ping in PingBoard.Active)
            {
                if (ping.HasTarget && ping.Target == threat)
                    return true;

                if (ping.Rule.Focus == PingFocus.Area && CombatRegistry.FlatSqr(threat.PingTransform.position - ping.Position) <= ping.Rule.AreaRadius * ping.Rule.AreaRadius)
                    return true;
            }

            return false;
        }

        private static bool InsideAvoid(Ping ping, Vector3 position, float margin)
        {
            float r = ping.Rule.AvoidRadius + margin;
            return CombatRegistry.FlatSqr(position - ping.Position) <= r * r;
        }

        private Vector3 AnchorPoint(Ping ping, Vector3 playerPos)
        {
            Vector3 target = ping.Position;
            switch (ping.Rule.Anchor)
            {
                case PingAnchor.Between:
                    {
                        Vector3 toPing = target - playerPos;
                        toPing.y = 0f;
                        return playerPos + Vector3.ClampMagnitude(toPing * Data.BetweenRatio, Data.BetweenMaxDistance);
                    }
                case PingAnchor.Behind:
                    {
                        Transform t = ping.Target.PingTransform;
                        return t.position - t.forward * Data.BehindDistance + t.right * (_profile.IsRanged ? Data.BehindSideOffset : 0f);
                    }
                case PingAnchor.Front:
                    {
                        Vector3 toPlayer = playerPos - target;
                        toPlayer.y = 0f;
                        float distance = _profile.IsRanged ? EngageDistance() : Data.FrontMeleeDistance;
                        return target + (toPlayer.sqrMagnitude > 0.01f ? toPlayer.normalized : Vector3.forward) * distance;
                    }
                default:
                    return target;
            }
        }

        private bool ShouldStayWithPlayer(Vector3 playerPos)
        {
            Ping action = PingBoard.ActionPing();
            if (action == null || !Party.HasPlayer || CombatRegistry.CountNear(playerPos, Data.StayThreatRadius, true) < Data.StayMinEnemies)
                return false;

            if (CombatRegistry.FlatSqr(action.Position - playerPos) < Data.StayPingDistance * Data.StayPingDistance)
                return false;

            // 가장 플레이어에 가까운 동료 한 명만 남는다
            CompanionBrain closest = null;
            float best = float.MaxValue;
            foreach (CompanionBrain companion in Registered)
            {
                if (!companion.IsAvailable || !companion.RespondsTo(action))
                    continue;

                float sqr = CombatRegistry.FlatSqr(companion.transform.position - playerPos);
                if (sqr < best)
                {
                    best = sqr;
                    closest = companion;
                }
            }

            return closest == this && CountAvailable() > 1;
        }

        private static int CountAvailable()
        {
            int count = 0;
            foreach (CompanionBrain companion in Registered)
            {
                if (companion.IsAvailable)
                    count++;
            }

            return count;
        }

        private static bool IsActive(Ping ping)
        {
            foreach (Ping active in PingBoard.Active)
            {
                if (active == ping)
                    return true;
            }

            return false;
        }

        // ---------------------------------------------------------------- 대답 말풍선 (기획 정리 4.3)

        private void OnPingIssued(Ping ping)
        {
            if (!RespondsTo(ping) || _state == CompanionState.Downed)
                return;

            if (_state != CompanionState.Disabled)
                Think(true);

            int order = 0;
            foreach (CompanionBrain companion in Registered)
            {
                if (companion == this)
                    break;

                if (companion.RespondsTo(ping) && companion._state != CompanionState.Downed)
                    order++;
            }

            float delay = 0.3f + order * 0.3f;
            SpeechKind kind = SpeechKind.Accept;
            string line;

            if (_state == CompanionState.Disabled)
            {
                kind = SpeechKind.Unable;
                line = _status != null && _status.Has(StatusType.Grabbed) ? "붙잡혔어!" : "지금 못 가!";
            }
            else if (_action == CompanionAction.Retreat || _action == CompanionAction.Dodge)
            {
                kind = SpeechKind.Hold;
                line = "잠깐, 빠질게!";
                _pendingResume = ping;
            }
            else if (_isStayer)
            {
                kind = SpeechKind.Adapted;
                line = _profile.StayLine;
            }
            else if (IsCrowdedTarget(ping))
            {
                kind = SpeechKind.Adapted;
                line = _profile.AdaptedLine;
            }
            else
            {
                line = ping.Rule.Replies[Mathf.Clamp((int)_class, 0, ping.Rule.Replies.Length - 1)];
            }

            // 두 번째 동료가 같은 말을 하면 짧게
            float now = Time.unscaledTime;
            if (order > 0 && line == _lastReply && now - _lastReplyTime < 1f)
                line = "나도!";

            _lastReply = line;
            _lastReplyTime = now;
            SpeechBubbles.Say(transform, line, kind, delay);
        }

        /// <summary>공격 핑의 목적지가 적진인가 (원거리는 방식을 바꿔 따르고, 광전사는 뚫고 간다).</summary>
        private bool IsCrowdedTarget(Ping ping)
        {
            if (ping.Type != PingType.Attack && ping.Type != PingType.Defend)
                return false;

            float risk = CombatRegistry.Risk(ping.Position, _health.Current, Data) * _profile.RiskScale;
            return _profile.EntersCrowd ? CombatRegistry.CountNear(ping.Position, 4f, true) >= 4 : risk >= 0.6f;
        }

        private void OnPingEnded(Ping ping, bool completed)
        {
            if (!completed || !IsAvailable || !RespondsTo(ping))
                return;

            // 반응한 동료 중 첫 번째만 말한다
            foreach (CompanionBrain companion in Registered)
            {
                if (companion.IsAvailable && companion.RespondsTo(ping))
                {
                    if (companion != this)
                        return;

                    break;
                }
            }

            string line;
            switch (ping.Rule.End)
            {
                case PingEnd.TargetDead: line = ping.TargetName + " 처리!"; break;
                case PingEnd.ClusterThin:
                case PingEnd.AreaClear: line = "정리 끝!"; break;
                case PingEnd.TargetSafe: line = "이제 괜찮아!"; break;
                default: line = "도착!"; break;
            }

            SpeechBubbles.Say(transform, line, SpeechKind.Done, 0.2f);
        }

        // ---------------------------------------------------------------- 실행 (이동과 공격)

        private void Execute()
        {
            // 궁극기 자리를 잡는 동안은 CompanionSkillUser가 움직인다. 위험 경고를 피할 때만 뇌가 움직인다
            if (_skills != null && _skills.IsSettingUp && _action != CompanionAction.Dodge)
                return;

            Vector3 me = transform.position;
            Transform player = Party.HasPlayer ? Party.Player.Object.transform : null;
            Vector3 playerPos = player != null ? player.position : me;

            switch (_state == CompanionState.CatchUp ? CompanionAction.Follow : _action)
            {
                case CompanionAction.Follow:
                    MoveTo(FollowPoint(playerPos));
                    // 플레이어와 너무 멀어졌으면 회피로 거리를 빨리 줄인다
                    if (_state == CompanionState.CatchUp)
                        TryDodgeRoll();
                    TryAttack(NearestThreat(me, _motor.AttackRange));
                    break;

                case CompanionAction.Attack:
                    ExecuteAttack(me);
                    break;

                case CompanionAction.MoveHold:
                    {
                        ICompanionThreat target = NearestThreatTo(_holdPoint, _holdLeash + Data.HoldEngageMargin);
                        bool inside = CombatRegistry.FlatSqr(me - _holdPoint) <= _holdLeash * _holdLeash;
                        if (target != null && inside)
                        {
                            _attackTarget = target;
                            ExecuteAttack(me);
                        }
                        else
                        {
                            MoveTo(HoldSpot(me));
                            TryAttack(NearestThreat(me, _motor.AttackRange));
                        }

                        break;
                    }

                case CompanionAction.Guard:
                    {
                        if (_guardTarget == null)
                        {
                            Think(true);
                            break;
                        }

                        ICompanionThreat target = NearestThreatTo(_guardTarget.position, Data.GuardEngageRadius);
                        if (target != null)
                        {
                            _attackTarget = target;
                            ExecuteAttack(me);
                        }
                        else
                        {
                            Vector3 offset = (me - _guardTarget.position);
                            offset.y = 0f;
                            MoveTo(_guardTarget.position + (offset.sqrMagnitude > 0.01f ? offset.normalized : Vector3.back) * Data.GuardDistance);
                        }

                        break;
                    }

                case CompanionAction.Retreat:
                    {
                        if (Time.time >= _retreatRepickTime)
                        {
                            _retreatPoint = PickRetreatPoint(me, playerPos, out _retreatUrgent);
                            // 회피 핑 구역 탈출이 급하지 않으면, 다쳤을 때 가까이 켜진 회복 제단 원 안으로 물러난다
                            if (!_retreatUrgent && TryAltarSpot(me, playerPos, out Vector3 altarSpot))
                                _retreatPoint = altarSpot;
                            _retreatRepickTime = Time.time + Data.RetreatRepickSeconds;
                        }

                        MoveTo(_retreatPoint, _retreatUrgent);
                        // 회피 핑 구역 안에 있거나, 체력이 낮은데 적에게 둘러싸였으면 회피로 빠져나간다
                        if (_retreatUrgent || _inDanger)
                            TryDodgeRoll();
                        if (_profile.IsRanged)
                            TryAttack(NearestThreat(me, _motor.AttackRange, true));
                        break;
                    }

                case CompanionAction.Dodge:
                    if (_dodgeZone == null)
                    {
                        Think(true);
                        break;
                    }

                    // 회피 핑이 있으면 급하게(빠르게) 피하고, 스스로 알아챈 경우는 평소 속도로 피한다
                    MoveTo(PickDodgePoint(me), _dodgeAlerted);
                    TryDodgeRoll();
                    break;
            }
        }

        private void ExecuteAttack(Vector3 me)
        {
            if (!CanSee(_attackTarget))
            {
                Think(true);
                return;
            }

            Vector3 targetPos = _attackTarget.PingTransform.position;
            if (_profile.IsRanged)
            {
                // 사격 위치: 대상 주변 교전 거리 원 위 8곳 중 위험이 낮고 다른 동료와 겹치지 않는 곳 (기획 정리 4.5)
                float drift = EngageDistance() + Data.FiringSpotDrift;
                if (Time.time >= _firingSpotTime || CombatRegistry.FlatSqr(_firingSpot - targetPos) > drift * drift)
                {
                    _firingSpot = PickFiringSpot(targetPos, me);
                    _firingSpotTime = Time.time + Data.FiringSpotRepickSeconds;
                }

                float dist = Mathf.Sqrt(CombatRegistry.FlatSqr(targetPos - me));
                if (dist < Data.RangedMinDistance + CautionBackoff())
                {
                    Vector3 back = me - targetPos;
                    back.y = 0f;
                    MoveTo(me + back.normalized * Data.RangedBackStep);
                    // 원거리 직업은 적이 바짝 붙으면 회피로 거리를 벌린다
                    TryDodgeRoll();
                }
                else
                {
                    MoveTo(_firingSpot);
                }

                TryAttack(_attackTarget);
            }
            else
            {
                MoveTo(targetPos);
                TryAttack(_attackTarget);
            }
        }

        private Vector3 PickFiringSpot(Vector3 targetPos, Vector3 me)
        {
            Vector3 best = targetPos + (me - targetPos).normalized * EngageDistance();
            float bestCost = float.MaxValue;
            float spacingSqr = Data.FiringSpotSpacing * Data.FiringSpotSpacing;
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4f;
                Vector3 spot = targetPos + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * EngageDistance();
                if (!NavMesh.SamplePosition(spot, out NavMeshHit hit, 1f, NavMesh.AllAreas))
                    continue;

                float cost = CombatRegistry.Risk(hit.position, _health.Current, Data) * 2f + Vector3.Distance(hit.position, me) * 0.05f;
                foreach (CompanionBrain other in Registered)
                {
                    if (other != this && other._action == CompanionAction.Attack && other._profile.IsRanged
                        && CombatRegistry.FlatSqr(other._firingSpot - hit.position) < spacingSqr)
                    {
                        cost += 1f;
                    }
                }

                foreach (Ping ping in PingBoard.Active)
                {
                    if (ping.Rule.AvoidRadius > 0f && InsideAvoid(ping, hit.position, 0.5f))
                        cost += 3f;
                }

                if (cost < bestCost)
                {
                    bestCost = cost;
                    best = hit.position;
                }
            }

            return best;
        }

        private void TryAttack(ICompanionThreat target)
        {
            if (!CanSee(target) || Time.time < _nextAttackTime)
                return;

            Vector3 me = transform.position;
            Vector3 pos = target.PingTransform.position;
            float dist = Mathf.Sqrt(CombatRegistry.FlatSqr(pos - me));
            if (dist > _motor.AttackRange)
                return;

            if (_profile.IsRanged && Blocked(me, pos))
                return;

            // 핑의 대가: "조심해"는 공격 간격 최대 (1 + CautionAttackSlow)배, 특수 몬스터 경고 대비(회피 → Brute·Rogue)는 최대 (1 + AlertAttackSlow)배
            float burden = Data.CautionAttackSlow * Mathf.Min(1f, CautionStrength(Time.time)) + Data.AlertAttackSlow * AlertStrength(Time.time);

            // 강공격(우클릭)은 쿨타임이 돌아왔고 강공격 사거리 안이면 평타 대신 쓴다. 쿨타임은 직업 에셋의 강공격 값과 같다
            // (실제 쿨타임은 몸의 직업 공격 코드가 다시 확인하므로, 뇌 쪽 시계가 조금 어긋나도 입력이 무시될 뿐이다)
            if (TryHeavyAttack(target, dist))
            {
                _nextAttackTime = Time.time + _profile.AttackInterval * (1f + burden);
                return;
            }

            if (_motor.TryBasic(target))
                _nextAttackTime = Time.time + _profile.AttackInterval * (1f + burden);
        }

        private bool TryHeavyAttack(ICompanionThreat target, float dist)
        {
            if (_heavySkill == null || Time.time < _nextHeavyTime)
                return false;

            float range = _heavySkill.Get(Stat.Range, 1);
            if (range > 0f && dist > range)
                return false;

            if (!_motor.TryHeavy(target))
                return false;

            _nextHeavyTime = Time.time + _heavySkill.Get(Stat.Cooldown, 1);
            return true;
        }

        // 위험 경고를 피하는 중이면 회피(Space)로 빠져나간다. 몸은 지금 걷는 방향(경고 밖)으로 구른다
        private void TryDodgeRoll()
        {
            if (_dodgeSkill == null || Time.time < _nextDodgeTime || IsUnwarnedPounceTarget())
                return;

            if (_motor.TryDodge())
                _nextDodgeTime = Time.time + _dodgeSkill.Get(Stat.Cooldown, 1);
        }

        /// <summary>
        /// Rogue가 나를 덮치는 중(조준·도약)인데 그 Rogue에 회피 핑이 없으면 true (11/27).
        /// 이때는 회피(구르기·메이지 순간이동)를 쓰지 않는다: 스스로는 덮치기를 피하지 못하고, 플레이어가 회피 핑으로 알려 줘야 피한다.
        /// </summary>
        private bool IsUnwarnedPounceTarget()
        {
            foreach (ICompanionThreat threat in CombatRegistry.Threats)
            {
                if (threat.PingKind != PingTargetKind.Rogue || threat.CurrentTarget != gameObject || !(threat is Component component))
                    continue;

                if (component.TryGetComponent(out Enemy.RogueBehaviour rogue) && component.TryGetComponent(out Enemy.EnemyController enemy)
                    && enemy.CurrentState == rogue.PounceState && !IsAlerted(component.gameObject))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool Blocked(Vector3 from, Vector3 to)
        {
            if (!Physics.Linecast(from + Vector3.up * 1.2f, to + Vector3.up * 1f, out RaycastHit hit, GameLayers.TerrainMask, QueryTriggerInteraction.Ignore))
                return false;

            return hit.collider.GetComponentInParent<IPingTarget>() == null && hit.collider.GetComponentInParent<IDamageable>() == null
                && (!Party.HasPlayer || !hit.collider.transform.IsChildOf(Party.Player.Object.transform));
        }

        /// <summary>
        /// 회피 구역 안으로는 목적지를 잡지 않는다. 구역이 여러 개면 한 구역 밖으로 밀어낸 곳이 다른 구역 안일 수 있어서,
        /// 모든 구역 밖이 될 때까지 몇 번 반복하고, 그래도 안 되면 주변을 둘러봐 모든 구역 밖인 가장 가까운 곳을 고른다.
        /// </summary>
        private Vector3 OutsideAvoidZones(Vector3 destination)
        {
            for (int pass = 0; pass < 4; pass++)
            {
                bool moved = false;
                foreach (Ping ping in PingBoard.Active)
                {
                    if (!BlocksDestination(ping, destination))
                        continue;

                    Vector3 offset = destination - ping.Position;
                    offset.y = 0f;
                    if (offset.sqrMagnitude < 0.01f)
                        offset = transform.position - ping.Position;

                    destination = ping.Position + offset.normalized * (ping.Rule.AvoidRadius + 0.6f);
                    moved = true;
                }

                if (!moved)
                    return destination;
            }

            // 구역 사이에 끼었음: 12방향 × 3거리 중 모든 구역 밖이고 원래 목적지에 가장 가까운 곳
            Vector3 best = transform.position;
            float bestSqr = float.MaxValue;
            for (int ring = 1; ring <= 3; ring++)
            {
                for (int i = 0; i < 12; i++)
                {
                    float angle = i * Mathf.PI / 6f;
                    Vector3 candidate = destination + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (ring * 2f);
                    bool blocked = false;
                    foreach (Ping ping in PingBoard.Active)
                    {
                        if (BlocksDestination(ping, candidate))
                        {
                            blocked = true;
                            break;
                        }
                    }

                    float sqr = CombatRegistry.FlatSqr(candidate - destination);
                    if (!blocked && sqr < bestSqr)
                    {
                        bestSqr = sqr;
                        best = candidate;
                    }
                }
            }

            return best;
        }

        private bool BlocksDestination(Ping ping, Vector3 destination)
        {
            if (ping.Rule.AvoidRadius <= 0f || !RespondsTo(ping) || !InsideAvoid(ping, destination, 0.3f))
                return false;

            // 광전사는 공격하러 회피 구역(공격 금지 대상이 아닌)에 들어갈 수 있다
            return ping.Rule.ExcludeTarget || !_profile.EntersCrowd || _action != CompanionAction.Attack;
        }

        private void MoveTo(Vector3 destination, bool urgent = false)
        {
            _motor.MoveTo(OutsideAvoidZones(destination), urgent);
        }

        private void StopMoving()
        {
            _motor.Stop();
        }

        private Vector3 FollowPoint(Vector3 playerPos)
        {
            int index = Registered.IndexOf(this);
            Transform player = Party.HasPlayer ? Party.Player.Object.transform : transform;
            Vector3 side = player.right * (index % 2 == 0 ? -Data.FollowSideOffset : Data.FollowSideOffset);
            Vector3 back = _profile.IsRanged ? -player.forward * Data.FollowBackRanged : player.forward * Data.FollowFrontMelee;
            Vector3 desired = playerPos + side + back;
            if (TryAltarSpot(transform.position, playerPos, out Vector3 altarSpot))
                return altarSpot;
            return CombatRegistry.FlatSqr(transform.position - desired) < 1f ? transform.position : desired;
        }

        /// <summary>
        /// 자리 지키기(이동·방어 핑)에서 이 동료가 설 자리 (11/28). 핑 지점 하나를 둘 다 목적지로 삼으면 서로 밀어내며
        /// 끝없이 도착하려 해서, 동료 순서마다 핑 지점 둘레의 다른 자리(따라가기 좌우 간격만큼 떨어진 곳)를 준다.
        /// 방향은 월드 축 기준이라 플레이어가 움직여도 자리가 흔들리지 않는다. 자리에 거의 왔으면 그 자리에 선다.
        /// </summary>
        private Vector3 HoldSpot(Vector3 me)
        {
            int index = Mathf.Max(0, Registered.IndexOf(this));
            int count = Mathf.Max(2, Registered.Count);
            float angle = index * (360f / count) * Mathf.Deg2Rad;
            Vector3 spot = _holdPoint + new Vector3(-Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Data.FollowSideOffset;
            return CombatRegistry.FlatSqr(me - spot) < 1f ? me : spot;
        }

        /// <summary>
        /// 다친 동료가 갈 회복 제단 원 안 자리 (11/26). 켜진 제단이 동료와 플레이어 둘 다에게서 가까울 때만 (플레이어를 두고 멀리 가지 않게).
        /// 원 가운데(탁자)와 지금 서 있는 쪽 사이, 반지름의 절반쯤에 선다.
        /// </summary>
        private bool TryAltarSpot(Vector3 me, Vector3 playerPos, out Vector3 spot)
        {
            spot = me;
            IReadOnlyList<HealingAltar> altars = HealingAltar.Healing;
            float bestSqr = float.MaxValue;
            bool found = false;
            for (int i = 0; i < altars.Count; i++)
            {
                HealingAltar altar = altars[i];
                GimmickData data = altar != null ? altar.Data : null;
                if (data == null || _health.Ratio >= data.AltarCompanionHpRatio)
                    continue;

                Vector3 center = altar.transform.position;
                float rangeSqr = data.AltarCompanionSeekRange * data.AltarCompanionSeekRange;
                float sqr = CombatRegistry.FlatSqr(me - center);
                if (sqr > rangeSqr || CombatRegistry.FlatSqr(playerPos - center) > rangeSqr || sqr >= bestSqr)
                    continue;

                Vector3 away = me - center;
                away.y = 0f;
                float inner = data.AltarRadius * 0.5f;
                if (sqr <= inner * inner)
                    spot = me;   // 이미 원 안쪽이면 그 자리에 선다
                else
                    spot = center + (away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward) * inner;

                bestSqr = sqr;
                found = true;
            }

            return found;
        }

        private float PlayerDistance()
        {
            if (!Party.HasPlayer)
                return 0f;

            return Mathf.Sqrt(CombatRegistry.FlatSqr(Party.Player.Object.transform.position - transform.position));
        }

        /// <summary>
        /// 물러날 지점: 12방향으로 CompanionData.RetreatStep만큼 NavMesh 직선 이동을 시험해, 벽에 막히면 막힌 곳까지만 인정한다.
        /// 피할 중심(회피 핑, 위급하면 주변 적 무리)에서 안전 거리까지 가장 많이 멀어지는 방향을 고른다.
        /// 정면이 벽이면 벽을 따라 옆으로 빠지는 방향이 자연스럽게 뽑힌다.
        /// </summary>
        private Vector3 PickRetreatPoint(Vector3 me, Vector3 playerPos, out bool urgent)
        {
            urgent = false;
            bool fleeingPlayer = false;
            _fleeFrom.Clear();
            foreach (Ping ping in PingBoard.Active)
            {
                if (ping.Rule.AvoidRadius <= 0f || !RespondsTo(ping))
                    continue;

                _fleeFrom.Add((ping.Position, ping.Rule.AvoidRadius + Data.AvoidBuffer));
                if (InsideAvoid(ping, me, 0f))
                    urgent = true;

                if (ping.Kind == PingTargetKind.Self)
                    fleeingPlayer = true;
            }

            if (_fleeFrom.Count == 0 || _inDanger)
                _fleeFrom.Add((ThreatCentroid(me, Data.RetreatThreatRadius), Data.RetreatThreatRadius));

            Vector3 best = me;
            float bestScore = float.MinValue;
            for (int i = 0; i < 12; i++)
            {
                float angle = i * Mathf.PI / 6f;
                Vector3 want = me + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Data.RetreatStep;
                Vector3 reach = NavMesh.Raycast(me, want, out NavMeshHit hit, NavMesh.AllAreas) ? hit.position : want;
                if (CombatRegistry.FlatSqr(reach - me) < 0.8f * 0.8f)
                    continue;   // 바로 앞이 벽

                // 안전 거리까지 얼마나 멀어지나 (안전 거리 너머는 세지 않는다)
                float score = 0f;
                foreach ((Vector3 center, float safeRadius) in _fleeFrom)
                {
                    float before = Mathf.Min(Mathf.Sqrt(CombatRegistry.FlatSqr(me - center)), safeRadius);
                    float after = Mathf.Min(Mathf.Sqrt(CombatRegistry.FlatSqr(reach - center)), safeRadius);
                    score += after - before;
                }

                if (!fleeingPlayer)
                    score += 0.15f * (Mathf.Sqrt(CombatRegistry.FlatSqr(me - playerPos)) - Mathf.Sqrt(CombatRegistry.FlatSqr(reach - playerPos)));

                score -= CombatRegistry.Risk(reach, _health.Current, Data) * 1.5f;   // 다른 무리 쪽으로 도망치지 않게
                if (score > bestScore)
                {
                    bestScore = score;
                    best = reach;
                }
            }

            return best;
        }

        /// <summary>경고 영역 밖으로 나가는 지점. 가까운 쪽이 벽으로 막혀 있으면 반대쪽으로 나간다.</summary>
        private Vector3 PickDodgePoint(Vector3 me)
        {
            Vector3 escape = _dodgeZone.EscapeDirection(me);
            float distance = _dodgeZone.IsCircle ? _dodgeZone.Radius + Data.DodgeCircleMargin : _dodgeZone.HalfWidth + Data.DodgeLineMargin;
            Vector3 near = me + escape * distance;
            if (!NavMesh.Raycast(me, near, out NavMeshHit hit, NavMesh.AllAreas) || _dodgeZone.IsCircle)
                return near;

            Vector3 far = me - escape * (distance + Data.DodgeFarExtra);   // 반대쪽은 영역을 가로질러야 해서 조금 더 간다
            return _dodgeZone.Contains(hit.position, 0.3f) && !NavMesh.Raycast(me, far, out _, NavMesh.AllAreas) ? far : hit.position;
        }

        private ICompanionThreat NearestThreat(Vector3 position, float radius, bool skipAvoided = false)
        {
            if (!skipAvoided)
                return NearestThreatTo(position, radius);

            // 회피 핑으로 '공격 금지'된 대상(회피 → Brute)은 빼고 고른다
            ICompanionThreat best = null;
            float bestSqr = radius * radius;
            foreach (ICompanionThreat threat in CombatRegistry.Threats)
            {
                if (!CombatRegistry.IsNoticed(threat) || IsExcluded(threat))
                    continue;

                float sqr = CombatRegistry.FlatSqr(threat.PingTransform.position - position);
                if (sqr <= bestSqr)
                {
                    bestSqr = sqr;
                    best = threat;
                }
            }

            return best;
        }

        private bool IsExcluded(ICompanionThreat threat)
        {
            foreach (Ping ping in PingBoard.Active)
            {
                if (ping.Rule.ExcludeTarget && RespondsTo(ping) && ping.HasTarget && ping.Target == threat)
                    return true;
            }

            return false;
        }

        private static ICompanionThreat NearestThreatTo(Vector3 position, float radius)
        {
            ICompanionThreat best = null;
            float bestSqr = radius * radius;
            foreach (ICompanionThreat threat in CombatRegistry.Threats)
            {
                if (!CombatRegistry.IsNoticed(threat))
                    continue;

                float sqr = CombatRegistry.FlatSqr(threat.PingTransform.position - position);
                if (sqr <= bestSqr)
                {
                    bestSqr = sqr;
                    best = threat;
                }
            }

            return best;
        }

        private static Vector3 ThreatCentroid(Vector3 position, float radius)
        {
            Vector3 sum = Vector3.zero;
            int count = 0;
            foreach (ICompanionThreat threat in CombatRegistry.Threats)
            {
                if (!CombatRegistry.IsNoticed(threat) || CombatRegistry.FlatSqr(threat.PingTransform.position - position) > radius * radius)
                    continue;

                sum += threat.PingTransform.position;
                count++;
            }

            return count > 0 ? sum / count : position + Vector3.forward;
        }

        /// <summary>적이 사라질 때(풀 반환 포함) 부른다. 같은 적 오브젝트가 다시 나오면 처음 본 적처럼 다시 알린다.</summary>
        public static void Forget(ICompanionThreat threat)
        {
            AnnouncedThreats.Remove(threat);
        }

        public static void ResetStatics()
        {
            AnnouncedThreats.Clear();
            _lastReply = null;
        }
    }
}
