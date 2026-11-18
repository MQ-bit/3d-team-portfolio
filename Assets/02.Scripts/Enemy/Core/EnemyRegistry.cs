using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 지금 나와 있는 적 목록 (풀에서 꺼낸 순간부터 풀로 돌아갈 때까지, 사망 연출 중 포함 → Health.IsAlive로 거른다).
    /// 마법사 버프처럼 주변 아군을 찾을 때 물리 쿼리 대신 이 목록을 돈다. 풀이 여러 개여도 한 곳에 모인다.
    /// </summary>
    public static class EnemyRegistry
    {
        private static readonly List<EnemyController> Enemies = new List<EnemyController>();

        public static IReadOnlyList<EnemyController> Active => Enemies;

        // Domain Reload를 꺼도 플레이마다 비운다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Enemies.Clear();
        }

        internal static void Add(EnemyController enemy)
        {
            if (!Enemies.Contains(enemy))
                Enemies.Add(enemy);
        }

        internal static void Remove(EnemyController enemy)
        {
            Enemies.Remove(enemy);
        }
    }
}
