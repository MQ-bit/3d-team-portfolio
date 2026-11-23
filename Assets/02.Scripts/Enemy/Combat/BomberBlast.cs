using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 폭탄병 폭발 판정. 자폭(FuseState)과 죽은 뒤 떨어진 폭탄(DroppedBomb)이 같이 쓴다.
    /// 반경 안 대상 중 폭발 지점에서 벽(NavMesh 가장자리)에 막히지 않은 대상만 맞는다. 한 폭발 = AttackId 하나.
    /// 편을 가리지 않는다: 파티원(Team.Enemy 공격으로 보냄)과 다른 적·통·상자(Team.Neutral 공격으로 보냄)가 모두 맞는다.
    /// </summary>
    public static class BomberBlast
    {
        // 판정 중심을 몸 가운데 높이로 올린다 (바닥 기준이면 반경 끝의 대상 콜라이더를 놓칠 수 있음)
        private const float BlastHeight = 1f;
        // 폭발 지점이 NavMesh에서 살짝 떠 있거나 벗어나 있을 때 가장 가까운 NavMesh 점을 찾는 거리
        private const float NavMeshSnapDistance = 1f;
        // 적까지 맞추는 폭발은 마스크가 넓어(레이어 배정 전 Everything) 바닥·소품도 걸리므로 넉넉히 둔다
        private const int MaxOverlapCount = 64;

        private static readonly Collider[] Overlaps = new Collider[MaxOverlapCount];
        private static readonly HashSet<IDamageable> HitThisBlast = new HashSet<IDamageable>();

        private static bool _warnedBufferFull;

        // Domain Reload를 꺼도 Play마다 경고가 다시 나오게 한다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _warnedBufferFull = false;
        }

        /// <summary>
        /// groundPoint(바닥)에서 터진다. 연출을 만들고, 반경 안의 보이는 대상에게 피해를 준다. 맞은 대상 수를 돌려준다.
        /// attacker는 폭탄병(죽은 뒤라도). 자기 자신·죽은 대상만 거른다.
        /// </summary>
        public static int Explode(GameObject attacker, Vector3 groundPoint, float radius, float damage, LayerMask targetMask,
                                  GameObject explosionVfx)
        {
            if (explosionVfx != null)
                Object.Instantiate(explosionVfx, groundPoint, Quaternion.identity);

            if (radius <= 0f || damage <= 0f)
                return 0;

            int attackId = AttackIds.Next();
            HitThisBlast.Clear();
            Vector3 center = groundPoint + Vector3.up * BlastHeight;
            bool canCheckWalls = NavMesh.SamplePosition(groundPoint, out NavMeshHit snapped, NavMeshSnapDistance, NavMesh.AllAreas);

            // 경사에서는 오르막·내리막 대상까지의 거리가 높이만큼 늘어 반경 끝에서 빠진다. 후보만 경사 여유만큼 넓게 모으고
            // 반경은 수평 거리로 다시 검사한다 (플레이어 근접 판정 MeleeFanQuery와 같은 방식)
            // shortcut: 버퍼 64칸 상한. 가득 차면 재조회하지 않고 경고만 한다(누락 가능). 레이어 배정 후 마스크를 좁히면 넘칠 일이 없다
            int count = Physics.OverlapSphereNonAlloc(center, radius * PlayerAim.SlopeReachScale, Overlaps, targetMask,
                                                      QueryTriggerInteraction.Ignore);
            if (count >= Overlaps.Length && !_warnedBufferFull)
            {
                _warnedBufferFull = true;
                Debug.LogWarning($"[BomberBlast] 판정 버퍼({Overlaps.Length}칸)가 가득 찼습니다. 대상이 누락될 수 있습니다. 레이어 마스크를 좁히세요.");
            }

            int hits = 0;
            for (int i = 0; i < count; i++)
            {
                Collider overlap = Overlaps[i];
                if (!TryResolveTarget(attacker, overlap, out IDamageable target))
                    continue;

                Vector3 offset = overlap.ClosestPoint(center) - groundPoint;
                offset.y = 0f;
                if (offset.sqrMagnitude > radius * radius)
                    continue;

                // 벽 너머 대상은 맞지 않는다. 폭발 지점이 NavMesh 밖이면(드문 경우) 확인하지 않는다
                if (canCheckWalls && IsBehindWall(snapped.position, overlap.transform.position))
                    continue;

                // 한 대상의 콜라이더가 여럿 잡혀도 한 번만 맞는다
                if (!HitThisBlast.Add(target))
                    continue;

                // 편을 가리지 않는 폭발이라 Neutral로 보낸다 (Health는 같은 편 공격만 거부한다).
                // 적·통·상자에게는 공격자를 넘기지 않는다: 넘기면 ComboTracker가 폭탄병을 다른 공격자로 세어 가짜 연계(1.5배·연계 경직·ComboHit)가 된다.
                // 공격자가 없으면 EnemyController가 HitPoint 기준으로 사망 흩어짐 방향을 잡으므로 폭발 지점을 넘긴다(폭발 바깥쪽으로 밀림).
                // 파티원에게는 폭탄병을 그대로 넘긴다 (피격 흔들림·밀림 방향이 공격자를 쓴다).
                // 파티원에게는 평소 적 공격처럼 Team.Enemy로 보낸다: 적에게 맞았는지를 AttackerTeam으로 보는 쪽(메이지 긴급 탈출 특성 등)이 반응하게
                bool isEnemySide = target.Team == Team.Enemy;
                Team attackerTeam = target.Team == Team.Player ? Team.Enemy : Team.Neutral;
                var info = new DamageInfo(damage, isEnemySide ? null : attacker, attackerTeam,
                                          isEnemySide ? groundPoint : overlap.ClosestPoint(center), DamageKind.Skill,
                                          SkillSlot.None, attackId, attackId);
                if (target.TakeDamage(in info).Accepted)
                    hits++;
            }

            // 다음 폭발까지 대상 참조를 붙잡아 두지 않는다
            HitThisBlast.Clear();
            return hits;
        }

        // EnemyHitbox.TryResolveTarget과 같되, 같은 편(Team.Enemy)도 대상으로 본다
        private static bool TryResolveTarget(GameObject attacker, Collider collider, out IDamageable target)
        {
            target = null;
            if (attacker != null && collider.transform.IsChildOf(attacker.transform))
                return false;

            IDamageable found = collider.GetComponentInParent<IDamageable>();
            if (found == null || !found.IsAlive)
                return false;

            target = found;
            return true;
        }

        private static bool IsBehindWall(Vector3 from, Vector3 to)
        {
            to.y = from.y;
            return EnemyMotor.RaycastWall(from, to, NavMesh.AllAreas, out _);
        }
    }
}
