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
    /// 대기시간이 끝났는데 최소 거리보다 가까우면 PounceBackoffDistance까지 물러난 뒤 바로 덮친다 (11/16, 멀리서 덮치게).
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

        [Header("치고 빠지기·뒤 공격 (11/24, 가안)")]
        [Tooltip("TODO(SO) 한 번 파고들어 기본 공격을 몇 번 한 뒤 빠지는지 (최소~최대, 무작위)")]
        [SerializeField] private Vector2Int _strikesPerRun = new Vector2Int(1, 2);
        [Tooltip("TODO(SO) 빠질 때 대상에게서 벗어나는 거리(m). 이 반지름으로 대상 둘레를 돈다")]
        [SerializeField, Min(0.5f)] private float _skirmishRadius = 3.5f;
        [Tooltip("TODO(SO) 둘레를 돌다가 등 쪽을 못 잡아도 파고드는 시간(초). 대상이 계속 돌아서는 경우")]
        [SerializeField, Min(0f)] private float _skirmishTimeout = 3f;
        [Tooltip("TODO(SO) 대상 정면 기준 이 각도(도) 밖이면 등 뒤로 본다. 둘레를 돌다 여기 들어서면 파고들고, 여기서 때리면 피해 배율")]
        [SerializeField, Range(90f, 179f)] private float _backstabAngle = 110f;
        [Tooltip("TODO(SO) 등 뒤에서 때린 기본 공격의 피해 배율")]
        [SerializeField, Min(1f)] private float _backstabMultiplier = 1.5f;

        private EnemyController _controller;
        private FlankState _flankState;
        // 이번에 파고들어 더 때릴 수 있는 횟수. 0이면 다음 공격 대신 빠진다
        private int _strikesLeft;
        private RogueStealthView _stealth;
        private RogueBackstabView _backstabView;
        private Health _health;
        private float _nextPounceTime;

        public AnimationClip RescueKickClip => _rescueKickClip;
        public float RescueKickImpact => _rescueKickImpact;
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
        }

        /// <summary>
        /// 치고 빠지기: 정한 횟수만큼 때린 뒤에는 공격 대신 빠져서 대상 둘레를 돌아 등 쪽으로 다시 들어온다 (RogueSkirmishState).
        /// 물러날 자리가 없으면(구석) 제자리에서 계속 때린다.
        /// </summary>
        public override IEnemyState PickAttackState()
        {
            if (_strikesLeft > 0)
            {
                _strikesLeft--;
                return AttackState;
            }

            if (SkirmishState != null && SkirmishState.Prepare(_skirmishRadius, _backstabAngle, _skirmishTimeout))
            {
                _strikesLeft = RollStrikes();
                return SkirmishState;
            }

            return AttackState;
        }

        /// <summary>등 뒤 공격: 지금 대상 정면 기준 _backstabAngle 밖에서 때리면 피해 배율.</summary>
        public override float AttackDamageMultiplier => IsBehindTarget() ? _backstabMultiplier : 1f;

        // 등 뒤에서 예비 동작을 시작하면 칼이 반짝인다(파고들 때부터 빛나고 있었으면 이어 감).
        // 대상이 돌아봐 등 뒤가 아니면 경고를 끈다 (돌아보면 배율이 빠진다는 걸 보여 준다)
        public override void OnAttackWindup()
        {
            if (_backstabView == null)
                return;

            if (IsBehindTarget())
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
            _backstabView.StartGlint();
        }

        // 등 뒤 공격이 맞았으면 대상 등에 칼자국
        public override void OnAttackStruck(int hitCount)
        {
            if (_backstabView == null)
                return;

            if (hitCount > 0 && IsBehindTarget())
                _backstabView.PlaySlash(_controller.Target.Object.transform.position, transform.position);
            else
                _backstabView.CancelWarning();
        }

        // 지금 대상의 정면 기준 _backstabAngle 밖(등 쪽)에 있는지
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

            return Vector3.Angle(forward, toSelf) >= _backstabAngle;
        }

        private int RollStrikes()
        {
            int min = Mathf.Max(1, Mathf.Min(_strikesPerRun.x, _strikesPerRun.y));
            int max = Mathf.Max(min, Mathf.Max(_strikesPerRun.x, _strikesPerRun.y));
            return Random.Range(min, max + 1);
        }

        public override IEnemyState PickSpecialState()
        {
            if (!IsPounceReady(out Vector3 offset))
                return null;

            // 옆·뒤로 돌아가는 중에는 대상의 옆·뒤(최소 측면 각도 밖)에 들어선 뒤에만 덮친다.
            // 덮치기 거리가 측면 거리보다 길어서, 막지 않으면 정면에서 바로 뛰어 버린다
            if (_flankState != null && _flankState.IsFlanking && !IsBesideOrBehind(_controller.Target.Object.transform, -offset))
                return null;

            // 너무 가까우면 뛸 거리가 없어 제자리에서 튀어 보이므로, 물러나서 거리를 벌린 뒤 덮친다
            float distance = offset.magnitude;
            if (distance < _controller.Data.PounceMinRange)
                return PrepareBackoff(distance);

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

            StartPounceCooldown();
            return null;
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

        // 물러날 거리를 정해 물러나기 상태를 준비한다. 물러날 필요가 없으면 null
        private IEnemyState PrepareBackoff(float distance)
        {
            EnemyData data = _controller.Data;
            float wanted = Mathf.Clamp(data.PounceBackoffDistance, data.PounceMinRange, data.SpecialRange);
            if (wanted <= distance)
                return null;

            RecoverState.PrepareBackoff(wanted - distance);
            return RecoverState;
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
            _nextPounceTime = Time.time + Mathf.Max(0f, _controller.Data.SpecialCooldown);
        }

        // 지금 숨어 있어야 하는지: 살아 있고, 덮치기 대기시간이 끝났고, 덮치는 중(경고·도약)·붙잡는 중·기본 공격 중이 아님.
        // 붙잡기는 시간 제한이 없어(구출·연타로만 풀림) 붙잡는 동안 대기시간이 끝날 수 있으므로 따로 막는다.
        // 기본 공격 도중에 대기시간이 끝나면 휘두르는 도중에 사라지지 않게 공격이 끝난 뒤 숨는다
        private bool WantsStealth
        {
            get
            {
                if (_controller == null || (_health != null && !_health.IsAlive) || Time.time < _nextPounceTime)
                    return false;

                IEnemyState state = _controller.CurrentState;
                return state != PounceState && state != GrabState && state != AttackState;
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
