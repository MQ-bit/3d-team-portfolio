using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 적 한 마리의 상태 전환, 대상 선택, 풀 생명주기(OnSpawned/OnDespawned). 이동·판정·연출은 다른 컴포넌트가 한다.
    /// 상태 인스턴스는 종류별 EnemyBehaviour가 만든다. 현재: Spawn → Chase ↔ Attack (Minion은 슬롯이 없으면 SlotWait),
    /// 체력 0 → Dead(BoneScatter가 있으면 뼈 조각으로 흩어짐) → 풀 반환.
    /// 경직(Stagger)은 지금 상태가 CanStagger일 때만 들어가고 끝나면 Chase로 간다. 끌어당김·밀어내기는 IDisplaceable로 받는다.
    /// 공격 슬롯(AttackSlotManager)은 EnemyData.UsesAttackSlot인 종류만 쓰고, 여기서 갖고 반납한다.
    /// </summary>
    [RequireComponent(typeof(Health), typeof(EnemyMotor))]
    public class EnemyController : MonoBehaviour, IDisplaceable, IStatusFilter
    {
        private static readonly StatusType[] AllStatusTypes = (StatusType[])Enum.GetValues(typeof(StatusType));

        [SerializeField] private EnemyData _data;
        [SerializeField] private EnemyAnimator _anim;

        private readonly EnemyStateMachine _fsm = new EnemyStateMachine();
        private readonly TargetSelector _targets = new TargetSelector();
        private Health _health;
        private EnemyMotor _motor;
        private EnemyBehaviour _behaviour;
        private BoneScatter _scatter;
        private IStatusReceiver _status;
        private readonly List<Collider> _colliders = new List<Collider>();
        private GameObject _slotTarget;
        private int _slotIndex = -1;
        // 공격 토큰을 받은 대상 (기본 공격 중일 때만, 슬롯 쓰는 종류만). null이면 없음
        private GameObject _tokenTarget;
        private Vector3 _deathPushDirection;
        // 끌림·밀림·넘어짐 때 몸을 돌리는 시간(연출). 한 프레임에 돌리면 순간 회전이 보인다
        private const float ReactionTurnSeconds = 0.1f;
        private Quaternion _turnFacing;
        private float _turnSpeed;
        private EnemyHaste _haste;

        public EnemyType Type => _data.EnemyType;

        /// <summary>이번에 나올 때 왼손잡이(모델 좌우 반전)로 나왔는지 (EnemyData.LeftHandedChance).</summary>
        public bool IsLeftHanded { get; private set; }

        // 모델(EnemyAnimator가 붙은 오브젝트)의 원래 크기. 왼손잡이는 x만 뒤집는다
        private Vector3 _modelScale;
        private bool _hasModelScale;

        /// <summary>
        /// 이 거리 안이면 공격을 시작한다 (ChaseState·SlotWaitState): 공격 거리 + 달려드는 거리.
        /// 미니언은 공격 거리 밖에서 시작하면 돌진 공격, 안이면 짧은 공격이 된다 (AttackState).
        /// </summary>
        public float AttackStartRange => _data.AttackRange + _data.AttackLungeDistance;
        public EnemyData Data => _data;
        public Health Health => _health;
        public EnemyMotor Motor => _motor;
        public EnemyAnimator Anim => _anim;
        /// <summary>사망 때 뼈 조각으로 흩어지는 연출. 없으면 null (사망 애니메이션을 쓴다).</summary>
        public BoneScatter Scatter => _scatter;
        /// <summary>
        /// 사망 연출이 밀려날 수평 방향(단위 벡터). 마지막으로 받은 피해의 공격자 → 나 방향이고,
        /// 이번 생에 피해 정보가 없으면(Kill 등) 뒤쪽이다.
        /// </summary>
        public Vector3 DeathPushDirection => _deathPushDirection.sqrMagnitude > 0.0001f ? _deathPushDirection : -transform.forward;
        public EnemyBehaviour Behaviour => _behaviour;
        public IEnemyState CurrentState => _fsm.Current;
        /// <summary>DeadState가 사망 연출을 끝내면 올린다. 풀(EnemyPool)이 구독해 이 적을 회수한다. 구독자가 없으면 그냥 끈다.</summary>
        public event Action<EnemyController> ReturnRequested;
        public IEnemyState SpawnState => _behaviour.SpawnState;
        public IEnemyState ChaseState => _behaviour.ChaseState;
        public IEnemyState AttackState => _behaviour.AttackState;
        public IEnemyState DeadState => _behaviour.DeadState;
        public IEnemyState StaggerState => _behaviour.StaggerState;
        public bool HasTarget => _targets.HasCurrent;
        /// <summary>HasTarget이 false면 default(Object가 null)다.</summary>
        public PartyMember Target => _targets.Current;
        /// <summary>공격 슬롯을 쓰는 종류인지 (EnemyData.UsesAttackSlot, Minion만).</summary>
        public bool UsesAttackSlot => _data.UsesAttackSlot;
        /// <summary>지금 대상의 공격 슬롯을 갖고 있는지.</summary>
        public bool HasSlot => _slotIndex >= 0;
        /// <summary>화면 밖 정리용: 멀리 화면 밖에 있던 누적 시간(초). SpawnDirector가 쓰고, 스폰 때 0으로 돌린다.</summary>
        public float OffscreenSeconds { get; set; }

        /// <summary>멀리서 다가올 때 대상 옆으로 비트는 성향 -1(왼쪽)~1(오른쪽). 나올 때마다 새로 정한다 (ChaseState, 11/25).</summary>
        public float ApproachSide { get; private set; }

        // 스폰 직후 아직 대상을 알아채기 전인지 (SpawnDirector가 BeginApproach로 켠다. 디버그 스포너 등으로 나온 적은 처음부터 알아챈 상태)
        private bool _approaching;
        private float _approachUntil;

        /// <summary>스폰 직후 아직 대상을 알아채기 전이라 천천히 다가오는 중인지.</summary>
        public bool IsApproaching => _approaching;
        /// <summary>가진 슬롯의 월드 위치. HasSlot일 때만 쓴다.</summary>
        public Vector3 SlotPosition => AttackSlotManager.GetSlotPosition(_slotTarget, _slotIndex);
        /// <summary>가속 버프(마법사). 걸려 있지 않으면 배율 1.</summary>
        public EnemyHaste Haste => _haste;
        /// <summary>이 적을 만든 풀. 주변 아군은 Pool.Active를 돈다(마법사 버프). 풀 없이 만든 적(테스트 소환)은 null.</summary>
        public EnemyPool Pool { get; internal set; }

        private void Awake()
        {
            // 몸 콜라이더는 루트에 있다 (Brute·Rogue 루트는 모델 중첩 프리팹이라 프리팹 대신 여기서 정한다)
            gameObject.layer = GameLayers.Enemy;
            _health = GetComponent<Health>();
            _motor = GetComponent<EnemyMotor>();
            _behaviour = GetComponent<EnemyBehaviour>();
            _scatter = GetComponent<BoneScatter>();
            _status = GetComponent<IStatusReceiver>();      // StatusReceiver (Minion 프리팹, Brute·Rogue는 Variant로 함께)
            // 프리팹에서 켜져 있던 콜라이더만 사망·스폰 때 껐다 켠다 (일부러 꺼 둔 무기 판정 등은 건드리지 않는다)
            foreach (Collider target in GetComponentsInChildren<Collider>(true))
            {
                if (target.enabled)
                    _colliders.Add(target);
            }

            // 인스펙터에서 안 넣었으면 모델(자식)에서 찾아본다
            if (_anim == null)
                _anim = GetComponentInChildren<EnemyAnimator>(true);
            if (_anim == null)
                Debug.LogError($"[EnemyController] {name}: EnemyAnimator가 없습니다.", this);
            // 상태들이 만들 때 EnemyData를, 실행 중에 EnemyAnimator를 쓰므로 셋 다 있어야 한다
            if (_data == null)
                Debug.LogError($"[EnemyController] {name}: EnemyData가 비어 있습니다.", this);
            if (_behaviour == null)
                Debug.LogError($"[EnemyController] {name}: EnemyBehaviour(MinionBehaviour 등)가 없습니다.", this);
            if (_data == null || _behaviour == null || _anim == null)
            {
                enabled = false;
                return;
            }

            _haste = new EnemyHaste(transform, _anim.transform);
            // 상태 인스턴스는 여기서 한 번만 만든다 (전환마다 new 하면 GC가 쌓인다)
            _behaviour.Build(this);
        }

        private void OnEnable()
        {
            _health.Died += OnDied;
            _health.Damaged += OnDamaged;
        }

        private void OnDisable()
        {
            _health.Died -= OnDied;
            _health.Damaged -= OnDamaged;
            ReleaseSlot();
        }

        private void Update()
        {
            // 전술 휠(timeScale 0.3)이 자동 반영되도록 unscaled를 쓰지 않는다
            float deltaTime = Time.deltaTime;
            TickTurn(deltaTime);
            // 죽은 뒤에는 대상을 다시 고르지 않고 사망 연출만 진행한다
            if (_health.IsAlive)
            {
                _targets.Tick(transform.position, deltaTime, _behaviour.AvoidsIncapacitatedTargets,
                              _data.RetargetInterval, _data.RetargetSwitchMargin, _data.PreferIncapacitatedRange);
                // 대상이 바뀌거나 사라지면 이전 대상의 슬롯을 돌려준다
                if (HasSlot && (!_targets.HasCurrent || _targets.Current.Object != _slotTarget))
                    ReleaseSlot();
                _haste.Tick(deltaTime);
                _motor.HasteMultiplier = _haste.MoveSpeedMultiplier;
                TickApproach();
            }

            _fsm.Tick(deltaTime);
        }

        /// <summary>EnemyPool이 활성화 직후 부른다.</summary>
        public void OnSpawned(Vector3 position, float hpScale)
        {
            if (_behaviour == null || _data == null || _anim == null)
                return;

            // Awake 순서에 흔들리지 않도록 모든 Awake가 끝난 뒤 매번 넣는다
            _motor.SetBaseSpeed(_data.MoveSpeed);
            _motor.Warp(position);
            _anim.ResetForReuse();
            if (_scatter != null)
                _scatter.ResetForReuse();
            _deathPushDirection = Vector3.zero;
            _turnSpeed = 0f;
            SetCollidersEnabled(true);
            _health.Init(_data.MaxHp * hpScale);
            ClearAllStatus();
            _haste.Clear();
            _targets.Clear();
            OffscreenSeconds = 0f;
            ApproachSide = UnityEngine.Random.Range(-1f, 1f);
            _approaching = false;
            ApplyHandedness();
            _fsm.Change(SpawnState);
        }

        /// <summary>EnemyPool이 비활성화 직전에 부른다.</summary>
        public void OnDespawned()
        {
            // Awake에서 설정이 빠져 꺼진 적은 상태가 없다 (OnSpawned와 같은 검사)
            if (_behaviour == null || _data == null || _anim == null)
                return;

            _fsm.Clear();
            ReleaseSlot();
            ReturnAttackToken();
            _targets.Clear();
            _behaviour.ResetForReuse();
            if (_scatter != null)
                _scatter.ResetForReuse();
            ClearAllStatus();
            _haste.Clear();
        }

        /// <summary>
        /// 가속 버프를 건다 (마법사). 죽었으면 무시. 겹치지 않고 큰 배율·긴 시간으로 갱신한다.
        /// 보이는 연출은 혼령이 도착할 때 Haste.ShowPossession으로 따로 켠다.
        /// </summary>
        public void ApplyHaste(float attackSpeedBonus, float moveSpeedBonus, float seconds)
        {
            if (!_health.IsAlive)
                return;

            _haste.Apply(attackSpeedBonus, moveSpeedBonus, seconds);
            _motor.HasteMultiplier = _haste.MoveSpeedMultiplier;
        }

        public void ChangeState(IEnemyState next)
        {
            _fsm.Change(next);
        }

        /// <summary>
        /// 지금 대상의 빈 슬롯을 받는다. 이미 있으면 true. 슬롯을 안 쓰는 종류, 대상 없음, 슬롯이 다 찼으면 false.
        /// </summary>
        public bool TryAcquireSlot()
        {
            if (!_data.UsesAttackSlot || !_targets.HasCurrent)
                return false;
            if (HasSlot)
                return true;

            GameObject target = _targets.Current.Object;
            if (!AttackSlotManager.TryAcquire(this, target, out int index))
                return false;

            _slotTarget = target;
            _slotIndex = index;
            return true;
        }

        /// <summary>
        /// 기본 공격을 시작한다 (ChaseState·SlotWaitState). 어떤 공격 상태로 갈지는 종류별 Behaviour가 정한다.
        /// 슬롯 쓰는 종류의 기본 공격(AttackState)은 공격 토큰이 있어야 시작한다 (대상마다 동시 공격 수 제한, 11/25).
        /// 토큰은 AttackState.Exit에서 돌려준다. 공격 상태가 없거나 토큰이 없으면 false (상태를 바꾸지 않는다).
        /// </summary>
        public bool TryStartAttack()
        {
            // null이면 상태 머신이 비어 멈춰 버리므로, 그때는 전환하지 않는다
            IEnemyState attack = _behaviour.PickAttackState();
            if (attack == null)
                return false;
            if (_data.UsesAttackSlot && attack == _behaviour.AttackState && !TryTakeAttackToken())
                return false;

            _fsm.Change(attack);
            return true;
        }

        /// <summary>AttackState가 끝날 때 부른다. 받은 공격 토큰이 없으면 아무것도 안 한다.</summary>
        public void ReturnAttackToken()
        {
            if (_tokenTarget == null)
                return;

            AttackSlotManager.ReturnAttackToken(_tokenTarget);
            _tokenTarget = null;
        }

        private bool TryTakeAttackToken()
        {
            if (_tokenTarget != null)
                return true;
            if (!_targets.HasCurrent)
                return false;

            GameObject target = _targets.Current.Object;
            if (!AttackSlotManager.TryTakeAttackToken(target, out bool counted))
                return false;

            if (counted)
                _tokenTarget = target;
            return true;
        }

        /// <summary>슬롯을 돌려준다. 없으면 아무것도 안 한다. 경직이 길거나 끌려갈 때(HJ09)도 부른다.</summary>
        public void ReleaseSlot()
        {
            if (!HasSlot)
                return;

            AttackSlotManager.Release(this, _slotTarget, _slotIndex);
            _slotTarget = null;
            _slotIndex = -1;
        }

        /// <summary>
        /// 넘어뜨린다: 쓰러지고 lieSeconds 동안 누워 있다가 일어나 Chase로 간다. 그동안 경직·끌림을 받지 않는다.
        /// 경직이 들어갈 수 있는 상태(CanStagger)에서만 넘어진다 (등장·사망·돌진·공격 판정 뒤에는 무시).
        /// 넘어짐 모션은 뒤로 넘어지므로, sourcePosition(넘어뜨린 쪽) 을 바라보게 돌려 그 반대쪽으로 눕는다.
        /// 스킬이 상태 수신기에 넘어짐(시간 있음)을 걸면 Filter가 이걸 부른다 (적은 넘어짐을 받지 않는다는 기획에서 바뀐 부분).
        /// </summary>
        public void Knockdown(float lieSeconds, Vector3 sourcePosition)
        {
            if (_data.KnockdownImmune || !_health.IsAlive || _fsm.Current == null || !_fsm.Current.CanStagger)
                return;

            Vector3 toSource = sourcePosition - transform.position;
            toSource.y = 0f;
            if (toSource.sqrMagnitude > 0.0001f)
                StartTurn(Quaternion.LookRotation(toSource));

            // 누워 있는 동안 자리를 비우므로 공격 슬롯을 내놓는다
            ReleaseSlot();
            KnockdownState knockdown = _behaviour.KnockdownState;
            knockdown.Prepare(lieSeconds);
            _fsm.Change(knockdown);
        }

        /// <summary>
        /// 내가 나에게 거는 경직 (끌림·밀림 동안 공격하지 않게 묶어 두기). 내성을 적용하지 않는다.
        /// </summary>
        public void Stagger(float seconds)
        {
            Stagger(seconds, gameObject, DamageKind.Basic);
        }

        /// <summary>
        /// 경직을 건다 (EnemyHitReaction의 일반·연계 경직, 내가 나에게 거는 경직).
        /// 상태 수신기가 있으면 수신기에 걸고, 받을지·내성·상태 전환은 Filter가 한다 (스킬이 수신기에 직접 거는 경직과 같은 길).
        /// 수신기가 없으면 같은 규칙으로 바로 전환한다.
        /// </summary>
        public void Stagger(float seconds, GameObject source, DamageKind kind)
        {
            if (seconds <= 0f)
                return;

            if (_status != null)
            {
                _status.Apply(new StatusEffect(StatusType.Stagger, seconds, 0f, source, null, kind));
                return;
            }

            if (TryResolveStagger(source, kind, ref seconds))
                EnterStagger(seconds);
        }

        /// <summary>
        /// 상태 수신기가 받기 전에 묻는다 (IStatusFilter, 설계서 5-3).
        /// 경직: 지금 끊길 수 있는 상태(CanStagger)일 때만 받고, 다른 쪽이 건 경직은 EnemyData 내성(SourceKind)을 곱한다.
        /// 받으면 여기서 바로 경직 상태로 넘어가거나 늘린다. 수신기는 이미 경직 중일 때 다시 걸려도 StatusChanged를 보내지 않으므로
        /// 이벤트 대신 여기서 처리해야 연장을 놓치지 않는다.
        /// 넘어짐: 시간이 정해진 것만 받는다 (0 = 풀릴 때까지는 적에게 의미가 없다). 넘어짐 면역(EnemyData.KnockdownImmune)이면 거부. 받으면 넘어짐 상태로 간다.
        /// 붙잡힘: 적은 붙잡히지 않는다. 둔화·표식: 그대로 받는다 (둔화는 EnemyMotor가 MoveSpeedMultiplier로 읽는다).
        /// </summary>
        public bool Filter(in StatusEffect effect, ref float duration)
        {
            switch (effect.Type)
            {
                case StatusType.Stagger:
                    if (!TryResolveStagger(effect.Source, effect.SourceKind, ref duration))
                        return false;
                    EnterStagger(duration);
                    return true;

                case StatusType.Knockdown:
                    // 넘어짐 면역(Brute)이거나 시간이 없거나(0 = 풀릴 때까지) 지금 끊길 수 없으면 받지 않는다
                    if (_data.KnockdownImmune || effect.Duration <= 0f || !_health.IsAlive || _fsm.Current == null || !_fsm.Current.CanStagger)
                        return false;
                    Knockdown(duration, effect.Source != null ? effect.Source.transform.position : transform.position);
                    return true;

                case StatusType.Grabbed:
                    return false;

                default:
                    return true;
            }
        }

        // 경직을 받을 수 있는지, 받으면 몇 초인지. 죽었거나 지금 상태가 끊길 수 없으면(등장·공격 판정 뒤 등) false.
        // 내가 나에게 건 경직이 아니면 내성을 곱한다 (Brute 기본 공격 내성 1 = 경직 없음)
        private bool TryResolveStagger(GameObject source, DamageKind kind, ref float seconds)
        {
            if (!_health.IsAlive || _fsm.Current == null || !_fsm.Current.CanStagger)
                return false;

            if (source != gameObject)
                seconds *= 1f - _data.GetStaggerResistance(kind);
            return seconds > 0f;
        }

        // 경직 상태로 넘어간다. 이미 경직 중이면 긴 쪽으로 늘리고 피격 모션을 다시 보인다
        private void EnterStagger(float seconds)
        {
            StaggerState stagger = _behaviour.StaggerState;
            if (_fsm.Current == stagger)
            {
                stagger.Extend(seconds);
                return;
            }

            stagger.Prepare(seconds);
            _fsm.Change(stagger);
        }

        /// <summary>종류를 모르는 끌림·밀림. 모션은 이동 방향으로 짐작하고, 면역은 둘 중 하나라도 true면 무시한다.</summary>
        public void Displace(Vector3 direction, float distance, float duration)
        {
            Displace(direction, distance, duration, DisplaceKind.Unknown);
        }

        /// <summary>
        /// 끌어당김(심판의 폭풍·블랙홀)·밀어내기(충격파·돌진). Pull은 PullImmune, Push는 KnockbackImmune이면 무시하고,
        /// Unknown은 둘 중 하나라도 true면 무시한다. 지금 상태가 CanDisplace가 아니면(등장·사망) 무시한다.
        /// </summary>
        public void Displace(Vector3 direction, float distance, float duration, DisplaceKind kind)
        {
            if (!_health.IsAlive || _fsm.Current == null || !_fsm.Current.CanDisplace)
                return;
            if (IsDisplaceImmune(kind))
                return;

            // 끌려가면 자리가 바뀌므로 공격 슬롯을 내놓는다
            ReleaseSlot();
            _motor.Displace(direction, distance, duration);
            // 끌려가는 동안 공격하지 않게 그 시간만큼 경직시킨다. 판정이 나간 공격(CanStagger false)은 마저 끝난다
            Stagger(duration);

            // 경직에 들어갔으면 피격 모션 대신 끌림·밀림 모션을 보인다. 공격을 마저 하는 중이면 공격 모션을 그대로 둔다
            if (_fsm.Current != _behaviour.StaggerState)
                return;

            // 자세가 풀리는 시간(이동 + 추스르기)까지 경직을 늘려 그동안 걷지 않게 한다
            float motionSeconds = PlayDisplacedMotion(direction, duration, kind);
            if (motionSeconds > duration)
                Stagger(motionSeconds);
        }

        private bool IsDisplaceImmune(DisplaceKind kind)
        {
            return kind switch
            {
                DisplaceKind.Pull => _data.PullImmune,
                DisplaceKind.Push => _data.KnockbackImmune,
                _ => _data.PullImmune || _data.KnockbackImmune,
            };
        }

        // Pull이면 끌림(이동 방향으로 휩쓸림), Push면 밀림(뒤로 튕김). Unknown이면 이동 방향이 몸 앞쪽일 때 끌림으로 짐작한다.
        // 끌림은 이동 방향을, 밀림은 그 반대를 보도록 ReactionTurnSeconds 동안 몸을 돌린다. 돌려주는 값 = 모션 시간
        private float PlayDisplacedMotion(Vector3 direction, float duration, DisplaceKind kind)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f || duration <= 0f)
                return 0f;

            direction.Normalize();
            bool forward = kind switch
            {
                DisplaceKind.Pull => true,
                DisplaceKind.Push => false,
                _ => Vector3.Dot(direction, transform.forward) >= 0f,
            };
            StartTurn(Quaternion.LookRotation(forward ? direction : -direction));
            return _anim.PlayDisplaced(forward, duration);
        }

        // 나올 때마다 왼손잡이를 다시 뽑는다 (풀에서 다시 쓰이므로). 모델만 좌우로 뒤집어 무기 손과 휘두르는 방향이 반대가 된다.
        // 판정(부채꼴)은 좌우 대칭이라 그대로다 (11/26 송재현)
        private void ApplyHandedness()
        {
            Transform model = _anim.transform;
            if (model == transform)
                return;   // 모델이 루트에 붙어 있으면 뒤집지 않는다 (에이전트·충돌체까지 뒤집히므로)

            if (!_hasModelScale)
            {
                _modelScale = model.localScale;
                _hasModelScale = true;
            }

            IsLeftHanded = _data.LeftHandedChance > 0f && UnityEngine.Random.value < _data.LeftHandedChance;
            Vector3 scale = _modelScale;
            scale.x = IsLeftHanded ? -Mathf.Abs(scale.x) : Mathf.Abs(scale.x);
            model.localScale = scale;
        }

        // ReactionTurnSeconds 동안 facing 쪽으로 몸을 돌린다 (Update의 TickTurn이 진행)
        private void StartTurn(Quaternion facing)
        {
            _turnFacing = facing;
            _turnSpeed = Quaternion.Angle(transform.rotation, facing) / ReactionTurnSeconds;
        }

        private void TickTurn(float deltaTime)
        {
            if (_turnSpeed <= 0f)
                return;

            transform.rotation = Quaternion.RotateTowards(transform.rotation, _turnFacing, _turnSpeed * deltaTime);
            if (Quaternion.Angle(transform.rotation, _turnFacing) < 0.1f)
                _turnSpeed = 0f;
        }

        /// <summary>DeadState가 사망 연출이 끝나면 부른다.</summary>
        public void ReturnToPool()
        {
            if (ReturnRequested != null)
            {
                ReturnRequested(this);
                return;
            }

            // 씬에 직접 놓은 적(테스트용)은 돌아갈 풀이 없어 끄기만 한다
            OnDespawned();
            gameObject.SetActive(false);
        }

        public void SetCollidersEnabled(bool isEnabled)
        {
            foreach (Collider target in _colliders)
            {
                target.enabled = isEnabled;
            }
        }

        /// <summary>
        /// 스폰 직후 부른다 (SpawnDirector). 대상을 알아채기 전까지 speedMultiplier로 천천히 다가온다.
        /// 대상이 EnemyData.DetectRange 안에 들어오거나, 맞거나, maxSeconds(등장 시간 뒤부터)가 지나면 알아채고 평소 속도가 된다.
        /// </summary>
        public void BeginApproach(float speedMultiplier, float maxSeconds)
        {
            if (speedMultiplier >= 1f || maxSeconds <= 0f)
                return;

            _approaching = true;
            _approachUntil = Time.time + _data.SpawnSeconds + maxSeconds;
            _motor.ApproachMultiplier = Mathf.Clamp(speedMultiplier, 0.1f, 1f);
        }

        private void TickApproach()
        {
            if (!_approaching)
                return;

            if (Time.time >= _approachUntil)
            {
                EndApproach();
                return;
            }

            if (!_targets.HasCurrent)
                return;

            Vector3 offset = _targets.Current.Object.transform.position - transform.position;
            offset.y = 0f;
            float range = _data.DetectRange;
            if (offset.sqrMagnitude <= range * range)
                EndApproach();
        }

        private void EndApproach()
        {
            _approaching = false;
            _motor.ApproachMultiplier = 1f;
        }

        // 사망 연출 방향용으로 마지막 피격 방향만 기억한다. Died보다 먼저 온다 (Health 규칙). 맞으면 바로 알아챈다
        private void OnDamaged(DamageInfo info, DamageResult result)
        {
            if (_approaching)
                EndApproach();

            Vector3 from = info.Attacker != null ? info.Attacker.transform.position : info.HitPoint;
            Vector3 direction = transform.position - from;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.0001f)
                _deathPushDirection = direction.normalized;
        }

        // Health가 목숨당 한 번만 부른다. 처치 수는 풀 반환이 아니라 이 시점에 센다
        private void OnDied()
        {
            // 죽으면 버프와 빙의 연출을 바로 거둔다
            _haste.Clear();
            _motor.HasteMultiplier = 1f;
            // 뼈 흩어짐이 몸 재질을 복사하기 전에 종류별 연출을 원래대로 돌린다 (Rogue 은신)
            _behaviour.OnDying();
            // 상태를 먼저 바꾼다. 처치 이벤트 구독자(다른 팀원 코드)가 예외를 던져도 이 적의 사망 처리는 끝난다
            _fsm.Change(DeadState);
            // 쓰러져 있는 1초 동안 자리를 막지 않게 바로 돌려준다
            ReleaseSlot();
            // 경험치 뼛조각(JH23-1). 씬에 ExperienceDrops가 없거나 표에 없는 종류면 아무것도 떨어지지 않는다.
            // 처치 이벤트 구독자가 예외를 던져도 떨어지도록 이벤트보다 먼저 부른다
            ExperienceDrops.Drop(_data.EnemyType, transform.position);
            GameEvents.RaiseEnemyKilled(_data.EnemyType);
        }

        // 공통 IStatusReceiver에 ClearAll이 없어 종류마다 지운다 (sourceSkill null = 그 종류 전체).
        // 상태 종류가 추가돼도 빠지지 않게 enum 전체를 돈다.
        private void ClearAllStatus()
        {
            if (_status == null)
                return;

            foreach (StatusType type in AllStatusTypes)
            {
                _status.Remove(type);
            }
        }
    }
}