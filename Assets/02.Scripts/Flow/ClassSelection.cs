using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 직업 선택 화면에서 고른 직업을 던전 씬까지 넘긴다. 씬을 바꿔도 남도록 static에 둔다.
    /// 선택 화면을 거치지 않고 던전 씬을 바로 Play하면 광전사로 시작한다.
    /// </summary>
    public static class ClassSelection
    {
        public static ClassType Selected { get; private set; } = ClassType.Berserker;

        public static bool HasSelection { get; private set; }

        public static void Select(ClassType classType)
        {
            Selected = classType;
            HasSelection = true;
        }

        // 도메인 리로드를 꺼 둔 상태에서도 Play를 새로 시작하면 선택을 지운다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlayStart()
        {
            Selected = ClassType.Berserker;
            HasSelection = false;
        }
    }
}
