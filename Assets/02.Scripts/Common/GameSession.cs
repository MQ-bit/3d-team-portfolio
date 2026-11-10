using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 판이 새로 시작될 때 static 상태를 한 번에 초기화한다.
    /// 씬을 다시 불러오기 전(재시작·결과 화면 재도전)에 Reset을 직접 부른다.
    /// 에디터에서 도메인 리로드를 끄고 플레이해도 이벤트·파티·ID가 남지 않도록 플레이 시작 때도 한 번 부른다.
    /// </summary>
    public static class GameSession
    {
        public static void Reset()
        {
            GameEvents.Clear();
            Party.Clear();
            AttackIds.Reset();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlayStart()
        {
            Reset();
        }
    }
}
