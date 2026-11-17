using System.Collections.Generic;
using BoneBreaker.Enemy;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace BoneBreaker
{
    /// <summary>
    /// 테스트용 단축키. 에디터와 개발 빌드에서만 동작하고 정식 빌드에서는 스스로 지운다.
    /// 실제 조작 키와 겹치지 않게 F1~F5, F7만 쓴다 (F6은 특성 디버그 패널).
    ///   F1 플레이어 주변 9~13m에 잡몹 5마리 (적 풀)
    ///   F2 파티 전원 회복 (쓰러졌으면 되살림)
    ///   F3 플레이어 무적 켜기·끄기
    ///   F4 살아 있는 적 전부 처치
    ///   F5 플레이어 주변 3~6m에 잡몹 5마리 몫의 경험치 뼛조각 (적 사망 연결 전 줍기 확인용)
    ///   F7 다음 레벨까지 남은 경험치를 바로 준다
    /// 판 끝내기(탈출·사망)는 GameFlow 컴포넌트 우클릭 메뉴를 쓴다.
    /// </summary>
    public class DebugCheats : MonoBehaviour
    {
        private const int GroupSize = 5;
        private const float MinSpawnDistance = 9f;
        private const float MaxSpawnDistance = 13f;
        private const float DropMinDistance = 3f;
        private const float DropMaxDistance = 6f;

        [Tooltip("비워 두면 씬에서 찾는다")]
        [SerializeField] private EnemyPool _pool;

        private bool _playerInvulnerable;

        private void Awake()
        {
            if (!Debug.isDebugBuild)
            {
                Destroy(this);
            }
        }

        private void Start()
        {
            if (_pool == null)
            {
                _pool = FindFirstObjectByType<EnemyPool>();
            }
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.f1Key.wasPressedThisFrame)
            {
                SpawnMinions();
            }

            if (keyboard.f2Key.wasPressedThisFrame)
            {
                HealParty();
            }

            if (keyboard.f3Key.wasPressedThisFrame)
            {
                _playerInvulnerable = !_playerInvulnerable;
                Debug.Log($"[DebugCheats] 플레이어 무적: {_playerInvulnerable}");
            }

            if (keyboard.f4Key.wasPressedThisFrame)
            {
                KillAllThreats();
            }

            if (keyboard.f5Key.wasPressedThisFrame)
            {
                DropShards();
            }

            if (keyboard.f7Key.wasPressedThisFrame && Party.HasPlayer && Party.Player.Leveling is PlayerLeveling leveling)
            {
                leveling.AddExpToNextLevel();
            }

            // 무적은 매 프레임 짧게 다시 건다 (끄면 바로 풀린다)
            if (_playerInvulnerable && Party.HasPlayer && Party.Player.Object.TryGetComponent(out Health health))
            {
                health.SetInvulnerable(1f);
            }
        }

        private void SpawnMinions()
        {
            if (_pool == null || !Party.HasPlayer)
            {
                Debug.LogWarning("[DebugCheats] 적 풀이나 플레이어가 없어 잡몹을 부르지 못합니다.");
                return;
            }

            Vector3 origin = Party.Player.Object.transform.position;
            int spawned = 0;
            for (int i = 0; i < GroupSize; i++)
            {
                if (TryPickPoint(origin, out Vector3 point)
                    && _pool.Spawn(EnemyType.Minion, point, Quaternion.LookRotation(origin - point)) != null)
                {
                    spawned++;
                }
            }

            Debug.Log($"[DebugCheats] 잡몹 {spawned}마리");
        }

        // 적이 죽은 것처럼 잡몹 경험치 뼛조각을 플레이어 주변에 떨어뜨린다
        private static void DropShards()
        {
            if (!Party.HasPlayer)
            {
                return;
            }

            Vector3 origin = Party.Player.Object.transform.position;
            for (int i = 0; i < GroupSize; i++)
            {
                Vector2 offset = Random.insideUnitCircle.normalized * Random.Range(DropMinDistance, DropMaxDistance);
                ExperienceDrops.Drop(EnemyType.Minion, origin + new Vector3(offset.x, 0f, offset.y));
            }
        }

        private static bool TryPickPoint(Vector3 origin, out Vector3 point)
        {
            for (int attempt = 0; attempt < 12; attempt++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                Vector3 candidate = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Random.Range(MinSpawnDistance, MaxSpawnDistance);
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas))
                {
                    point = hit.position;
                    return true;
                }
            }

            point = origin;
            return false;
        }

        private static void HealParty()
        {
            foreach (PartyMember member in Party.Members)
            {
                if (member.Health is Health health)
                {
                    if (health.IsAlive)
                    {
                        health.Heal(health.Max);
                    }
                    else
                    {
                        health.Revive(1f);
                    }
                }
            }
        }

        private static void KillAllThreats()
        {
            foreach (ICompanionThreat threat in new List<ICompanionThreat>(CombatRegistry.Threats))
            {
                if (threat.Health is Health health && health.IsAlive)
                {
                    health.Kill();
                }
            }
        }
    }
}
