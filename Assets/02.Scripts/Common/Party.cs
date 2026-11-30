using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 플레이어와 합류한 동료의 목록. 적의 대상 선택, 동료 UI, 동료의 레벨 조회가 각자 찾지 않고 여기서 가져간다.
    /// 등록은 플레이어는 시작할 때, 동료는 구출될 때 한다. GameEvents.CompanionJoined는 등록하는 쪽이 따로 올린다.
    /// </summary>
    public static class Party
    {
        private static readonly List<PartyMember> Registered = new List<PartyMember>();

        /// <summary>플레이어 + 합류한 동료. 쓰러진 동료도 들어 있으므로 Health.IsAlive로 거른다.</summary>
        public static IReadOnlyList<PartyMember> Members => Registered;

        internal static bool TryGetMember(GameObject body, out PartyMember member)
        {
            if (body != null)
            {
                foreach (PartyMember candidate in Registered)
                {
                    if (candidate.Object == body)
                    {
                        member = candidate;
                        return true;
                    }
                }
            }

            member = default;
            return false;
        }

        public static bool HasPlayer
        {
            get
            {
                foreach (PartyMember member in Registered)
                {
                    if (member.IsPlayer)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>플레이어. 등록 전에는 default(Object가 null)이므로 HasPlayer를 먼저 확인한다.</summary>
        public static PartyMember Player
        {
            get
            {
                foreach (PartyMember member in Registered)
                {
                    if (member.IsPlayer)
                    {
                        return member;
                    }
                }

                return default;
            }
        }

        /// <summary>같은 오브젝트를 다시 등록하면 새 값으로 바꾼다.</summary>
        public static void Register(PartyMember member)
        {
            Unregister(member.Object);
            Registered.Add(member);
        }

        public static void Unregister(GameObject member)
        {
            Registered.RemoveAll(registered => registered.Object == member);
        }

        public static void Clear()
        {
            Registered.Clear();
        }
    }
}
