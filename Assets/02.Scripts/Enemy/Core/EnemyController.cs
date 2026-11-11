using System;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 적 한 마리의 상태 전환, 대상 선택, 풀 생명주기(OnSpawned/OnDespawned). 이동·판정·연출은 다른 컴포넌트가 한다.
    /// 상태 인스턴스는 종류별 EnemyBehaviour가 만든다. 현재: Spawn → Chase. Attack·Stagger·Dead는 HJ05~HJ09에서 추가한다.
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

        public EnemyType Type => _data.EnemyType;
        public EnemyData Data => _data;
        public Health Health => _health;
        public EnemyMotor Motor => _motor;
        public EnemyAnimator Anim => _anim;
        public EnemyBehaviour Behaviour => _behaviour;
        public IEnemyState CurrentState => _fsm.Current;
        public IEnemyState SpawnState => _behaviour.SpawnState;
        public IEnemyState ChaseState => _behaviour.ChaseState;
        public bool HasTarget => _targets.HasCurrent;
        /// <summary>HasTarget이 false면 default(Object가 null)다.</summary>
        public PartyMember Target => _targets.Current;

        private void Awake()
        {
            _health = GetComponent<Health>();
            _motor = GetComponent<EnemyMotor>();
            _behaviour = GetComponent<EnemyBehaviour>();
            _status = GetComponent<IStatusReceiver>();      // JU12 전에는 없다

            if (_data == null)
                Debug.LogError($"[EnemyController] {name}: EnemyData가 비어 있습니다.", this);
            if (_anim == null)
                Debug.LogError($"[EnemyController] {name}: EnemyAnimator가 비어 있습니다.", this);
            if (_behaviour == null)
            {
                Debug.LogError($"[EnemyController] {name}: EnemyBehaviour(MinionBehaviour 등)가 없습니다.", this);
                enabled = false;
                return;
            }

            // 상태 인스턴스는 여기서 한 번만 만든다 (전환마다 new 하면 GC가 쌓인다)
            _behaviour.Build(this);
        }

        private void Update()
        {
            // 전술 휠(timeScale 0.3)이 자동 반영되도록 unscaled를 쓰지 않는다
            float deltaTime = Time.deltaTime;
            _targets.Tick(transform.position, deltaTime);
            _fsm.Tick(deltaTime);
        }

        /// <summary>EnemyPool이 활성화 직후 부른다.</summary>
        public void OnSpawned(Vector3 position, float hpScale)
        {
            if (_behaviour == null || _data == null)
                return;

            // Awake 순서에 흔들리지 않도록 모든 Awake가 끝난 뒤 매번 넣는다
            _motor.SetBaseSpeed(_data.MoveSpeed);
            _motor.Warp(position);
            _anim.ResetForReuse();
            _health.Init(_data.MaxHp * hpScale);
            ClearAllStatus();
            _targets.Clear();
            _fsm.Change(SpawnState);
        }

        /// <summary>EnemyPool이 비활성화 직전에 부른다.</summary>
        public void OnDespawned()
        {
            _fsm.Clear();
            _targets.Clear();
            _behaviour.ResetForReuse();
            ClearAllStatus();
        }

        public void ChangeState(IEnemyState next)
        {
            _fsm.Change(next);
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