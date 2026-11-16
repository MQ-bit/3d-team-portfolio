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
        /// <summary>
        /// slot번째 동료에게 동료 스킬을 쓰라고 지시한다. 지시가 들어갔으면 true.
        /// 그 슬롯에 동료가 없거나, 쓰러졌거나, 쿨타임이거나, 노릴 적이 없으면 false.
        /// 넘어짐·붙잡힘·쿨타임 거절은 동료가 회색 말풍선으로 알리므로 여기서 걸러내지 않는다.
        /// </summary>
        public static bool TryCommand(int slot)
        {
            ICommandable companion = Find(slot);
            return companion != null && companion.TryUseCompanionSkill();
        }

        private static ICommandable Find(int slot)
        {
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
                    return companion;
                index++;
            }

            return null;
        }
    }
}
