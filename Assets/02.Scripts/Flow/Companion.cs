using System;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>
    /// 감옥 동료의 구출 상태. 동료 AI의 행동 상태(CompanionBrain.CompanionState)와는 별개다.
    /// 쓰러짐·부활은 CompanionRevival(JH33)이 맡는다.
    /// </summary>
    public enum RescueState
    {
        Jailed = 0,
        Joined = 1
    }

    /// <summary>
    /// 동료 한 명의 상태(갇힘·합류)와 구출 처리 (JH10·JH11). CompanionSpawner가 생성할 때 붙인다.
    /// 갇혀 있는 동안은 파티에 없어서 적이 노리지 않는다 (TargetSelector가 Party 기준).
    /// 몸은 두 종류다.
    /// - 직업 프리팹 몸(CompanionBody): 조종 모드를 AI로 돌리고, 갇힌 동안 CompanionBody를 꺼 둔다(뇌가 멈추고 파티에서 빠진다).
    ///   구출하면 CompanionBody를 켜서 뇌가 몸을 움직인다.
    /// - Proto_Companion 몸(NavAgentMotor): 갇힌 동안 뇌와 길찾기(NavMeshAgent)를 꺼 두고 구출할 때 켠다 (JH12).
    /// 두 몸 모두 갇힌 동안은 입력 컴포넌트를 꺼서 플레이어 입력에 같이 움직이지 않게 한다.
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

            // 직업 프리팹은 플레이어 모드로 만들어진다. 생성되는 순간 CompanionBody가 자기를 플레이어로 파티에 넣었으므로
            // 같은 프레임에 AI 모드로 돌리고 CompanionBody를 꺼서 파티에서 뺀다 (OnDisable이 Party.Unregister).
            // Party에는 이벤트가 없어서 이 사이에 반응하는 쪽은 없다
            if (TryGetComponent(out CharacterControl control))
            {
                control.SetMode(ControlMode.AI);
            }

            if (TryGetComponent(out CompanionBody companionBody))
            {
                companionBody.enabled = false;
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

            if (TryGetComponent(out CompanionBody companionBody))
            {
                JoinAsClassBody(companionBody);
            }
            else
            {
                JoinAsAgentBody();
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

        // 직업 프리팹 몸: 입력 컴포넌트와 물리를 되살리고 CompanionBody를 켠다. 뇌는 CompanionBody가 AI 모드를 보고 켠다.
        // 파티에는 위에서 Join으로 이미 들어가 있어서 CompanionBody.OnEnable은 다시 등록하지 않는다
        private void JoinAsClassBody(CompanionBody companionBody)
        {
            CharacterInput.SetEnabled(gameObject, true);
            if (TryGetComponent(out Rigidbody body))
            {
                body.isKinematic = false;
            }

            // shortcut: PlayerSkill은 PlayerMovement가 켜져 있으면 키보드 Q·E·R을 직접 읽어서, 켜 두면 플레이어의 Q에 동료도 시전하고
            // HUD(PlayerSkill.FindControlled)가 동료 스킬을 잡을 수 있다. PlayerSkill이 Intent를 읽게 되면(송재욱 요청 예정) 이 줄을 지운다.
            // 쿨타임 등록(Start)은 갇혀 있는 동안 끝났으므로 꺼도 TryCast로 시전할 수 있다
            if (TryGetComponent(out PlayerSkill skill))
            {
                skill.enabled = false;
            }

            companionBody.enabled = true;
        }

        // Proto_Companion 몸: 감옥 안 바닥(NavMesh 위)에서 길찾기를 켜고 뇌를 깨운다. 창살이 열려 있어 문으로 걸어 나온다
        private void JoinAsAgentBody()
        {
            if (TryGetComponent(out NavMeshAgent agent))
            {
                agent.enabled = true;
                agent.Warp(transform.position);
            }

            if (TryGetComponent(out CompanionBrain brain))
            {
                brain.enabled = true;
            }
        }

        private void OnDestroy()
        {
            Party.Unregister(gameObject);
        }
    }
}
