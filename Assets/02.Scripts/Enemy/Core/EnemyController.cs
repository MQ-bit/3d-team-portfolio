using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 적 한 마리의 상태 전환, 대상 선택, 풀 생명주기(OnSpawned/OnDespawned). 이동·판정·연출은 다른 컴포넌트가 한다.
    /// 상태 인스턴스는 종류별 EnemyBehaviour가 만든다. 현재: Spawn → Chase ↔ Attack, 체력 0 → Dead → 풀 반환. Stagger는 HJ09에서 추가한다.
    /// </summary>
    [RequireComponent(typeof(Health), typeof(EnemyMotor))]
    public class EnemyController : MonoBehaviour
    {
        private static readonly StatusType[] AllStatusTypes = (StatusType[])Enum.GetValues(typeof(StatusType));

        [SerializeField] private EnemyData _data;
        [SerializeField] private EnemyAnimator _anim;

        private readonly EnemyStateMachine _fsm = new EnemyStateMachine();
        private readonly TargetSelector _targets = new TargetSelector();
        private Health _health;
        private EnemyMotor _motor;
        private EnemyBehaviour _behaviour;
        private IStatusReceiver _status;
        private readonly List<Collider> _colliders = new List<Collider>();

        public EnemyType Type => _data.EnemyType;
        public EnemyData Data => _data;
        public Health Health => _health;
        public EnemyMotor Motor => _motor;
        public EnemyAnimator Anim => _anim;
        public EnemyBehaviour Behaviour => _behaviour;
        public IEnemyState CurrentState => _fsm.Current;
        /// <summary>DeadState가 사망 연출을 끝내면 올린다. 풀(EnemyPool)이 구독해 이 적을 회수한다. 구독자가 없으면 그냥 끈다.</summary>
        public event Action<EnemyController> ReturnRequested;
        public IEnemyState SpawnState => _behaviour.SpawnState;
        public IEnemyState ChaseState => _behaviour.ChaseState;
        public IEnemyState AttackState => _behaviour.AttackState;
        public IEnemyState DeadState => _behaviour.DeadState;
        public bool HasTarget => _targets.HasCurrent;
        /// <summary>HasTarget이 false면 default(Object가 null)다.</summary>
        public PartyMember Target => _targets.Current;

        private void Awake()
        {
            _health = GetComponent<Health>();
            _motor = GetComponent<EnemyMotor>();
            _behaviour = GetComponent<EnemyBehaviour>();
            _status = GetComponent<IStatusReceiver>();      // JU12 전에는 없다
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

            // 상태 인스턴스는 여기서 한 번만 만든다 (전환마다 new 하면 GC가 쌓인다)
            _behaviour.Build(this);
        }

        private void OnEnable()
        {
            _health.Died += OnDied;
        }

        private void OnDisable()
        {
            _health.Died -= OnDied;
        }

        private void Update()
        {
            // 전술 휠(timeScale 0.3)이 자동 반영되도록 unscaled를 쓰지 않는다
            float deltaTime = Time.deltaTime;
            // 죽은 뒤에는 대상을 다시 고르지 않고 사망 연출만 진행한다
            if (_health.IsAlive)
                _targets.Tick(transform.position, deltaTime);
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
            SetCollidersEnabled(true);
            _health.Init(_data.MaxHp * hpScale);
            ClearAllStatus();
            _targets.Clear();
            _fsm.Change(SpawnState);
        }

        /// <summary>EnemyPool이 비활성화 직전에 부른다.</summary>
        public void OnDespawned()
        {
            // Awake에서 설정이 빠져 꺼진 적은 상태가 없다 (OnSpawned와 같은 검사)
            if (_behaviour == null || _data == null || _anim == null)
                return;

            _fsm.Clear();
            _targets.Clear();
            _behaviour.ResetForReuse();
            ClearAllStatus();
        }

        public void ChangeState(IEnemyState next)
        {
            _fsm.Change(next);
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

        // Health가 목숨당 한 번만 부른다. 처치 수는 풀 반환이 아니라 이 시점에 센다
        private void OnDied()
        {
            // 상태를 먼저 바꾼다. 처치 이벤트 구독자(다른 팀원 코드)가 예외를 던져도 이 적의 사망 처리는 끝난다
            _fsm.Change(DeadState);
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