using System.Collections.Generic;
using BoneBreaker.Enemy;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace BoneBreaker
{
    /// <summary>
    /// 테스트용 단축키. 에디터에서만 동작하고 빌드(개발 빌드 포함)에서는 스스로 지운다.
    /// 실제 조작 키와 겹치지 않게 F1~F5, F7~F9만 쓴다 (F6은 특성 디버그 패널).
    ///   F1 플레이어 주변 9~13m에 잡몹 5마리 (적 풀)
    ///   F2 파티 전원 회복 (쓰러졌으면 되살림)
    ///   F3 플레이어 무적 켜기·끄기
    ///   F4 살아 있는 적 전부 처치
    ///   F5 플레이어 주변 3~6m에 잡몹 5마리 몫의 경험치 뼛조각 (적 사망 연결 전 줍기 확인용)
    ///   F7 다음 레벨까지 남은 경험치를 바로 준다
    ///   F8 다음 목표 앞으로 파티 전원 순간이동 (갇힌 동료 → 닫힌 막힌 벽 → 탈출구 순서. 맵이 넓어 확인할 때 쓴다)
    ///   F9 가장 가까운 회복 제단(HealingAltar) 원 안으로 파티 전원 순간이동 (11/25)
    ///   Shift+F1 / F2 / F3 광전사 / 쌍석궁 / 메이지로 이 씬을 처음부터 다시 시작 (직업 선택 화면을 거치지 않고 던전을 바로 확인할 때)
    ///   Shift+F4 플레이어 주변 6~8m에 Rogue 1마리 (덮치기 거리 안. 붙잡기·구출 확인용, 11/27)
    ///   Shift+F5 튜토리얼 본 기록을 지우고 지금 직업으로 처음부터 다시 시작 → 안내가 다시 나온다 (11/26)
    ///   Shift+F9 가장 가까운 습격 방(RaidRoom) 가운데로 파티 전원 순간이동 → 바로 습격 시작 (11/26).
    ///            아직 안 쓴 방을 먼저 고르고, 다 썼으면 가장 가까운 방을 되돌려 다시 쓴다. 무리 넘기기는 F4(적 전부 처치)
    /// 판 끝내기(탈출·사망)는 GameFlow 컴포넌트 우클릭 메뉴를 쓴다.
    /// </summary>
    public class DebugCheats : MonoBehaviour
    {
        private const int GroupSize = 5;
        private const float MinSpawnDistance = 9f;
        private const float MaxSpawnDistance = 13f;
        private const float DropMinDistance = 3f;
        private const float DropMaxDistance = 6f;
        // Shift+F4 Rogue 소환 거리. 덮치기 최소 거리(3m)보다 멀고 최대(10m)보다 가깝게
        private const float RogueMinDistance = 6f;
        private const float RogueMaxDistance = 8f;

        [Tooltip("비워 두면 씬에서 찾는다")]
        [SerializeField] private EnemyPool _pool;

        private bool _playerInvulnerable;

        private void Awake()
        {
            // 11/29: 시연 빌드에서 실수로 눌리지 않게 개발 빌드(Development Build)에서도 막고 에디터에서만 쓴다.
            // 빌드에서 급할 때는 비상 메뉴(EmergencyMenu, F12)를 쓴다
            if (!Application.isEditor)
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

            // Shift를 누른 채면 F1~F3은 직업을 바꿔 다시 시작하는 키다 (잡몹 소환 등은 하지 않는다)
            if (keyboard.shiftKey.isPressed)
            {
                if (keyboard.f1Key.wasPressedThisFrame)
                {
                    RestartAs(ClassType.Berserker);
                }
                else if (keyboard.f2Key.wasPressedThisFrame)
                {
                    RestartAs(ClassType.Crossbow);
                }
                else if (keyboard.f3Key.wasPressedThisFrame)
                {
                    RestartAs(ClassType.Mage);
                }
                else if (keyboard.f4Key.wasPressedThisFrame)
                {
                    SpawnRogue();
                }
                else if (keyboard.f5Key.wasPressedThisFrame)
                {
                    ReplayTutorial();
                }
                else if (keyboard.f9Key.wasPressedThisFrame)
                {
                    WarpToRaidRoom();
                }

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

            if (keyboard.f8Key.wasPressedThisFrame)
            {
                WarpToNextObjective();
            }

            if (keyboard.f9Key.wasPressedThisFrame)
            {
                WarpToNearestAltar();
            }

            // 무적은 매 프레임 짧게 다시 건다 (끄면 바로 풀린다)
            if (_playerInvulnerable && Party.HasPlayer && Party.Player.Object.TryGetComponent(out Health health))
            {
                health.SetInvulnerable(1f);
            }
        }

        // ── Shift+F1~F3 직업 바꿔 다시 시작 ──

        private static void RestartAs(ClassType classType)
        {
            ClassSelection.Select(classType);
            GameFlow flow = FindFirstObjectByType<GameFlow>();
            if (flow == null)
            {
                Debug.LogWarning("[DebugCheats] 이 씬에 GameFlow가 없어 다시 시작하지 못했습니다.");
                return;
            }

            Debug.Log($"[DebugCheats] {classType}로 다시 시작");
            flow.Restart();
        }

        // ── Shift+F5 튜토리얼 다시 보기 ──

        private static void ReplayTutorial()
        {
            UI_Tutorial tutorial = FindFirstObjectByType<UI_Tutorial>();   // 키를 누를 때만
            if (tutorial == null)
            {
                Debug.LogWarning("[DebugCheats] 튜토리얼(UI_Tutorial)이 없어 기록을 지우지 못했습니다.");
                return;
            }

            tutorial.ResetSeen();
            Debug.Log("[DebugCheats] 튜토리얼 본 기록을 지웠습니다. 처음부터 다시 시작합니다");
            RestartAs(ClassSelection.Selected);
        }

        // ── F8 순간이동 ──

        private const float ObjectiveStandOff = 4f;   // 목표에서 이만큼 앞에 선다 (m, 타일 한 칸)
        private const float WarpSampleRadius = 3f;
        private const float CompanionSpread = 1.5f;

        // 다음 목표: 시작에서 가까운 갇힌 동료의 감옥 앞 → 아직 안 열린 막힌 벽 앞 → 탈출구 앞
        internal static void WarpToNextObjective()
        {
            if (!Party.HasPlayer)
            {
                return;
            }

            DungeonLayout layout = FindFirstObjectByType<DungeonLayout>();   // 키를 누를 때만
            if (layout == null || !layout.IsReady)
            {
                Debug.LogWarning("[DebugCheats] 맵(DungeonLayout)이 없어 순간이동하지 않습니다.");
                return;
            }

            if (!TryFindObjective(layout, out Vector3 target, out string label))
            {
                return;
            }

            WarpParty(target, label);
        }

        // 파티 전원을 target 근처 NavMesh 위로 옮긴다 (동료는 둘레에 흩어 세운다)
        internal static void WarpParty(Vector3 target, string label)
        {
            if (!NavMesh.SamplePosition(target, out NavMeshHit hit, WarpSampleRadius, NavMesh.AllAreas))
            {
                Debug.LogWarning($"[DebugCheats] {label} 앞에 설 자리를 찾지 못했습니다.");
                return;
            }

            IReadOnlyList<PartyMember> members = Party.Members;
            for (int i = 0; i < members.Count; i++)
            {
                Vector3 offset = i == 0 ? Vector3.zero : Quaternion.Euler(0f, i * 120f, 0f) * Vector3.forward * CompanionSpread;
                Warp(members[i].Object, hit.position + offset);
            }

            Debug.Log($"[DebugCheats] {label} 앞으로 순간이동");
        }

        // ── F9 가장 가까운 회복 제단 ──

        // 제단 가운데(탁자)에서 이만큼 떨어진 원 안쪽에 선다
        private const float AltarStandOff = 2f;

        private static void WarpToNearestAltar()
        {
            if (!Party.HasPlayer)
            {
                return;
            }

            Vector3 player = Party.Player.Object.transform.position;
            HealingAltar nearest = null;
            float best = float.MaxValue;
            foreach (HealingAltar altar in FindObjectsByType<HealingAltar>(FindObjectsSortMode.None))   // 키를 누를 때만
            {
                float sqr = (altar.transform.position - player).sqrMagnitude;
                if (sqr < best)
                {
                    best = sqr;
                    nearest = altar;
                }
            }

            if (nearest == null)
            {
                Debug.LogWarning("[DebugCheats] 맵에 회복 제단이 없습니다.");
                return;
            }

            WarpParty(nearest.transform.position + Vector3.back * AltarStandOff, "회복 제단");
        }

        private static void WarpToRaidRoom()
        {
            if (!Party.HasPlayer)
            {
                return;
            }

            Vector3 player = Party.Player.Object.transform.position;
            RaidRoom nearest = null;
            RaidRoom nearestUnused = null;
            float best = float.MaxValue;
            float bestUnused = float.MaxValue;
            foreach (RaidRoom room in FindObjectsByType<RaidRoom>(FindObjectsSortMode.None))   // 키를 누를 때만
            {
                if (room.IsRunning)
                {
                    Debug.LogWarning("[DebugCheats] 습격이 이미 진행 중입니다. F4로 무리를 넘기세요.");
                    return;
                }

                float sqr = (room.transform.position - player).sqrMagnitude;
                if (sqr < best)
                {
                    best = sqr;
                    nearest = room;
                }

                if (!room.IsUsed && sqr < bestUnused)
                {
                    bestUnused = sqr;
                    nearestUnused = room;
                }
            }

            RaidRoom target = nearestUnused != null ? nearestUnused : nearest;
            if (target == null)
            {
                Debug.LogWarning("[DebugCheats] 맵에 습격 방이 없습니다.");
                return;
            }

            target.ResetForDebug();
            WarpParty(target.transform.position, "습격 방");
        }

        private static bool TryFindObjective(DungeonLayout layout, out Vector3 target, out string label)
        {
            Vector3 start = layout.StartPoint.position;
            CompanionSpawner spawner = FindFirstObjectByType<CompanionSpawner>();
            Companion next = null;
            float best = float.MaxValue;
            if (spawner != null)
            {
                foreach (Companion companion in spawner.Spawned)
                {
                    if (companion == null || companion.State != RescueState.Jailed)
                    {
                        continue;
                    }

                    float sqr = (companion.transform.position - start).sqrMagnitude;
                    if (sqr < best)
                    {
                        best = sqr;
                        next = companion;
                    }
                }
            }

            if (next != null)
            {
                // 동료가 서 있는 감옥 = 동료와 가장 가까운 감옥
                Transform cell = next.transform;
                float nearest = float.MaxValue;
                foreach (Jail jail in layout.Jails)
                {
                    float sqr = jail != null ? (jail.CellPoint.position - next.transform.position).sqrMagnitude : float.MaxValue;
                    if (sqr < nearest)
                    {
                        nearest = sqr;
                        cell = jail.transform;
                    }
                }

                // 감옥 앞(+X)이 창살 쪽이다
                target = cell.position + cell.right * ObjectiveStandOff;
                label = $"갇힌 동료({next.Class})";
                return true;
            }

            foreach (Transform wall in layout.BlockedWallPoints)
            {
                GimmickWall gimmick = wall != null ? wall.GetComponentInChildren<GimmickWall>() : null;
                if (gimmick != null && !gimmick.IsOpened)
                {
                    target = wall.position - wall.forward * ObjectiveStandOff;   // +Z가 벽 너머이므로 앞쪽은 -Z
                    label = "막힌 벽";
                    return true;
                }
            }

            Transform escape = layout.EscapePoint;
            target = escape != null ? escape.position - escape.forward * ObjectiveStandOff : start;
            label = "탈출구";
            return escape != null;
        }

        private static void Warp(GameObject member, Vector3 position)
        {
            if (member == null)
            {
                return;
            }

            if (member.TryGetComponent(out NavMeshAgent agent) && agent.enabled && agent.isOnNavMesh)
            {
                agent.Warp(position);
            }

            if (member.TryGetComponent(out Rigidbody body))
            {
                body.position = position;
                body.linearVelocity = Vector3.zero;
            }

            member.transform.position = position;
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
                if (TryPickPoint(origin, MinSpawnDistance, MaxSpawnDistance, out Vector3 point)
                    && _pool.Spawn(EnemyType.Minion, point, Quaternion.LookRotation(origin - point)) != null)
                {
                    spawned++;
                }
            }

            Debug.Log($"[DebugCheats] 잡몹 {spawned}마리");
        }

        private void SpawnRogue()
        {
            if (_pool == null || !Party.HasPlayer)
            {
                Debug.LogWarning("[DebugCheats] 적 풀이나 플레이어가 없어 Rogue를 부르지 못합니다.");
                return;
            }

            Vector3 origin = Party.Player.Object.transform.position;
            bool spawned = TryPickPoint(origin, RogueMinDistance, RogueMaxDistance, out Vector3 point)
                && _pool.Spawn(EnemyType.Rogue, point, Quaternion.LookRotation(origin - point)) != null;
            Debug.Log(spawned ? "[DebugCheats] Rogue 1마리" : "[DebugCheats] Rogue를 둘 자리를 찾지 못했습니다.");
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

        private static bool TryPickPoint(Vector3 origin, float minDistance, float maxDistance, out Vector3 point)
        {
            for (int attempt = 0; attempt < 12; attempt++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                Vector3 candidate = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Random.Range(minDistance, maxDistance);
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas))
                {
                    point = hit.position;
                    return true;
                }
            }

            point = origin;
            return false;
        }

        internal static void HealParty()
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

        internal static void KillAllThreats()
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
