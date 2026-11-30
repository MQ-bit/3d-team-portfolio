using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Rogue: 빠른 특수 몬스터. 공격 슬롯을 쓰지 않는다 (EnemyData.UsesAttackSlot = false).
    /// 공격 각도 90°는 프리팹(Rogue Variant) 인스펙터 값이다.
    /// 접근(HJ14): ChaseState 대신 FlankState. 대상의 옆·뒤 지점으로 먼저 돌아간 뒤 다가가 공격한다.
    /// 덮치기(HJ15): 대상이 PounceMinRange~SpecialRange 사이이고, 옆·뒤로 돌아가는 중이 아니고, 대기시간이 끝났고, 대상이 무력화(넘어짐·붙잡힘) 상태가 아니고,
    /// 대상까지 NavMesh 직선이 열려 있으면 PounceState → 붙잡으면 GrabState, 빗나가거나 풀리면 RogueRecoverState.
    /// 대기시간이 끝났는데 최소 거리보다 가까우면 덮칠 수 있는 자리로 물러난 뒤 바로 덮친다 (11/16, 멀리서 덮치게).
    /// 물러날 자리는 대상 둘레 여러 방향에서 찾는다: 대상까지 PounceMinRange~PounceBackoffDistance, 직선이 트였고, 대상의 대놓고 정면이 아닌 곳 중
    /// 걸어갈 길이 짧은 곳 (11/25: 좁은 곳에서 일직선으로만 물러나면 벽에 막혀 덮치기가 계속 취소됐다).
    /// 은신 일격(11/25): 그런 자리가 없으면 숨은 채 다가가 기본 공격을 한 번 하고, 베는 순간 드러나며 대기시간을 다시 센다.
    /// 은신(11/21): 덮치기 대기시간이 끝나 있는 동안 숨는다(RogueStealthView). 그래서 숨은 채로 나타나 덮칠 거리까지 다가가고,
    /// 덮치기 경고가 시작되면 드러난다. 붙잡는 동안과 기본 공격 중에도 드러나 있다.
    /// 덮치기가 끝나면(빗나감·붙잡기 풀림) 대기시간 동안 드러난 채로 기본 공격을 하다가 다시 숨는다.
    /// 숨은 채로 맞으면 드러나고 대기시간을 처음부터 다시 센다 (들킨 덮치기는 취소). 은신 해제까지 따로 수치를 두지 않고 SpecialCooldown을 쓴다.
    /// 치고 빠지기(11/24): 기본 공격을 1~2번 한 뒤 빠져서 대상 둘레를 돌아 등 쪽으로 다시 파고든다(RogueSkirmishState).
    /// 등 뒤에서 때린 기본 공격은 피해 배율을 받는다(AttackDamageMultiplier). 구석이라 빠질 자리가 없으면 제자리에서 계속 때린다.
    /// 숨어 있는 동안 IConcealable.IsConcealed가 true라 대상을 골라 노리는 쪽(동료 AI, 유도 투사체)이 건너뛴다. 범위 공격에는 맞는다.
    /// </summary>
    public sealed class RogueBehaviour : EnemyBehaviour, IConcealable
    {
        [Header("구출 (동료가 잡혔을 때 플레이어 F)")]
        [Tooltip("플레이어가 F로 동료를 구출할 때 트는 발차기 클립 (Melee_Unarmed_Attack_Kick). 비우면 누르는 즉시 풀린다")]
        [SerializeField] private AnimationClip _rescueKickClip;
        [Tooltip("발차기 클립에서 발이 가장 멀리 뻗는 지점(0~1). 이 순간 동료가 풀린다. Melee_Unarmed_Attack_Kick은 0.48")]
        [SerializeField, Range(0f, 1f)] private float _rescueKickImpact = 0.48f;
        [Tooltip("11/29 (송재현): 광전사 궁극기(큰 몸, Rig_Large)일 때 트는 발차기 (Rig_Large_CombatMelee의 Melee_Unarmed_Kick). 큰 몸은 뼈대가 달라 보통 발차기가 먹지 않는다")]
        [SerializeField] private AnimationClip _rescueKickClipLarge;
        [Tooltip("구출(F 밀쳐내기)·맞아서 떼어 낼 때 바닥을 쓸고 나가는 바람 (VFX_RescueGust). 비우면 연출 없이 판정만 한다")]
        [SerializeField] private GameObject _rescueDustVfx;

        // 물러날 자리 후보: 대상 둘레 방향 수, 거리 단계 수 (탐색 해상도, 덮치기 대기시간마다 한 번)
        private const int BackoffDirectionCount = 16;
        private const int BackoffDistanceSteps = 3;
        // 덮치기 최소 거리 바로 위에서 멈추면 NavMesh 보정으로 최소 거리 아래가 될 수 있어 두는 여유 (판정 여유값)
        private const float BackoffRangeMargin = 0.3f;
        private const float BackoffSampleRadius = 1f;
        // 물러날 자리 점수 가중치 (AI 튜닝 상수): 덮칠 거리 1m = 걷기 1.2m, 정면 쪽→등 뒤 = 걷기 2m만큼 낫다고 본다
        private const float BackoffRangeWeight = 1.2f;
        private const float BackoffBehindWeight = 2f;

        private EnemyController _controller;
        // NavMeshPath는 네이티브 객체라 필드 초기화(생성자)에서 만들지 않고 처음 쓸 때 만든다
        private NavMeshPath _backoffPath;
        private readonly Vector3[] _cornerBuffer = new Vector3[32];
        // 은신 일격: 덮칠 자리가 없어 숨은 채 한 번 베기로 정했는지 / 그 공격을 하는 중인지 / 그때의 대상
        private bool _stealthStrikeReady;
        private bool _stealthStrikeActive;
        private GameObject _stealthStrikeTarget;
        private FlankState _flankState;
        // 이번에 파고들어 더 때릴 수 있는 횟수. 0이면 다음 공격 대신 빠진다
        private int _strikesLeft;
        private RogueStealthView _stealth;
        private RogueBackstabView _backstabView;
        private Health _health;
        private float _nextPounceTime;

        public AnimationClip RescueKickClip => _rescueKickClip;
        public float RescueKickImpact => _rescueKickImpact;
        public GameObject RescueDustVfx => _rescueDustVfx;
        public PounceState PounceState { get; private set; }
        public GrabState GrabState { get; private set; }
        public RogueRecoverState RecoverState { get; private set; }
        public RogueSkirmishState SkirmishState { get; private set; }

        /// <summary>붙잡고 있는 대상. 없으면 null. 동료 AI 쪽(ICompanionThreat.GrabbedTarget)이 읽을 자리.</summary>
        public GameObject GrabbedTarget => GrabState != null ? GrabState.Victim : null;

        protected override IEnemyState CreateChaseState(EnemyController controller)
        {
            _controller = controller;
            _flankState = new FlankState(controller);
            return _flankState;
        }

        protected override void BuildSpecialStates(EnemyController controller)
        {
            _controller = controller;
            // 착지 원 경고(HJ16)는 없어도 덮치기는 동작한다 (프리팹에 TelegraphView가 빠진 경우)
            PounceState = new PounceState(controller, this, GetComponent<TelegraphView>());
            GrabState = new GrabState(controller, this);
            RecoverState = new RogueRecoverState(controller);
            SkirmishState = new RogueSkirmishState(controller, this);
            _strikesLeft = RollStrikes();

            // 은신 연출이 없어도 동작은 같다 (프리팹에 RogueStealthView가 빠진 경우)
            _stealth = GetComponent<RogueStealthView>();
            if (_stealth != null)
                _stealth.Bind(controller.Anim.transform);
            // 등 뒤 공격 연출이 없어도 동작은 같다
            _backstabView = GetComponent<RogueBackstabView>();
            if (_backstabView != null)
                _backstabView.Bind(controller.Anim.transform);

            _health = controller.Health;
            Subscribe();
        }

        public override void ResetForReuse()
        {
            _nextPounceTime = 0f;
            _strikesLeft = RollStrikes();
            ClearStealthStrike();
        }

        /// <summary>
        /// 치고 빠지기: 정한 횟수만큼 때린 뒤에는 공격 대신 빠져서 대상 둘레를 돌아 등 쪽으로 다시 들어온다 (RogueSkirmishState).
        /// 물러날 자리가 없으면(구석) 제자리에서 계속 때린다.
        /// 숨어 있는 동안(덮치기 대기시간이 끝남)은 기본 공격을 하지 않는다: 덮치기가 우선이라, 옆·뒤를 잡을 때까지 숨은 채 돈다.
        /// 공격 상태에 들어가면 은신이 풀리므로, 막지 않으면 돌다가 공격 거리에 들어온 순간 드러나 칼을 휘두른다 (11/25).
        /// 대상이 넘어졌거나 붙잡혀 덮칠 수 없으면 숨어 있어도 때린다 (안 그러면 옆에 숨은 채 서 있기만 한다).
        /// 덮칠 자리가 없어 은신 일격으로 정했으면 숨은 채 한 번 벤다 (베는 순간 드러남, OnAttackStruck).
        /// </summary>
        public override IEnemyState PickAttackState()
        {
            _stealthStrikeActive = false;
            if (WantsStealth && !TargetSelector.IsIncapacitated(_controller.Target))
            {
                if (!IsStealthStrikeReady())
                    return null;

                _stealthStrikeActive = true;
                return AttackState;
            }

            EnemyData data = _controller.Data;
            if (_strikesLeft > 0)
            {
                _strikesLeft--;
                return AttackState;
            }

            if (SkirmishState != null && SkirmishState.Prepare(data.SkirmishRadius, data.BackstabAngle, data.SkirmishTimeout))
            {
                _strikesLeft = RollStrikes();
                return SkirmishState;
            }

            return AttackState;
        }

        /// <summary>등 뒤 공격: 지금 대상 정면 기준 EnemyData.BackstabAngle 밖에서 때리면 피해 배율(BackstabMultiplier).</summary>
        public override float AttackDamageMultiplier => IsBehindTarget() ? Mathf.Max(1f, _controller.Data.BackstabMultiplier) : 1f;

        // 등 뒤에서 예비 동작을 시작하면 칼이 반짝인다(파고들 때부터 빛나고 있었으면 이어 감).
        // 대상이 돌아봐 등 뒤가 아니면 경고를 끈다 (돌아보면 배율이 빠진다는 걸 보여 준다)
        public override void OnAttackWindup()
        {
            if (_backstabView == null)
                return;

            // 은신 중이면 켜지 않는다 (반짝임은 Update에서 바로 지워지지만 경고음이 숨은 위치를 알린다)
            if (IsBehindTarget() && !WantsStealth)
                _backstabView.StartGlint();
            else
                _backstabView.CancelWarning();
        }

        /// <summary>
        /// 치고 빠지기에서 등 쪽을 잡고 파고들기 시작할 때 RogueSkirmishState가 부른다.
        /// 잔상을 남기고 칼 반짝임(경고)을 이때부터 켠다 → 적중까지 약 0.6초 (예비 동작 0.25초만으로는 돌아볼 틈이 없다).
        /// </summary>
        public void OnDashInFromBehind()
        {
            if (_backstabView == null)
                return;

            _backstabView.StartDashTrail();
            if (!WantsStealth)
                _backstabView.StartGlint();
        }

        // 등 뒤 공격이 맞았으면 대상 등에 칼자국. 은신 일격이었으면 이 순간 드러나고 덮치기 대기시간을 다시 센다 (빗나가도)
        public override void OnAttackStruck(int hitCount)
        {
            if (_stealthStrikeActive)
                StartPounceCooldown();

            if (_backstabView == null)
                return;

            if (hitCount > 0 && IsBehindTarget())
                _backstabView.PlaySlash(_controller.Target.Object.transform.position, transform.position);
            else
                _backstabView.CancelWarning();
        }

        // 지금 대상의 정면 기준 EnemyData.BackstabAngle 밖(등 쪽)에 있는지
        private bool IsBehindTarget()
        {
            if (_controller == null || !_controller.HasTarget)
                return false;

            Transform target = _controller.Target.Object.transform;
            Vector3 forward = target.forward;
            forward.y = 0f;
            Vector3 toSelf = _controller.transform.position - target.position;
            toSelf.y = 0f;
            if (forward.sqrMagnitude < 0.0001f || toSelf.sqrMagnitude < 0.0001f)
                return false;

            return Vector3.Angle(forward, toSelf) >= _controller.Data.BackstabAngle;
        }

        // 이번에 파고들어 벨 횟수 (EnemyData.SkirmishStrikeRange). 범위가 0이면 치고 빠지지 않고 계속 벤다
        private int RollStrikes()
        {
            if (_controller == null)
                return int.MaxValue;

            Vector2Int range = _controller.Data.SkirmishStrikeRange;
            int max = Mathf.Max(range.x, range.y);
            if (max <= 0)
                return int.MaxValue;

            int min = Mathf.Max(1, Mathf.Min(range.x, range.y));
            return Random.Range(min, Mathf.Max(min, max) + 1);
        }

        public override IEnemyState PickSpecialState()
        {
            if (!IsPounceReady(out Vector3 offset))
                return null;

            // 옆·뒤로 돌아가는 중에는 대상의 옆·뒤(최소 측면 각도 밖)에 들어선 뒤에만 덮친다.
            // 덮치기 거리가 측면 거리보다 길어서, 막지 않으면 정면에서 바로 뛰어 버린다.
            // 숨은 지 오래됐으면(IsPounceOverdue) 대상이 계속 이쪽을 봐도 정면에서 뛴다 (11/27, 숨은 채 돌기만 하던 문제)
            bool overdue = IsPounceOverdue;
            if (!overdue && _flankState != null && _flankState.IsFlanking && !IsBesideOrBehind(_controller.Target.Object.transform, -offset))
                return null;

            // 너무 가까우면 뛸 거리가 없어 제자리에서 튀어 보이므로, 물러나서 거리를 벌린 뒤 덮친다.
            // 숨은 지 오래됐으면 또 물러나지 않고 숨은 채 벤다 (물러나기를 되풀이하며 덮치지 않던 문제)
            float distance = offset.magnitude;
            if (distance < _controller.Data.PounceMinRange)
            {
                if (!overdue)
                    return PrepareBackoff();

                _stealthStrikeReady = true;
                _stealthStrikeTarget = _controller.Target.Object;
                return null;
            }

            // 덮칠 거리가 다시 생겼으면 은신 일격 대신 덮친다
            ClearStealthStrike();
            return CanPounceFrom(offset) ? PounceState : null;
        }

        /// <summary>
        /// 물러나기(RogueRecoverState.PrepareBackoff)가 끝났을 때 부른다. 조건이 맞으면 덮치기 상태를,
        /// 아니면(벽·무력화·아직 가까움 등) null을 돌려주고 대기시간을 다시 센다 (물러나기를 반복하지 않게).
        /// </summary>
        public IEnemyState PickPounceAfterBackoff()
        {
            if (IsPounceReady(out Vector3 offset) && offset.magnitude >= _controller.Data.PounceMinRange && CanPounceFrom(offset))
                return PounceState;

            // 숨은 채 추격으로 돌아가 다시 기회를 본다 (11/27: 예전에는 대기시간을 다시 세서 덮치지 않고 드러났다).
            // 물러나기를 되풀이하지 않는 것은 IsPounceOverdue가 맡는다
            return null;
        }

        /// <summary>
        /// 물러나는 중에 부른다 (RogueRecoverState). 숨은 지 오래됐고 지금 자리에서 뛸 수 있으면 물러나기를 끝까지 하지 않고 덮친다.
        /// </summary>
        public IEnemyState PickPounceDuringBackoff()
        {
            if (IsPounceOverdue && IsPounceReady(out Vector3 offset) && CanPounceFrom(offset))
                return PounceState;
            return null;
        }

        // 덮치기 대기시간이 끝난 뒤(숨은 뒤) EnemyData.PounceForceSeconds가 지났는지. 0이면 늘 false
        private bool IsPounceOverdue
        {
            get
            {
                float force = _controller.Data.PounceForceSeconds;
                return force > 0f && Time.time >= _nextPounceTime + force;
            }
        }

        // 대상이 있고, 대기시간이 끝났고, 대상이 무력화(넘어짐·붙잡힘) 상태가 아닌지. offset = 나 → 대상 (수평)
        private bool IsPounceReady(out Vector3 offset)
        {
            offset = Vector3.zero;
            if (_controller == null || !_controller.HasTarget || Time.time < _nextPounceTime)
                return false;

            // 이미 넘어졌거나 붙잡힌 대상에게는 쓰지 않는다. 수신기가 없는 대상(JU12 전)은 확인하지 않는다
            if (TargetSelector.IsIncapacitated(_controller.Target))
                return false;

            offset = _controller.Target.Object.transform.position - _controller.transform.position;
            offset.y = 0f;
            return true;
        }

        // 덮치기 거리 안이고 대상까지 벽이 없는지
        private bool CanPounceFrom(Vector3 offset)
        {
            float sqrDistance = offset.sqrMagnitude;
            float minRange = _controller.Data.PounceMinRange;
            float range = _controller.Data.SpecialRange;
            if (sqrDistance < minRange * minRange || sqrDistance > range * range)
                return false;

            // 벽 너머 대상에게는 뛰지 않는다
            Vector3 from = _controller.transform.position;
            return !EnemyMotor.RaycastWall(from, from + offset, NavMesh.AllAreas, out _);
        }

        // 덮칠 수 있는 자리를 찾아 물러나기 상태를 준비한다. 자리가 없으면 은신 일격으로 정하고 null (추격이 다가가 숨은 채 벤다)
        private IEnemyState PrepareBackoff()
        {
            // 이미 은신 일격으로 정했으면 매 프레임 다시 찾지 않는다
            if (IsStealthStrikeReady())
                return null;

            if (TryFindBackoffPoint(out Vector3 point, out float pathLength))
            {
                RecoverState.PrepareBackoff(point, pathLength);
                return RecoverState;
            }

            _stealthStrikeReady = true;
            _stealthStrikeTarget = _controller.Target.Object;
            return null;
        }

        /// <summary>
        /// 대상 둘레(BackoffDirectionCount 방향 × BackoffDistanceSteps 거리)에서 덮치기 전에 물러날 자리를 찾는다.
        /// 조건: 걸을 수 있고, 대상까지 PounceMinRange(+여유)~PounceBackoffDistance, 대상까지 벽 없이 트였고,
        /// 대상 정면 EnemyData.PounceBackoffFrontAngle 안이 아니고, 걸어갈 길이 SpecialRange 이하.
        /// 점수(낮을수록 좋음) = 걸어갈 길이 − 덮칠 거리 × BackoffRangeWeight − 등 쪽 정도(0~1) × BackoffBehindWeight.
        /// 넓은 곳에서는 등 뒤 먼 자리(예전처럼 6m 안팎), 좁은 곳에서는 대상 옆을 돌아가지 않는 가까운 등 쪽 자리가 골라진다 (11/25 시험으로 맞춤).
        /// shortcut: 덮치기 대기시간마다(약 10초) 한 번, 경로 계산은 앞 조건을 통과한 후보만 한다 (최대 48개).
        /// </summary>
        private bool TryFindBackoffPoint(out Vector3 best, out float bestPathLength)
        {
            best = Vector3.zero;
            bestPathLength = 0f;
            EnemyData data = _controller.Data;
            Transform target = _controller.Target.Object.transform;
            Vector3 targetPosition = target.position;
            Vector3 self = _controller.transform.position;
            Vector3 forward = target.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.forward;
            forward.Normalize();

            float minRange = data.PounceMinRange + BackoffRangeMargin;
            float maxRange = Mathf.Clamp(data.PounceBackoffDistance, minRange, data.SpecialRange);
            float maxWalk = data.SpecialRange;
            float bestScore = float.MaxValue;
            bool found = false;
            _backoffPath ??= new NavMeshPath();

            for (int d = 0; d < BackoffDistanceSteps; d++)
            {
                float t = BackoffDistanceSteps > 1 ? d / (float)(BackoffDistanceSteps - 1) : 0f;
                float range = Mathf.Lerp(maxRange, minRange, t);
                for (int i = 0; i < BackoffDirectionCount; i++)
                {
                    Vector3 direction = Quaternion.AngleAxis(360f * i / BackoffDirectionCount, Vector3.up) * forward;
                    if (!NavMesh.SamplePosition(targetPosition + direction * range, out NavMeshHit hit, BackoffSampleRadius, NavMesh.AllAreas))
                        continue;

                    Vector3 point = hit.position;
                    Vector3 fromTarget = point - targetPosition;
                    fromTarget.y = 0f;
                    float distance = fromTarget.magnitude;
                    if (distance < minRange || distance > data.SpecialRange)
                        continue;

                    // 대놓고 정면에서는 뛰지 않는다 (보고 피하기 쉬움). 정면만 남으면 은신 일격
                    float angle = Vector3.Angle(forward, fromTarget);
                    if (angle < data.PounceBackoffFrontAngle)
                        continue;

                    // 그 자리에서 대상까지 벽이 없어야 덮칠 수 있다
                    if (EnemyMotor.RaycastWall(point, targetPosition, NavMesh.AllAreas, out _))
                        continue;

                    if (!NavMesh.CalculatePath(self, point, NavMesh.AllAreas, _backoffPath) || _backoffPath.status != NavMeshPathStatus.PathComplete)
                        continue;

                    float walk = PathLength(_backoffPath);
                    if (walk > maxWalk)
                        continue;

                    float score = walk - distance * BackoffRangeWeight - angle / 180f * BackoffBehindWeight;
                    if (score >= bestScore)
                        continue;

                    bestScore = score;
                    best = point;
                    bestPathLength = walk;
                    found = true;
                }
            }

            return found;
        }

        // 경로 길이. 꼭짓점이 버퍼보다 많으면(아주 꼬인 길) 버퍼만큼만 재므로 짧게 나올 수 있다 — 그만큼 멀면 SpecialRange를 넘어 어차피 걸러진다
        private float PathLength(NavMeshPath path)
        {
            int count = path.GetCornersNonAlloc(_cornerBuffer);
            float length = 0f;
            for (int i = 1; i < count; i++)
                length += Vector3.Distance(_cornerBuffer[i - 1], _cornerBuffer[i]);
            return length;
        }

        // 은신 일격으로 정해 두었고 대상이 그대로인지
        private bool IsStealthStrikeReady()
        {
            if (_stealthStrikeReady && (!_controller.HasTarget || _controller.Target.Object != _stealthStrikeTarget))
                ClearStealthStrike();
            return _stealthStrikeReady;
        }

        private void ClearStealthStrike()
        {
            _stealthStrikeReady = false;
            _stealthStrikeActive = false;
            _stealthStrikeTarget = null;
        }

        // 대상 정면 기준으로 내가 최소 측면 각도(FlankAngleRange 최소값) 밖에 있는지
        private bool IsBesideOrBehind(Transform target, Vector3 toSelf)
        {
            Vector3 forward = target.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f || toSelf.sqrMagnitude < 0.0001f)
                return true;

            Vector2 angles = _controller.Data.FlankAngleRange;
            return Vector3.Angle(forward, toSelf) >= Mathf.Min(angles.x, angles.y);
        }

        /// <summary>덮치기가 끝날 때(빗나감·끊김)와 붙잡기가 풀릴 때 부른다. 이때부터 SpecialCooldown을 센다.</summary>
        public void StartPounceCooldown()
        {
            ClearStealthStrike();
            _nextPounceTime = Time.time + Mathf.Max(0f, _controller.Data.SpecialCooldown);
        }

        // 지금 숨어 있어야 하는지: 살아 있고, 덮치기 대기시간이 끝났고, 덮치는 중(경고·도약)·붙잡는 중·기본 공격 중이 아님.
        // 붙잡기는 시간 제한이 없어(구출·연타로만 풀림) 붙잡는 동안 대기시간이 끝날 수 있으므로 따로 막는다.
        // 기본 공격 도중에 대기시간이 끝나면 휘두르는 도중에 사라지지 않게 공격이 끝난 뒤 숨는다.
        // 은신 일격은 숨은 채 휘두르고, 베는 순간(OnAttackStruck) 대기시간을 다시 세며 드러난다
        private bool WantsStealth
        {
            get
            {
                if (_controller == null || (_health != null && !_health.IsAlive) || Time.time < _nextPounceTime)
                    return false;

                IEnemyState state = _controller.CurrentState;
                if (state == AttackState)
                    return _stealthStrikeActive;
                return state != PounceState && state != GrabState;
            }
        }

        /// <summary>
        /// 동료 AI·유도 투사체가 노리지 못하는 상태인지 (IConcealable). 숨기 시작한 순간부터 드러나기 시작할 때까지 true.
        /// 은신 연출(RogueStealthView)이 없는 프리팹은 보이므로 숨지 않은 것으로 본다.
        /// </summary>
        public bool IsConcealed => _stealth != null && WantsStealth;

        private void Update()
        {
            if (_stealth != null)
                _stealth.SetCloaked(WantsStealth);

            // 등 뒤 경고는 파고들기(접근)와 공격 중에만 유지한다. 그사이 덮치기 대기시간이 끝나 숨거나 물러나거나(덮치기 준비)
            // 경직 등으로 다른 상태가 되면 바로 지운다 — 숨은 로그 위치를 드러내고, 오지 않을 베기를 경고하게 되므로 (11/24 확인)
            if (_backstabView != null && _backstabView.IsWarning && _controller != null)
            {
                IEnemyState state = _controller.CurrentState;
                if (WantsStealth || (state != _flankState && state != AttackState))
                    _backstabView.HideWarning();
            }
        }

        private void OnEnable()
        {
            if (_rescueKickClipLarge != null)
            {
                RescueKickPose.LargeKickClip = _rescueKickClipLarge;   // 모든 Rogue가 같은 클립을 쓴다
            }

            Subscribe();
        }

        // 상태 전환 없이 꺼질 때(씬 정리 등)도 붙잡은 대상을 놓고 구독을 푼다. 풀 반환은 상태의 Exit가 먼저 처리한다
        private void OnDisable()
        {
            GrabState?.Abort();
            if (_health != null)
            {
                _health.Damaged -= OnDamaged;
            }
        }

        // 컴포넌트 순서에 따라 OnEnable이 Build(EnemyController.Awake)보다 먼저 올 수 있다(그때는 _health가 없다).
        // 그래서 둘 다에서 부르고, 두 번 붙지 않게 먼저 뗀다
        private void Subscribe()
        {
            if (_health == null)
                return;

            _health.Damaged -= OnDamaged;
            _health.Damaged += OnDamaged;
        }

        // 숨은 채로 맞으면 드러난다: 대기시간을 다시 세면 WantsStealth가 false가 된다. 드러난 뒤에 맞는 것은 대기시간에 영향이 없다
        private void OnDamaged(DamageInfo info, DamageResult result)
        {
            if (result.Accepted && result.FinalAmount > 0f && WantsStealth)
                StartPounceCooldown();
        }

        // 뼈 조각(BoneScatter)과 사망 디졸브가 원래 재질을 복사·태우므로 페이드 없이 바로 되돌린다.
        // Health.Died 구독으로 하면 EnemyController가 먼저 사망 상태로 바꿔 뼈 조각이 은신 재질을 복사해 간다 (11/23 확인)
        public override void OnDying()
        {
            if (_stealth != null)
                _stealth.RevealInstantly();
            if (_backstabView != null)
                _backstabView.StopAll();
        }

        private void OnDrawGizmosSelected()
        {
            if (_controller == null)
                return;

            if (_controller.CurrentState == PounceState)
            {
                // 덮치기 착지 원: 조준 중 노랑, 고정 뒤 빨강
                Gizmos.color = PounceState.IsLocked ? Color.red : Color.yellow;
                Gizmos.DrawWireSphere(PounceState.Center, PounceState.CatchRadius);
                return;
            }

            if (_controller.CurrentState == SkirmishState)
            {
                // 치고 빠지기: 물러나거나 둘레를 도는 지점
                Gizmos.color = Color.magenta;
                Gizmos.DrawLine(transform.position + Vector3.up * 0.1f, SkirmishState.MovePoint + Vector3.up * 0.1f);
                Gizmos.DrawWireSphere(SkirmishState.MovePoint, 0.3f);
                return;
            }

            if (_controller.CurrentState != _flankState || !_flankState.IsFlanking)
                return;

            // 돌아가는 중인 측면 지점
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(transform.position + Vector3.up * 0.1f, _flankState.FlankPoint + Vector3.up * 0.1f);
            Gizmos.DrawWireSphere(_flankState.FlankPoint, 0.3f);
        }
    }
}
