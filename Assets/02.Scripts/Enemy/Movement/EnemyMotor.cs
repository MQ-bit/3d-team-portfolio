using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>NavMeshAgent를 만지는 유일한 창구. 어디로 갈지는 판단하지 않는다 (HJ04에서 MoveTo 등 추가).</summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class EnemyMotor : MonoBehaviour
    {
        private NavMeshAgent _agent;

        public float CurrentSpeed => _agent.velocity.magnitude;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
        }

        /// <summary>스폰·재사용 때 쓴다. transform.position을 직접 바꾸면 에이전트가 이전 위치로 되돌린다.</summary>
        public void Warp(Vector3 position)
        {
            _agent.Warp(position);
            if (!_agent.isOnNavMesh)
                return;

            _agent.ResetPath();
            _agent.isStopped = false;
        }

        /// <summary>isStopped만 켜면 관성으로 미끄러지므로 속도도 0으로 만든다.</summary>
        public void Stop()
        {
            if (!_agent.isOnNavMesh)
                return;

            _agent.isStopped = true;
            _agent.velocity = Vector3.zero;
            _agent.ResetPath();
        }

        public void Resume()
        {
            if (_agent.isOnNavMesh)
                _agent.isStopped = false;
        }
    }
}
