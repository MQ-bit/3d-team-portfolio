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
        [Tooltip("사망 연출 시간(초). 끝나면 풀로 돌아간다. 흩어짐 0.6 + 디졸브 1.2 + 여유 0.1 (11/13, 설계서 원안 1초)")]
        [SerializeField, Min(0f)] private float _deathSeconds = 1.9f;

        [Tooltip("사망 디졸브 연출 프리팹 (VFX_DeathDissolve, 재욱님). 죽는 순간 적의 자식으로 만들어 몸·뼈 조각을 검게 태운다. 비우면 연출 없음")]
        [SerializeField] private DeathDissolveVfx _deathVfx;

        [Tooltip("죽은 뒤 디졸브를 시작하기까지 기다리는 시간(초). 뼈 조각이 흩어져 떨어진 뒤에 타게 한다 (조각 대부분 0.74초에 착지)")]
        [SerializeField, Min(0f)] private float _deathVfxDelay = 0.6f;

        [Tooltip("기본 공격이 찾는 레이어 (Player·Companion). 레이어로 후보를 줄이고 팀으로 한 번 더 거른다")]
        [SerializeField] private LayerMask _attackTargetMask;

        /// <summary>기본 공격이 찾는 레이어. 종류별 공격 상태(Brute 2연타 등)가 같은 마스크를 쓴다.</summary>
        protected LayerMask AttackTargetMask => _attackTargetMask;

        public IEnemyState SpawnState { get; private set; }
        public IEnemyState ChaseState { get; private set; }
        public IEnemyState AttackState { get; private set; }
        /// <summary>공격 슬롯이 다 찼을 때 기다리는 상태. 슬롯을 쓰는 종류(EnemyData.UsesAttackSlot)만 쓴다.</summary>
        public IEnemyState SlotWaitState { get; private set; }
        public IEnemyState DeadState { get; private set; }
        /// <summary>경직. EnemyController.Stagger가 시간을 넣고 들어간다.</summary>
        public StaggerState StaggerState { get; private set; }
        /// <summary>넘어짐. EnemyController.Knockdown이 누워 있을 시간을 넣고 들어간다.</summary>
        public KnockdownState KnockdownState { get; private set; }

        public void Build(EnemyController controller)
        {
            EnemyData data = controller.Data;
            SpawnState = new SpawnState(controller, data.SpawnSeconds);
            ChaseState = CreateChaseState(controller);
            AttackState = new AttackState(controller, data.AttackAngle, _attackTargetMask);
            SlotWaitState = new SlotWaitState(controller);
            DeadState = new DeadState(controller, _deathSeconds, _deathVfx, _deathVfxDelay);
            StaggerState = new StaggerState(controller);
            KnockdownState = new KnockdownState(controller);
            BuildSpecialStates(controller);
        }

        /// <summary>풀 반환 때 EnemyController가 부른다. 종류별 쿨타임 등을 지운다.</summary>
        // 컴포넌트를 새로 붙일 때의 기본값
        protected virtual void Reset()
        {
            _attackTargetMask = GameLayers.PartyMask;
        }

        public virtual void ResetForReuse()
        {
        }

        /// <summary>
        /// 죽는 순간, 사망 상태(뼈 흩어짐·디졸브)로 바뀌기 바로 전에 EnemyController가 부른다.
        /// 뼈 조각은 이때 몸 재질을 복사하므로, 재질을 잠시 바꿔 두는 연출(Rogue 은신 등)은 여기서 원래대로 돌린다.
        /// </summary>
        public virtual void OnDying()
        {
        }

        /// <summary>
        /// 넘어짐·붙잡힘 상태인 대상을 피해서 다른 대상을 고르는지 (기획 7.4 Brute). 기본은 false:
        /// Minion은 무력화된 대상도 계속 때린다(기획 5.2, 빨리 구하러 가야 하는 압박).
        /// </summary>
        public virtual bool AvoidsIncapacitatedTargets => false;

        /// <summary>
        /// ChaseState가 매 Tick 이동 속도에 곱한다. 기본 1. 폭탄병처럼 대상이 가까우면 달려가는 종류가 바꾼다.
        /// </summary>
        public virtual float ChaseSpeedMultiplier => 1f;

        /// <summary>
        /// AttackState가 판정 뒤 시간(Active·Recovery)을 나눈다. 기본 1. Brute 갑옷 단계처럼 싸우는 중에 빨라지는 종류가 바꾼다.
        /// 마법사 가속 버프(EnemyHaste)와 곱한다.
        /// </summary>
        public virtual float AttackSpeedMultiplier => 1f;

        /// <summary>
        /// AttackState가 판정 순간 기본 공격 피해에 곱한다. 기본 1. Rogue처럼 대상 등 뒤에서 더 아프게 때리는 종류가 바꾼다.
        /// </summary>
        public virtual float AttackDamageMultiplier => 1f;

        /// <summary>AttackState가 기본 공격 예비 동작을 시작할 때 부른다. 종류별 예고 연출(Rogue 등 뒤 반짝임 등)용.</summary>
        public virtual void OnAttackWindup()
        {
        }

        /// <summary>AttackState가 기본 공격 판정 직후 부른다. hitCount = 맞은 대상 수. 종류별 적중 연출용.</summary>
        public virtual void OnAttackStruck(int hitCount)
        {
        }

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