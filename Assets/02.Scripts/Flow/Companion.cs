using System;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>
    /// 감옥 동료의 구출 상태. 동료 AI의 행동 상태(CompanionBrain.CompanionState)와는 별개다.
    /// 나중에 쓰러짐 등은 JH33에서 정한다.
    /// </summary>
    public enum RescueState
    {
        Jailed = 0,
        Joined = 1
    }

    /// <summary>
    /// 동료 한 명의 상태(갇힘·합류)와 구출 처리 (JH10·JH11). CompanionSpawner가 생성할 때 붙인다.
    /// 갇혀 있는 동안은 파티에 없어서 적이 노리지 않는다 (TargetSelector가 Party 기준).
    /// 몸에 동료 뇌(CompanionBrain)가 있으면 갇힌 동안 뇌와 길찾기(NavMeshAgent)를 꺼 두고, 합류할 때 켠다 (JH12).
    /// 직업 프리팹 몸이면 입력만 꺼 둔다 (같은 프리팹이라 플레이어 입력에 같이 움직이지 않게).
    /// </summary>
    [DisallowMultipleComponent]
    public class Companion : MonoBehaviour
    {
        public ClassType Class { get; private set; }
        public RescueState State { get; private set; }

        /// <summary>합류한 순간 (뇌를 켜고 파티에 넣은 뒤).</summary>
        public event Action<Companion> Joined;

        /// <summary>갇힌 상태로 시작한다. 체력 Init은 PartyFactory가 이미 했다.</summary>
        public void Init(ClassType classType)
        {
            Class = classType;
            State = RescueState.Jailed;

            CharacterInput.SetEnabled(gameObject, false);
            if (TryGetComponent(out Rigidbody body))
            {
                body.isKinematic = true;
            }

            // 뇌가 꺼져 있어야 핑·위협 목록(CompanionBrain.All)에도 들어가지 않는다
            if (TryGetComponent(out CompanionBrain brain))
            {
                brain.enabled = false;
            }

            if (TryGetComponent(out NavMeshAgent agent))
            {
                agent.enabled = false;
            }
        }

        /// <summary>감옥이 열릴 때 Jail이 부른다. 합류 이펙트는 Jail이 갖고 있다가 넘긴다 (런타임에 붙는 컴포넌트라 칸을 둘 수 없다).</summary>
        public void Rescue(GameObject joinVfx)
        {
            if (State != RescueState.Jailed)
            {
                return;
            }

            State = RescueState.Joined;
            // 이때부터 적이 노린다
            PartyFactory.Join(gameObject, Class, false);

            // 감옥 안 바닥(NavMesh 위)에서 길찾기를 켜고 뇌를 깨운다. 창살이 열려 있어 문으로 걸어 나온다
            if (TryGetComponent(out NavMeshAgent agent))
            {
                agent.enabled = true;
                agent.Warp(transform.position);
            }

            if (TryGetComponent(out CompanionBrain brain))
            {
                brain.enabled = true;
            }
            // 동료 상태 UI(JU09)가 듣는다
            GameEvents.RaiseCompanionJoined(Class);

            if (joinVfx != null)
            {
                Instantiate(joinVfx, transform.position, Quaternion.identity);
            }

            Debug.Log($"[Companion] {Class} 합류 (파티 {Party.Members.Count}명)", this);
            Joined?.Invoke(this);
        }

        private void OnDestroy()
        {
            Party.Unregister(gameObject);
        }
    }
}
