using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 숫자 키 동료 지시(MG12·JH19·JH26)의 창구. 입력 쪽은 키를 읽고 TryCommand(슬롯)만 부른다.
    /// 숫자 키 1 = 슬롯 0, 숫자 키 2 = 슬롯 1. 동료를 찾고, 쓸 스킬과 조준, 쿨타임을 확인하는 일은 모두 동료 쪽이 한다.
    /// 슬롯 순서는 파티(Party.Members)에 들어온 순서이고, 지금 조종 중인 캐릭터(IsPlayer)는 건너뛴다.
    /// 쓰러진 동료도 자리를 차지하므로 다른 동료의 번호가 당겨지지 않는다.
    /// shortcut: 조종 전환(PartyControl.SwitchTo)은 파티에 다시 등록하면서 순서를 바꾸므로, 전환한 뒤에는 번호가 바뀔 수 있다.
    /// </summary>
    public static class CompanionCommands
    {
        // 지시할 때 플레이어가 하는 말. 앞에 동료 이름이 붙는다
        private static readonly string[] OrderLines = { "어떻게든 해 봐!", "부탁한다!", "한 방 보여 줘!", "지금 너밖에 없어!" };

        /// <summary>
        /// slot번째 동료에게 동료 스킬을 쓰라고 지시한다. 지시가 들어갔으면 true.
        /// 그 슬롯에 동료가 없거나, 쓰러졌거나, 쿨타임이거나, 노릴 적이 없으면 false.
        /// 넘어짐·붙잡힘·쿨타임 거절은 동료가 회색 말풍선으로 알리므로 여기서 걸러내지 않는다.
        /// 그 슬롯에 동료가 있으면 플레이어가 먼저 "광전사, 어떻게든 해 봐!"처럼 말하고 (JU30), 동료는 조금 뒤에 대답한다.
        /// </summary>
        public static bool TryCommand(int slot)
        {
            ICommandable companion = Find(slot, out ClassType classType);
            if (companion == null)
                return false;

            // 이미 지시를 받아 쓰러 가는 중에 다시 누른 것이면 지시 알림(지시음 등)은 처음 한 번만 낸다.
            // 다시 누르기 자체는 동료에게 전한다 (자리 잡는 중이면 그 자리에서 바로 쓴다)
            bool alreadyOrdered = companion is CompanionBrain brain && brain.IsUltimatePending;

            SayOrder(companion);
            if (!companion.TryUseCompanionSkill())
                return false;

            if (!alreadyOrdered)
                GameEvents.RaiseCommandIssued(classType);
            return true;
        }

        private static void SayOrder(ICommandable companion)
        {
            if (!Party.HasPlayer || Party.Player.Object == null)
                return;

            string name = companion is IPingTarget target ? target.PingName : null;
            string order = OrderLines[Random.Range(0, OrderLines.Length)];
            string line = string.IsNullOrEmpty(name) ? order : name + ", " + order;
            SpeechBubbles.Say(Party.Player.Object.transform, line, SpeechKind.Player);
        }

        /// <summary>이 동료를 지시하는 숫자 키 (1, 2 …). 파티에 없으면 0. 궁극기 요청 안내가 키를 보여 줄 때 쓴다.</summary>
        public static int KeyOf(GameObject companion)
        {
            int index = 0;
            foreach (PartyMember member in Party.Members)
            {
                if (member.IsPlayer || member.Object == null || !member.Object.TryGetComponent(out ICommandable _))
                    continue;

                index++;
                if (member.Object == companion)
                    return index;
            }

            return 0;
        }

        private static ICommandable Find(int slot, out ClassType classType)
        {
            classType = default;
            if (slot < 0)
                return null;

            int index = 0;
            foreach (PartyMember member in Party.Members)
            {
                if (member.IsPlayer || member.Object == null)
                    continue;
                if (!member.Object.TryGetComponent(out ICommandable companion))
                    continue;

                if (index == slot)
                {
                    classType = member.Class;
                    return companion;
                }
                index++;
            }

            return null;
        }
    }
}
