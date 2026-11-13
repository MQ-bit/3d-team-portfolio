using System;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 조종 전환의 단일 지점. 플레이어가 누구를 조종하는가(Party.Player)는 여기서만 바꾼다.
    /// 대상은 Player 모드로, 나머지는 AI 모드로 돌리고 파티 등록·카메라·알림을 한 번에 맞춘다.
    /// 언제 전환할 수 있는지(입력, 쿨타임, 전투 중 제한)는 부르는 쪽이 정한다.
    /// </summary>
    public static class PartyControl
    {
        private static QuarterViewCamera _cameraRig;

        /// <summary>조종 캐릭터가 바뀐 뒤 한 번 불린다 (이전, 새로 조종하는 캐릭터). 처음 정해질 때 이전은 null이다.</summary>
        public static event Action<GameObject, GameObject> ControlledChanged;

        /// <summary>지금 플레이어가 조종하는 캐릭터. 파티에 플레이어가 없으면 null.</summary>
        public static GameObject Controlled => Party.HasPlayer ? Party.Player.Object : null;

        /// <summary>
        /// target을 조종한다. 쓰러진 캐릭터나 조종 컴포넌트가 없는 대상이면 false.
        /// 이미 조종 중이어도 나머지가 모두 AI인지 다시 맞추고, 바뀐 것이 없으면 false를 돌려준다.
        /// </summary>
        public static bool SwitchTo(GameObject target)
        {
            if (target == null || !target.TryGetComponent(out CharacterControl next))
                return false;

            // shortcut: 쓰러짐·붙잡힘 같은 상태 이상으로 옮길 수 있는지는 기획이 정하지 않아 체력만 본다.
            if (target.TryGetComponent(out IHealth health) && !health.IsAlive)
                return false;

            GameObject previous = Controlled;
            bool changed = previous != target || next.Mode != ControlMode.Player;

            // 이전 조종 캐릭터가 파티 밖이어도 Player 모드가 둘 이상 남지 않도록 목록 전체를 본다
            foreach (CharacterControl other in CharacterControl.All)
            {
                if (other != next)
                    other.SetMode(ControlMode.AI);
            }

            next.SetMode(ControlMode.Player);
            MoveParty(previous, target);
            FollowWithCamera(target);

            if (changed)
                ControlledChanged?.Invoke(previous, target);
            return changed;
        }

        // 플레이어 표시(isPlayer)를 옮긴다. 레벨 정보는 조종하는 쪽을 따라가므로 같은 참조를 그대로 넘긴다.
        // shortcut: 레벨·경험치가 캐릭터가 아니라 플레이어(조종하는 쪽)에 붙는다고 가정한다. 기획이 정해지면 바꾼다.
        private static void MoveParty(GameObject previous, GameObject target)
        {
            bool hasPrevious = false;
            bool hasTarget = false;
            PartyMember previousMember = default;
            PartyMember targetMember = default;
            foreach (PartyMember member in Party.Members)
            {
                if (previous != null && member.Object == previous)
                {
                    previousMember = member;
                    hasPrevious = true;
                }
                else if (member.Object == target)
                {
                    targetMember = member;
                    hasTarget = true;
                }
            }

            if (previous == target)
            {
                targetMember = previousMember;
                hasTarget = hasPrevious;
            }

            ILeveling leveling = hasPrevious ? previousMember.Leveling : hasTarget ? targetMember.Leveling : null;
            if (hasPrevious && previous != target)
            {
                Party.Register(new PartyMember(previousMember.Object, previousMember.Class, false,
                    previousMember.Health, previousMember.Status));
            }

            ClassType classType = hasTarget
                ? targetMember.Class
                : target.GetComponent<PlayerMovement>().ClassStats.ClassType;
            IHealth targetHealth = hasTarget ? targetMember.Health : target.GetComponent<IHealth>();
            IStatusReceiver targetStatus = hasTarget ? targetMember.Status : target.GetComponent<IStatusReceiver>();
            Party.Register(new PartyMember(target, classType, true, targetHealth, targetStatus, leveling));
        }

        private static void FollowWithCamera(GameObject target)
        {
            // 한 번 찾아 두고 재사용한다 (파괴됐으면 다시 찾는다)
            if (_cameraRig == null)
                _cameraRig = UnityEngine.Object.FindFirstObjectByType<QuarterViewCamera>();
            if (_cameraRig != null)
                _cameraRig.SetTarget(target.transform);
        }
    }
}
