using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 동료·핑 쪽 정적 상태(핑 보드, 적 목록, 말풍선, 동료 공용 기록)를 한 번에 비운다.
    /// 도메인 리로드를 끈 에디터에서 지난 플레이의 파괴된 동료·적·핑이 남지 않게 플레이 시작 때 부르고,
    /// 판을 다시 시작할 때(GameFlow.Restart) 씬을 다시 불러오기 전에 부른다.
    /// </summary>
    public static class CompanionSession
    {
        public static void Reset()
        {
            PingBoard.Clear();
            CombatRegistry.Clear();
            SpeechBubbles.Clear();
            CompanionBrain.ResetStatics();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlayStart()
        {
            Reset();
        }
    }
}
