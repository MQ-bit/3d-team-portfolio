using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 미니맵 밑에 붙는 안내 줄들(탈출 카운트다운, 습격 진행)의 자리표. 먼저 뜬 것이 위, 나중에 뜬 것이 그 아래에 차례로 쌓인다.
    /// 위 줄이 사라지면 아래 줄이 그 자리로 올라온다 (각 줄이 TopOf를 매 프레임 따라가며 부드럽게 옮긴다).
    /// 좌표는 화면 오른쪽 위 기준 y(아래로 음수)다.
    /// </summary>
    public static class UI_SideStack
    {
        // shortcut: 미니맵(오른쪽 위 -12, 높이 210)과 그 밑 [M] 안내 아래 첫 칸 윗변을 숫자로 맞췄다. 미니맵·안내 자리가 바뀌면 같이 옮긴다
        public const float Top = -266f;   // 미니맵 아래 "[M] 자세히 보기" 안내(아래 끝 약 -256) 밑으로 띄운다
        public const float Gap = 10f;
        /// <summary>미니맵 밑 줄들의 진행 막대 두께 (탈출 카운트다운·습격 진행이 같은 값을 쓴다).</summary>
        public const float BarHeight = 7f;
        /// <summary>습격 진행 막대 칸막이(뼈 마디) 크기: 막대 위아래로 3씩 나온다.</summary>
        public static readonly Vector2 NotchSize = new Vector2(6f, 13f);

        private static readonly List<(Object Owner, float Height)> Entries = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => Entries.Clear();   // 도메인 리로드를 끈 에디터에서 지난 실행의 줄이 남지 않게

        /// <summary>줄을 켜거나 끈다. 처음 켜는 줄은 맨 아래에 붙는다 (이미 있으면 높이만 바꾼다).</summary>
        public static void Set(Object owner, bool active, float height)
        {
            Entries.RemoveAll(entry => entry.Owner == null);   // 사라진 오브젝트의 줄은 치운다
            int index = Entries.FindIndex(entry => entry.Owner == owner);
            if (!active)
            {
                if (index >= 0)
                {
                    Entries.RemoveAt(index);
                }

                return;
            }

            if (index >= 0)
            {
                Entries[index] = (owner, height);
            }
            else
            {
                Entries.Add((owner, height));
            }
        }

        /// <summary>owner 줄의 윗변 y. 위에 있는 줄들의 높이와 간격만큼 내려간다 (줄이 없으면 첫 칸).</summary>
        public static float TopOf(Object owner)
        {
            float y = Top;
            foreach ((Object entryOwner, float height) in Entries)
            {
                if (entryOwner == owner)
                {
                    break;
                }

                if (entryOwner != null)
                {
                    y -= height + Gap;
                }
            }

            return y;
        }
    }
}
