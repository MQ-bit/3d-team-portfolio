using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    public enum RescueKind
    {
        /// <summary>적에게 붙잡힌 동료. 파티원이다.</summary>
        Grabbed,
        /// <summary>감옥에 갇혀 아직 합류하지 않은 동료.</summary>
        Jailed
    }

    /// <summary>구출이 필요한 곳 하나. 구출 아이콘과 화면 밖 방향 표시 UI가 읽는다.</summary>
    public readonly struct RescueTarget
    {
        /// <summary>아이콘을 띄울 기준 위치. 붙잡힌 동료는 그 몸, 감옥은 안쪽 동료 자리(CellPoint)다. 머리 위 높이는 UI가 더한다.</summary>
        public readonly Transform Anchor;
        public readonly RescueKind Kind;
        /// <summary>붙잡힌 동료의 오브젝트. 감옥은 아직 파티원이 아니라 null이다.</summary>
        public readonly GameObject Member;

        public RescueTarget(Transform anchor, RescueKind kind, GameObject member)
        {
            Anchor = anchor;
            Kind = kind;
            Member = member;
        }
    }

    /// <summary>
    /// 지금 구출이 필요한 곳의 목록: 붙잡힌 동료(조종 중이 아닌 파티원)와 갇혀 있는 감옥 동료.
    /// 목록이 바뀔 때만 Changed가 오고, 바뀌고 나서 최대 0.1초 안에 반영된다. 화면 좌표·화면 밖 방향은 UI가 계산한다.
    /// 넘어진 동료는 넣지 않는다(2초 뒤 저절로 일어나고 구출 지점도 없다).
    /// </summary>
    public static class RescueTargets
    {
        private static readonly List<RescueTarget> Targets = new List<RescueTarget>();

        /// <summary>지금 구출이 필요한 곳. 순서는 붙잡힌 동료, 감옥 순이다.</summary>
        public static IReadOnlyList<RescueTarget> All => Targets;

        /// <summary>목록의 구성이 바뀌었을 때(생김, 사라짐, 종류 변경).</summary>
        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Targets.Clear();
            Changed = null;
        }

        // 구성이 같으면 아무것도 하지 않는다
        internal static void Replace(List<RescueTarget> next)
        {
            if (Same(next))
            {
                return;
            }

            Targets.Clear();
            Targets.AddRange(next);
            Changed?.Invoke();
        }

        private static bool Same(List<RescueTarget> next)
        {
            if (next.Count != Targets.Count)
            {
                return false;
            }

            for (int i = 0; i < next.Count; i++)
            {
                if (next[i].Anchor != Targets[i].Anchor || next[i].Kind != Targets[i].Kind || next[i].Member != Targets[i].Member)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
