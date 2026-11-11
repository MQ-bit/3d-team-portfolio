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

        public IEnemyState SpawnState { get; private set; }
        public IEnemyState ChaseState { get; private set; }
        public IEnemyState DeadState { get; private set; }

        public void Build(EnemyController controller)
        {
            SpawnState = new SpawnState(controller, _spawnSeconds);
            ChaseState = CreateChaseState(controller);
            DeadState = new DeadState(controller, _deathSeconds);
            BuildSpecialStates(controller);
        }

        /// <summary>풀 반환 때 EnemyController가 부른다. 종류별 쿨타임 등을 지운다.</summary>
        public virtual void ResetForReuse()
        {
        }

        /// <summary>
        /// ChaseState가 매 Tick 묻는다. 돌진·덮치기 조건이 맞으면 그 상태를 돌려준다. 기본은 없음(null).
        /// </summary>
        public virtual IEnemyState PickSpecialState()
        {
            return null;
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