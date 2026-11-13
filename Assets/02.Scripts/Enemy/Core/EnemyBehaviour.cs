using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 적 종류별 차이를 담는다: 공통 상태 인스턴스 생성, 종류별 수치(등장 시간 등), 나중에 특수 상태(돌진·덮치기).
    /// EnemyController가 Awake에서 Build를 한 번 부른다. 공통 상태 코드는 고치지 않고 여기서 추가만 한다.
    /// </summary>
    [DisallowMultipleComponent]
    public abstract class EnemyBehaviour : MonoBehaviour
    {
        [Tooltip("등장 연출·무적 시간(초). EnemyData에 없어 임시로 여기 둔다 (Minion·Rogue 0.8, Brute 1.2)")]
        [SerializeField, Min(0f)] private float _spawnSeconds = 0.8f;

        [Tooltip("사망 연출 시간(초). 끝나면 풀로 돌아간다 (설계서: 1초)")]
        [SerializeField, Min(0f)] private float _deathSeconds = 1f;

        [Tooltip("기본 공격 부채꼴 각도(도). EnemyData에 없어 임시로 여기 둔다 (Minion 90, Brute 100, Rogue 90)")]
        [SerializeField, Range(0f, 360f)] private float _attackAngle = 90f;

        [Tooltip("기본 공격이 찾는 레이어. 레이어 이름(Player·Companion)이 정해지기 전까지는 전체를 보고 팀으로 거른다")]
        [SerializeField] private LayerMask _attackTargetMask = ~0;

        public IEnemyState SpawnState { get; private set; }
        public IEnemyState ChaseState { get; private set; }
        public IEnemyState AttackState { get; private set; }
        /// <summary>공격 슬롯이 다 찼을 때 기다리는 상태. 슬롯을 쓰는 종류(EnemyData.UsesAttackSlot)만 쓴다.</summary>
        public IEnemyState SlotWaitState { get; private set; }
        public IEnemyState DeadState { get; private set; }
        /// <summary>경직. EnemyController.Stagger가 시간을 넣고 들어간다.</summary>
        public StaggerState StaggerState { get; private set; }

        public void Build(EnemyController controller)
        {
            SpawnState = new SpawnState(controller, _spawnSeconds);
            ChaseState = CreateChaseState(controller);
            AttackState = new AttackState(controller, _attackAngle, _attackTargetMask);
            SlotWaitState = new SlotWaitState(controller);
            DeadState = new DeadState(controller, _deathSeconds);
            StaggerState = new StaggerState(controller);
            BuildSpecialStates(controller);
        }

        /// <summary>풀 반환 때 EnemyController가 부른다. 종류별 쿨타임 등을 지운다.</summary>
        public virtual void ResetForReuse()
        {
        }

        /// <summary>
        /// 넘어짐·붙잡힘 상태인 대상을 피해서 다른 대상을 고르는지 (기획 7.4 Brute). 기본은 false:
        /// Minion은 무력화된 대상도 계속 때린다(기획 5.2, 빨리 구하러 가야 하는 압박).
        /// </summary>
        public virtual bool AvoidsIncapacitatedTargets => false;

        /// <summary>
        /// ChaseState가 매 Tick 묻는다. 돌진·덮치기 조건이 맞으면 그 상태를 돌려준다. 기본은 없음(null).
        /// </summary>
        public virtual IEnemyState PickSpecialState()
        {
            return null;
        }

        /// <summary>
        /// ChaseState가 공격할 수 있을 때(공격 거리 안, 슬롯을 쓰면 슬롯 자리 도착) 묻는다. 기본은 AttackState.
        /// 종류별로 공격을 여러 가지 고를 때 override한다. 슬롯 확인은 ChaseState가 이미 했다.
        /// </summary>
        public virtual IEnemyState PickAttackState()
        {
            return AttackState;
        }

        /// <summary>기본 접근 상태. Rogue처럼 다르게 다가가는 종류는 바꿔 끼운다.</summary>
        protected virtual IEnemyState CreateChaseState(EnemyController controller)
        {
            return new ChaseState(controller);
        }

        /// <summary>종류 전용 상태(돌진, 덮치기 등)를 만든다.</summary>
        protected virtual void BuildSpecialStates(EnemyController controller)
        {
        }
    }
}