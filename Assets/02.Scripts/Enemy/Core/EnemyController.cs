using System;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 적 한 마리의 상태 전환과 풀 생명주기(OnSpawned/OnDespawned). 이동·판정·연출은 다른 컴포넌트가 한다.
    /// HJ02 최소판: Spawn → Idle까지만. Chase·Attack·Stagger·Dead는 HJ04~HJ05에서 추가한다.
    /// </summary>
    [RequireComponent(typeof(Health), typeof(EnemyMotor))]
    public class EnemyController : MonoBehaviour
    {
        private static readonly StatusType[] AllStatusTypes = (StatusType[])Enum.GetValues(typeof(StatusType));

        [SerializeField] private EnemyData _data;
        [SerializeField] private EnemyAnimator _anim;
        [Tooltip("등장 연출·무적 시간(초). EnemyData에 없어 임시로 여기 둔다 (Minion·Rogue 0.8, Brute 1.2)")]
        [SerializeField, Min(0f)] private float _spawnSeconds = 0.8f;

        private readonly EnemyStateMachine _fsm = new EnemyStateMachine();
        private Health _health;
        private EnemyMotor _motor;
        private IStatusReceiver _status;

        public EnemyType Type => _data.EnemyType;
        public EnemyData Data => _data;
        public Health Health => _health;
        public EnemyMotor Motor => _motor;
        public EnemyAnimator Anim => _anim;
        public IEnemyState CurrentState => _fsm.Current;
        public IEnemyState SpawnState { get; private set; }
        public IEnemyState IdleState { get; private set; }

        private void Awake()
        {
            _health = GetComponent<Health>();
            _motor = GetComponent<EnemyMotor>();
            _status = GetComponent<IStatusReceiver>();      // JU12 전에는 없다

            if (_data == null)
                Debug.LogError($"[EnemyController] {name}: EnemyData가 비어 있습니다.", this);
            if (_anim == null)
                Debug.LogError($"[EnemyController] {name}: EnemyAnimator가 비어 있습니다.", this);

            // 상태 인스턴스는 여기서 한 번만 만든다 (전환마다 new 하면 GC가 쌓인다)
            SpawnState = new SpawnState(this, _spawnSeconds);
            IdleState = new IdleState(this);
        }

        private void Update()
        {
            // 전술 휠(timeScale 0.3)이 자동 반영되도록 unscaled를 쓰지 않는다
            _fsm.Tick(Time.deltaTime);
        }

        /// <summary>EnemyPool이 활성화 직후 부른다.</summary>
        public void OnSpawned(Vector3 position, float hpScale)
        {
            _motor.Warp(position);
            _anim.ResetForReuse();
            _health.Init(_data.MaxHp * hpScale);
            ClearAllStatus();
            _fsm.Change(SpawnState);
        }

        /// <summary>EnemyPool이 비활성화 직전에 부른다.</summary>
        public void OnDespawned()
        {
            _fsm.Clear();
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
